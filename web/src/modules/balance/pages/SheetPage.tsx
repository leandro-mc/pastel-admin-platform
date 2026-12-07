import { useBlocker } from "react-router";
import { useEffect, useState } from "react";
import { Plus, RotateCcw, Trash2 } from "lucide-react";
import { Alert, Button, StateView, ConfirmDialog } from "@/core/ui";
import { inputClass } from "@/core/ui/styles";
import { isApiError } from "@/core/api";
import { GroupFrame, useGroupId } from "../components/GroupFrame";
import { Amount, useCurrencyInfo } from "../components/Amount";
import { useCanWrite } from "../components/useCanWrite";
import { useSaveSheet, type SheetRowInput } from "../api/mutations";
import {
  useCategories,
  useGroup,
  useParticipants,
  useSheet,
} from "../api/queries";
import type { Expense } from "../api/schemas";
import { Card } from "../components/Card";
import { cardClass, cellInputClass, thClass } from "../components/styles";
import { messageFor } from "../lib/errors";
import { participantLabel } from "../lib/people";
import { parseAmount, fromUnits, toUnits } from "../lib/money";
import { strings } from "../strings";

type Field = "payerId" | "description" | "category" | "amount" | "date";
const FIELDS: readonly Field[] = [
  "payerId",
  "description",
  "category",
  "amount",
  "date",
];
const DEFAULT_CATEGORY = "otros";
type Row = {
  key: string;
  id: string | null;
  version: number;
  payerId: string;
  description: string;
  category: string;
  amount: string;
  date: string;
  deleted: boolean;
  original: Pick<Row, Field> | null;
};

let counter = 0;
const nextKey = () => `row-${++counter}`;

function fromExpense(e: Expense): Row {
  const values = {
    payerId: e.payerId,
    description: e.description,
    category: e.category,
    amount: e.amount.replace(".", ","),
    date: e.date,
  };
  return {
    key: e.id,
    id: e.id,
    version: e.version,
    ...values,
    deleted: false,
    original: values,
  };
}

const isBlank = (r: Row) =>
  r.description.trim() === "" && r.amount.trim() === "";
const isChanged = (r: Row) =>
  r.id === null
    ? !isBlank(r)
    : r.original !== null && FIELDS.some((f) => r[f] !== r.original?.[f]);

/** «dd/mm/aaaa» o «aaaa-mm-dd» → «aaaa-mm-dd»; si no se entiende, usa el valor de respaldo. */
function normalizeDate(text: string, fallback: string): string {
  const t = text.trim();
  if (/^\d{4}-\d{2}-\d{2}$/.test(t)) return t;
  const m = /^(\d{1,2})[/.-](\d{1,2})[/.-](\d{4})$/.exec(t);
  return m
    ? `${m[3]}-${(m[2] ?? "").padStart(2, "0")}-${(m[1] ?? "").padStart(2, "0")}`
    : fallback;
}

export function Component() {
  const groupId = useGroupId();
  return (
    <GroupFrame groupId={groupId}>
      <Content groupId={groupId} />
    </GroupFrame>
  );
}

