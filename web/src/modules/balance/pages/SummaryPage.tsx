import { Check, ChevronRight, Copy, Scale, TriangleAlert } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { StateView } from "@/core/ui";
import {
  useBalances,
  useExpenses,
  useGroup,
  useParticipants,
  useSettlement,
} from "../api/queries";
import type { Group, Participant } from "../api/schemas";
import { Amount, balanceTone, useCurrencyInfo } from "../components/Amount";
import { Avatar } from "../components/Avatar";
import { Card } from "../components/Card";
import { CategoryChip } from "../components/CategoryChip";
import { GroupFrame, useGroupId } from "../components/GroupFrame";
import {
  cardClass,
  chipClass,
  iconButtonClass,
  openChipClass,
  roleChipClass,
  textLinkClass,
} from "../components/styles";
import { TransferRow } from "../components/TransferRow";
import { useCopy } from "../components/useCopy";
import { messageFor } from "../lib/errors";
import { formatDay } from "../lib/format";
import { balanceSign, fromUnits, toUnits } from "../lib/money";
import { strings } from "../strings";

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
  const balances = useBalances(groupId);
  const participants = useParticipants(groupId);
  const settlement = useSettlement(groupId);
  const currency = useCurrencyInfo(group.data?.currencyCode ?? "");
  if (!group.data) return null;
  const g = group.data;

  const failed = balances.error ?? participants.error ?? settlement.error;
  if (failed)
    return (
      <StateView
        status="error"
        title={strings.common.loadFailed}
        description={messageFor(failed)}
      />
    );
  if (!balances.data || !participants.data || !settlement.data) {
    return <StateView status="loading" title={strings.common.loading} />;
  }
  const people = new Map(participants.data.map((p) => [p.id, p]));
  const units = (value: string) => toUnits(value, currency.decimals);
  const transfers = settlement.data.transfers;
  const quota = units(g.myShare);
  const maxPaid = balances.data.rows.reduce(
    (a, row) => (units(row.paid) > a ? units(row.paid) : a),
    quota > 0n ? quota : 1n,
  );

  return (
    <div className="grid items-start gap-3 lg:grid-cols-12">
      <div className="lg:col-span-7">
        <SettlementCard group={g} transfers={transfers} />
      </div>
      <div className="lg:col-span-5">
        <Card
          title={strings.summary.breakdown}
          description={
            <>
              {strings.summary.breakdownHint}{" "}
              <strong className="text-fg">
                <Amount value={g.myShare} code={g.currencyCode} />
              </strong>
              . {strings.summary.quotaMark}
            </>
          }
        >
          <ul
            aria-label={strings.summary.breakdownList}
            className="flex flex-col divide-y divide-line"
          >
            {balances.data.rows.map((row) => (
              <PersonRow
                key={row.participantId}
                group={g}
                row={row}
                person={people.get(row.participantId)}
                paidPct={percent(units(row.paid), maxPaid)}
                quotaPct={percent(quota, maxPaid)}
              />
            ))}
          </ul>
        </Card>
      </div>
      <div className="lg:col-span-12">
        <Verification group={g} transfers={transfers} />
      </div>
    </div>
  );
}

/** Porcentaje entero de `part` sobre `whole`, sin coma flotante en los montos. */
function percent(part: bigint, whole: bigint): number {
  return whole <= 0n ? 0 : Number((part * 1000n) / whole) / 10;
}

type Transfers = {
  fromId: string;
  fromName: string;
  toId: string;
  toName: string;
  amount: string;
}[];

/** La liquidación completa: quién paga a quién, con «Copiar monto» y el aviso de verificar el pago. */
function SettlementCard({
  group: g,
  transfers,
}: {
  group: Group;
  transfers: Transfers;
}) {
  const currency = useCurrencyInfo(g.currencyCode);
  const { copied, copy } = useCopy();
  const moved = fromUnits(
    transfers.reduce((a, t) => a + toUnits(t.amount, currency.decimals), 0n),
    currency.decimals,
  );

  return (
    <div className="flex flex-col gap-2">
      <Card
        title={
          <span className="flex items-center gap-2">
            <span
              aria-hidden="true"
              className="size-2.5 rounded-full bg-accent"
            />
            {g.isClosed ? strings.settle.closedTitle : strings.settle.title}
          </span>
        }
        actions={
          transfers.length > 0 ? (
            <span className={openChipClass}>
              {strings.settle.count(transfers.length)}
            </span>
          ) : undefined
        }
      >
        {g.expenseCount === 0 ? (
          <p className="py-4 text-center text-muted">
            {strings.summary.noExpenses}
          </p>
        ) : transfers.length === 0 ? (
          <div className="py-4 text-center">
            <p className="font-bold text-fg">{strings.settle.settledTitle}</p>
            <p className="text-muted">{strings.summary.settled}</p>
          </div>
        ) : (
          <>
            <ol className="flex flex-col gap-2">
              {transfers.map((t) => {
                const key = `${t.fromId}-${t.toId}`;
                return (
                  <TransferRow
                    key={key}
                    transfer={t}
                    me={g.myParticipantId}
                    code={g.currencyCode}
                    action={
                      t.fromId === g.myParticipantId ? (
                        <button
                          type="button"
                          className={iconButtonClass}
                          aria-label={strings.settle.copyAria(t.toName)}
                          title={strings.settle.copy}
                          onClick={() =>
                            void copy(key, t.amount.replace(".", ","))
                          }
                        >
                          {copied === key ? (
                            <Check aria-hidden="true" className="size-4" />
                          ) : (
                            <Copy aria-hidden="true" className="size-4" />
                          )}
                        </button>
                      ) : undefined
                    }
                  />
                );
              })}
            </ol>
            <p className="mt-2 flex flex-wrap justify-between gap-2 border-t border-line px-1 pt-2 font-bold text-fg">
              <span>{strings.settle.moved}</span>
              <Amount value={moved} code={g.currencyCode} withCode />
            </p>
            <p aria-live="polite" className="sr-only">
              {copied ? strings.common.copied : ""}
            </p>
          </>
        )}
      </Card>
      {transfers.length > 0 ? (
        <>
          <p className="text-xs text-muted">{strings.settle.notice}</p>
          <p className="flex gap-2 rounded-xl border border-line bg-surface-sunken px-3 py-2 text-xs text-fg">
            <TriangleAlert
              aria-hidden="true"
              className="mt-0.5 size-4 shrink-0"
            />
            <span>
              <strong>{strings.settle.verifyTitle}</strong>{" "}
              {strings.settle.verify}
            </span>
          </p>
        </>
      ) : null}
    </div>
  );
}

type Row = {
  participantId: string;
  displayName: string;
  paid: string;
  share: string;
  balance: string;
};