function Content({ groupId }: { groupId: string }) {
  const group = useGroup(groupId);
  const people = useParticipants(groupId);
  const sheet = useSheet(groupId);
  const categories = useCategories();
  const save = useSaveSheet(groupId);
  const canWrite = useCanWrite(group.data);
  const currency = useCurrencyInfo(group.data?.currencyCode ?? "CRC");
  const [draft, setDraft] = useState<Row[]>([]);
  const [paste, setPaste] = useState("");
  const [errors, setErrors] = useState<
    Record<string, Partial<Record<Field, string>>>
  >({});
  const [saved, setSaved] = useState<string | null>(null);
  const dirty = draft.some(
    (r) => (r.deleted && r.id !== null) || (!r.deleted && isChanged(r)),
  );
  const leaving = useBlocker(dirty);

  // Cerrar o recargar la pestaña con cambios sin guardar también avisa.
  useEffect(() => {
    if (!dirty) return;
    const warn = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [dirty]);

  // El borrador se reinicia con lo que hay guardado (al cargar, tras guardar o al descartar).
  useEffect(() => {
    if (sheet.data) setDraft(sheet.data.rows.map(fromExpense));
  }, [sheet.dataUpdatedAt]);

  if (sheet.isPending || group.isPending || people.isPending)
    return <StateView status="loading" title={strings.common.loading} />;
  if (sheet.isError || group.isError || people.isError) {
    return (
      <StateView
        status="error"
        title={strings.common.loadFailed}
        description={messageFor(sheet.error ?? group.error ?? people.error)}
      />
    );
  }

  const g = group.data;
  const live = draft.filter((r) => !r.deleted);
  const tableUnits = live.reduce((sum, r) => {
    const parsed = parseAmount(r.amount, currency.decimals);
    return parsed.ok ? sum + toUnits(parsed.value, currency.decimals) : sum;
  }, 0n);
  const update = (key: string, patch: Partial<Row>) =>
    setDraft((rows) =>
      rows.map((r) => (r.key === key ? { ...r, ...patch } : r)),
    );
  const blank = (): Row => ({
    key: nextKey(),
    id: null,
    version: 0,
    payerId: g.myParticipantId,
    description: "",
    category: DEFAULT_CATEGORY,
    amount: "",
    date: g.today,
    deleted: false,
    original: null,
  });

  function addPasted() {
    const lines = paste
      .split(/\r?\n/)
      .filter((l) => l.trim() !== "")
      .slice(0, 200);
    const rows = lines.map((line) => {
      const [
        description = "",
        amount = "",
        date = "",
        payer = "",
        category = "",
      ] = line.split("\t");
      const match = people.data?.find(
        (p) => p.displayName.toLowerCase() === payer.trim().toLowerCase(),
      );
      const kind = categories.data?.find(
        (c) =>
          c.name.toLowerCase() === category.trim().toLowerCase() ||
          c.code === category.trim().toLowerCase(),
      );
      return {
        ...blank(),
        description: description.trim(),
        amount: amount.trim(),
        date: normalizeDate(date, g.today),
        category: kind?.code ?? DEFAULT_CATEGORY,
        payerId: g.myRole === "admin" && match ? match.id : g.myParticipantId,
      };
    });
    setDraft((current) => [...rows, ...current]);
    setPaste("");
  }

  function submit() {
    const local: Record<string, Partial<Record<Field, string>>> = {};
    const toSend = draft.filter((r) => !r.deleted && isChanged(r));
    const payload: SheetRowInput[] = [];
    for (const r of toSend) {
      const parsed = parseAmount(r.amount, currency.decimals);
      const rowErrors: Partial<Record<Field, string>> = {};
      const text = r.description.trim();
      if (text.length < 4 || text.length > 500)
        rowErrors.description = strings.expense.descriptionRule;
      if (!parsed.ok)
        rowErrors.amount = strings.amount[parsed.code](currency.decimals);
      if (!r.date) rowErrors.date = strings.expense.dateRule;
      if (Object.keys(rowErrors).length > 0 || !parsed.ok)
        local[r.key] = rowErrors;
      else
        payload.push({
          id: r.id,
          payerId: r.payerId,
          description: text,
          category: r.category,
          amount: parsed.value,
          date: r.date,
          version: r.version,
        });
    }
    setErrors(local);
    setSaved(null);
    if (Object.keys(local).length > 0) return;
    const deletedIds = draft
      .filter((r) => r.deleted && r.id !== null)
      .map((r) => r.id as string);
    save.mutate(
      { rows: payload, deletedIds },
      {
        onSuccess: (result) =>
          setSaved(
            strings.sheet.saved(result.created, result.updated, result.deleted),
          ),
        onError: (error) => {
          if (!isApiError(error)) return;
          const mapped: Record<string, Partial<Record<Field, string>>> = {};
          for (const [path, messages] of Object.entries(error.errors)) {
            const m = /^rows\.(\d+)\.(\w+)$/.exec(path);
            const row = m ? toSend[Number(m[1])] : undefined;
            if (m && row)
              mapped[row.key] = {
                ...mapped[row.key],
                [m[2] as Field]: messages[0],
              };
          }
          setErrors(mapped);
        },
      },
    );
  }

  const cell = "px-1 py-1 align-top";
  // El contenedor de la tabla es `relative` y `overscroll-x-contain`: lo oculto (sr-only) no debe ensanchar la página ni arrastrarla al deslizar.
  const categoryOptions = categories.data ?? [];

  return (
    <div className="flex flex-col gap-3">
      {!canWrite ? (
        <Alert
          variant="warning"
          message={
            g.isClosed ? strings.sheet.readOnlyClosed : strings.sheet.readOnly
          }
        />
      ) : null}
      {save.error && !(isApiError(save.error) && save.error.isValidation) ? (
        <Alert variant="error" message={messageFor(save.error)} />
      ) : null}
      {save.error && isApiError(save.error) && save.error.isValidation ? (
        <Alert variant="error" message={strings.sheet.fixErrors} />
      ) : null}
      {saved ? <Alert variant="success" message={saved} /> : null}

      <Card
        title={strings.sheet.title}
        description={
          sheet.data.canChoosePayer
            ? strings.sheet.noticeAdmin
            : strings.sheet.noticeMember
        }
        actions={
          canWrite ? (
            <div className="flex flex-wrap gap-2">
              <Button
                variant="secondary"
                onClick={() => setDraft((rows) => [blank(), ...rows])}
              >
                <Plus aria-hidden="true" className="size-4" />
                {strings.sheet.addRow}
              </Button>
              <Button
                variant="ghost"
                disabled={!dirty}
                onClick={() => {
                  setDraft(sheet.data.rows.map(fromExpense));
                  setErrors({});
                  setSaved(null);
                }}
              >
                <RotateCcw aria-hidden="true" className="size-4" />
                {strings.sheet.discard}
              </Button>
              <Button
                disabled={!dirty}
                loading={save.isPending}
                loadingLabel={strings.common.saving}
                onClick={submit}
              >
                {strings.sheet.saveAll}
              </Button>
            </div>
          ) : undefined
        }
      >
        {draft.length === 0 ? (
          <p className="text-sm text-muted">{strings.sheet.empty}</p>
        ) : (
          <div className="relative -mx-3 overflow-x-auto overscroll-x-contain sm:-mx-4">
            <table className="w-full min-w-[56rem] text-left text-sm">
              <caption className="sr-only">{strings.sheet.caption}</caption>
              <thead>
                <tr className="border-y border-line bg-surface-sunken">
                  <th scope="col" className={`${thClass} w-40`}>
                    {strings.expense.payer}
                  </th>
                  <th scope="col" className={thClass}>
                    {strings.expense.description}
                  </th>
                  <th scope="col" className={`${thClass} w-44`}>
                    {strings.expense.category}
                  </th>
                  <th scope="col" className={`${thClass} w-32`}>
                    {strings.expense.amount(currency.symbol)}
                  </th>
                  <th scope="col" className={`${thClass} w-40`}>
                    {strings.expense.date}
                  </th>
                  <th scope="col" className="w-12 p-1">
                    <span className="sr-only">{strings.sheet.actions}</span>
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-line">
                {draft.map((r, index) => {
                  const e = errors[r.key] ?? {};
                  const disabled =
                    !canWrite ||
                    r.deleted ||
                    (r.id !== null &&
                      !(
                        sheet.data.rows.find((x) => x.id === r.id)?.canEdit ??
                        false
                      ));
                  const describe = (f: Field) =>
                    e[f] ? `${r.key}-${f}-error` : undefined;
                  const options = categoryOptions.some(
                    (c) => c.code === r.category,
                  )
                    ? categoryOptions
                    : [
                        ...categoryOptions,
                        { code: r.category, name: r.category },
                      ];
                  return (
                    <tr
                      key={r.key}
                      className={
                        r.deleted
                          ? "opacity-50"
                          : !r.deleted && isChanged(r)
                            ? "bg-accent-subtle"
                            : undefined
                      }
                    >
                      <td className={cell}>
                        <select
                          className={cellInputClass}
                          aria-label={strings.sheet.rowLabel(
                            index + 1,
                            strings.expense.payer,
                          )}
                          value={r.payerId}
                          disabled={disabled || !sheet.data.canChoosePayer}
                          onChange={(ev) =>
                            update(r.key, { payerId: ev.target.value })
                          }
                        >
                          {people.data.map((p) => (
                            <option key={p.id} value={p.id}>
                              {participantLabel(p)}
                            </option>
                          ))}
                        </select>
                      </td>
                      <td className={cell}>
                        <input
                          className={cellInputClass}
                          aria-label={strings.sheet.rowLabel(
                            index + 1,
                            strings.expense.description,
                          )}
                          aria-invalid={Boolean(e.description)}
                          aria-describedby={describe("description")}
                          value={r.description}
                          maxLength={500}
                          disabled={disabled}
                          onChange={(ev) =>
                            update(r.key, { description: ev.target.value })
                          }
                        />
                        {e.description ? (
                          <p
                            id={`${r.key}-description-error`}
                            className="mt-1 px-2 text-xs text-danger"
                          >
                            {e.description}
                          </p>
                        ) : null}
                      </td>
                      <td className={cell}>
                        <select
                          className={cellInputClass}
                          aria-label={strings.sheet.rowLabel(
                            index + 1,
                            strings.expense.category,
                          )}
                          aria-invalid={Boolean(e.category)}
                          aria-describedby={describe("category")}
                          value={r.category}
                          disabled={disabled}
                          onChange={(ev) =>
                            update(r.key, { category: ev.target.value })
                          }
                        >
                          {options.map((c) => (
                            <option key={c.code} value={c.code}>
                              {c.name}
                            </option>
                          ))}
                        </select>
                        {e.category ? (
                          <p
                            id={`${r.key}-category-error`}
                            className="mt-1 px-2 text-xs text-danger"
                          >
                            {e.category}
                          </p>
                        ) : null}
                      </td>
                      <td className={cell}>
                        <input
                          className={`${cellInputClass} text-right tabular-nums`}
                          inputMode="decimal"
                          aria-label={strings.sheet.rowLabel(
                            index + 1,
                            strings.expense.amount(currency.symbol),
                          )}
                          aria-invalid={Boolean(e.amount)}
                          aria-describedby={describe("amount")}
                          value={r.amount}
                          disabled={disabled}
                          onChange={(ev) =>
                            update(r.key, { amount: ev.target.value })
                          }
                        />
                        {e.amount ? (
                          <p
                            id={`${r.key}-amount-error`}
                            className="mt-1 px-2 text-xs text-danger"
                          >
                            {e.amount}
                          </p>
                        ) : null}
                      </td>
                      <td className={cell}>
                        <input
                          className={cellInputClass}
                          type="date"
                          aria-label={strings.sheet.rowLabel(
                            index + 1,
                            strings.expense.date,
                          )}
                          aria-invalid={Boolean(e.date)}
                          aria-describedby={describe("date")}
                          value={r.date}
                          disabled={disabled}
                          onChange={(ev) =>
                            update(r.key, { date: ev.target.value })
                          }
                        />
                        {e.date ? (
                          <p
                            id={`${r.key}-date-error`}
                            className="mt-1 px-2 text-xs text-danger"
                          >
                            {e.date}
                          </p>
                        ) : null}
                      </td>
                      <td className={cell}>
                        {canWrite &&
                        (r.id === null || !disabled || r.deleted) ? (
                          <Button
                            variant="ghost"
                            aria-label={
                              r.deleted
                                ? strings.sheet.undoRemove(index + 1)
                                : strings.sheet.removeRow(index + 1)
                            }
                            onClick={() =>
                              r.id === null
                                ? setDraft((rows) =>
                                    rows.filter((x) => x.key !== r.key),
                                  )
                                : update(r.key, { deleted: !r.deleted })
                            }
                          >
                            {r.deleted ? (
                              <RotateCcw
                                aria-hidden="true"
                                className="size-4"
                              />
                            ) : (
                              <Trash2 aria-hidden="true" className="size-4" />
                            )}
                          </Button>
                        ) : null}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
        <div className="mt-3 flex flex-wrap items-center justify-between gap-2 border-t border-line pt-3 text-sm">
          <p className="text-fg">
            <strong>
              {strings.sheet.tableTotal}:{" "}
              <Amount
                value={fromUnits(tableUnits, currency.decimals)}
                code={g.currencyCode}
              />
            </strong>{" "}
            ·{" "}
            {strings.sheet.counts(
              live.filter((r) => r.id === null).length,
              live.filter((r) => r.id !== null).length,
            )}
          </p>
          <p
            aria-live="polite"
            className={dirty ? "font-semibold text-warning" : "text-muted"}
          >
            {dirty ? strings.sheet.dirty : strings.sheet.clean}
          </p>
        </div>
      </Card>

      {canWrite ? (
        <details className={cardClass}>
          <summary className="cursor-pointer py-1 font-bold text-fg">
            {strings.sheet.pasteTitle}
          </summary>
          <p className="mb-2 text-xs text-muted">{strings.sheet.pasteHint}</p>
          <label htmlFor="sheet-paste" className="sr-only">
            {strings.sheet.pasteTitle}
          </label>
          <textarea
            id="sheet-paste"
            rows={4}
            className={`${inputClass} py-2`}
            value={paste}
            onChange={(ev) => setPaste(ev.target.value)}
          />
          <Button
            variant="secondary"
            className="mt-2"
            disabled={paste.trim() === ""}
            onClick={addPasted}
          >
            {strings.sheet.pasteAdd}
          </Button>
        </details>
      ) : null}
      {leaving.state === "blocked" ? (
        <ConfirmDialog
          title={strings.sheet.leaveTitle}
          message={strings.sheet.leaveMessage}
          confirmLabel={strings.sheet.leaveConfirm}
          cancelLabel={strings.sheet.keepEditing}
          onClose={() => leaving.reset()}
          onConfirm={() => leaving.proceed()}
        />
      ) : null}
    </div>
  );
}