/** Una persona: lo que pagó frente a la cuota (barra) y su saldo con palabras; al abrirla se cargan sus gastos. */
function PersonRow({
  group: g,
  row,
  person,
  paidPct,
  quotaPct,
}: {
  group: Group;
  row: Row;
  person: Participant | undefined;
  paidPct: number;
  quotaPct: number;
}) {
  const [open, setOpen] = useState(false);
  const kind = balanceSign(row.balance);
  const label =
    kind === "credit"
      ? strings.summary.receives
      : kind === "debit"
        ? strings.summary.owes
        : strings.summary.even;
  const bar =
    kind === "credit"
      ? "text-success"
      : kind === "debit"
        ? "text-warning"
        : "text-muted";
  const detail = person
    ? `${strings.expenses.count(person.expenseCount)} · ${strings.summary.paid} `
    : `${strings.summary.paid} `;

  return (
    <li className="py-2 first:pt-0 last:pb-0">
      <button
        type="button"
        aria-expanded={open}
        onClick={() => setOpen((value) => !value)}
        className="flex w-full flex-col gap-1.5 rounded-lg text-left focus-visible:outline-2 focus-visible:outline-accent-strong"
      >
        <span className="flex w-full items-center gap-2.5">
          <ChevronRight
            aria-hidden="true"
            className={`size-4 shrink-0 text-muted ${open ? "rotate-90" : ""}`}
          />
          <Avatar name={row.displayName} />
          <span className="min-w-0 flex-1">
            <span className="flex flex-wrap items-center gap-x-1.5">
              <span className="font-bold break-words text-fg">
                {row.displayName}{" "}
                {row.participantId === g.myParticipantId
                  ? strings.people.you
                  : ""}
              </span>
              {person?.role === "admin" ? (
                <span className={roleChipClass}>
                  {strings.summary.adminRole}
                </span>
              ) : null}
              {person && !person.hasAccount ? (
                <span className={chipClass}>{strings.people.noAccount}</span>
              ) : null}
            </span>
            <span className="block text-xs text-muted">
              {detail}
              <Amount value={row.paid} code={g.currencyCode} />
            </span>
          </span>
          <span
            className={`shrink-0 text-right text-xs font-bold ${balanceTone(row.balance)}`}
          >
            {label}{" "}
            {kind === "zero" ? null : (
              <Amount value={row.balance} code={g.currencyCode} sign />
            )}
          </span>
        </span>
        <PaidBar paidPct={paidPct} quotaPct={quotaPct} tone={bar} />
      </button>
      {open ? <PersonExpenses group={g} row={row} /> : null}
    </li>
  );
}

/** Lo pagado frente a la cuota. Es un SVG porque la CSP no admite estilos en línea. */
function PaidBar({
  paidPct,
  quotaPct,
  tone,
}: {
  paidPct: number;
  quotaPct: number;
  tone: string;
}) {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 100 8"
      preserveAspectRatio="none"
      className={`h-2 w-full ${tone}`}
    >
      <rect width="100" height="8" className="fill-surface-sunken" />
      <rect width={paidPct} height="8" fill="currentColor" />
      <rect
        x={Math.max(0, quotaPct - 0.5)}
        width="1"
        height="8"
        className="fill-fg"
      />
    </svg>
  );
}

function PersonExpenses({ group: g, row }: { group: Group; row: Row }) {
  const expenses = useExpenses(g.id, {
    page: 1,
    q: "",
    payerId: row.participantId,
    category: "",
    from: "",
    to: "",
    order: "date_desc",
  });
  return (
    <div className="mt-2 rounded-lg bg-surface-sunken px-3 py-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="text-xs font-bold text-fg">
          {strings.summary.paidBy(row.displayName)}
        </h3>
        <Link
          to={`/balance/grupos/${g.id}/gastos?pago=${row.participantId}`}
          className={textLinkClass}
        >
          {strings.summary.openExpenses}
        </Link>
      </div>
      {expenses.isPending ? (
        <p className="text-muted">{strings.common.loading}</p>
      ) : expenses.isError ? (
        <p className="text-danger">{messageFor(expenses.error)}</p>
      ) : expenses.data.items.length === 0 ? (
        <p className="text-muted">
          {strings.summary.nothingPaid(row.displayName)}
        </p>
      ) : (
        <ul className="divide-y divide-line">
          {expenses.data.items.map((e) => (
            <li
              key={e.id}
              className="flex items-center justify-between gap-3 py-1"
            >
              <span className="min-w-0 break-words text-fg">
                <span className="mr-2 text-xs text-muted">
                  {formatDay(e.date)}
                </span>
                {e.description} <CategoryChip code={e.category} />
              </span>
              <span className="font-semibold text-fg">
                <Amount value={e.amount} code={g.currencyCode} />
              </span>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

/** Totales y «por qué queda saldado»: la prueba de que el reparto y la liquidación cuadran, plegada para no cargar el resumen. */
function Verification({
  group: g,
  transfers,
}: {
  group: Group;
  transfers: Transfers;
}) {
  const balances = useBalances(g.id);
  const currency = useCurrencyInfo(g.currencyCode);
  if (!balances.data || g.expenseCount === 0) return null;
  const b = balances.data;
  const units = (value: string) => toUnits(value, currency.decimals);
  const text = (value: bigint) => fromUnits(value, currency.decimals);
  const shares = b.rows.reduce((a, row) => a + units(row.share), 0n);
  const net = b.rows.reduce((a, row) => a + units(row.balance), 0n);
  const squared = net === 0n && shares === units(b.total);
  const extra = Number(b.extraUnits);
  /** Lo que los pagos sugeridos mueven a favor (positivo) o en contra (negativo) de una persona. */
  const settledFor = (id: string) =>
    transfers.reduce(
      (a, t) =>
        a +
        (t.toId === id ? units(t.amount) : 0n) -
        (t.fromId === id ? units(t.amount) : 0n),
      0n,
    );

  return (
    <details className={cardClass}>
      <summary className="flex cursor-pointer flex-wrap items-center justify-between gap-2 font-bold text-fg">
        <span>
          {strings.summary.checkTitle}
          <span className="ml-2 text-xs font-normal text-muted">
            {strings.summary.checkHint}
          </span>
        </span>
        <span className={squared ? openChipClass : chipClass}>
          {squared ? <Check aria-hidden="true" className="size-3.5" /> : null}
          {squared ? strings.balances.squared : strings.balances.check}
        </span>
      </summary>
      <div className="mt-3 flex flex-wrap items-center gap-x-4 gap-y-1 border-t border-line pt-3 text-fg">
        <strong>{strings.balances.totals}</strong>
        <span>
          {strings.balances.paid}{" "}
          <strong>
            <Amount value={b.total} code={b.currencyCode} />
          </strong>
        </span>
        <span>
          {strings.balances.share}{" "}
          <strong>
            <Amount value={text(shares)} code={b.currencyCode} />
          </strong>
        </span>
        <span>
          {strings.balances.net}{" "}
          <strong>
            <Amount value={text(net)} code={b.currencyCode} />
          </strong>
        </span>
      </div>
      <p className="mt-1 text-xs text-muted">{strings.balances.explain}</p>
      {extra > 0 ? (
        <p className="mt-1 flex gap-1.5 text-xs text-muted">
          <Scale aria-hidden="true" className="mt-0.5 size-3.5 shrink-0" />
          {strings.balances.extraNote(extra)}
        </p>
      ) : null}
      {transfers.length > 0 ? (
        <div className="mt-3 border-t border-line pt-3">
          <h3 className="font-bold text-fg">{strings.settle.whyTitle}</h3>
          <p className="text-xs text-muted">{strings.settle.whyHint}</p>
          <ul className="mt-1 divide-y divide-line">
            {b.rows.map((row) => {
              const kind = balanceSign(row.balance);
              const covered =
                settledFor(row.participantId) === units(row.balance);
              return (
                <li
                  key={row.participantId}
                  className="flex items-center gap-2 py-1.5"
                >
                  <Avatar name={row.displayName} small />
                  <p className="min-w-0 flex-1">
                    <span className="font-semibold text-fg">
                      {row.displayName}{" "}
                      {row.participantId === g.myParticipantId
                        ? strings.people.you
                        : ""}
                    </span>
                    <span className="block text-xs text-muted">
                      {kind === "credit"
                        ? strings.settle.toReceive
                        : kind === "debit"
                          ? strings.settle.toGive
                          : strings.settle.even}
                    </span>
                  </p>
                  <span className={`font-bold ${balanceTone(row.balance)}`}>
                    <Amount
                      value={row.balance.replace("-", "")}
                      code={g.currencyCode}
                    />
                  </span>
                  <span className={openChipClass}>
                    {covered ? (
                      <Check aria-hidden="true" className="size-3.5" />
                    ) : null}
                    {covered ? strings.settle.covered : strings.settle.pending}
                  </span>
                </li>
              );
            })}
          </ul>
        </div>
      ) : null}
    </details>
  );
}
