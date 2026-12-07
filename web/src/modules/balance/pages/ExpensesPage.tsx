import { useState } from "react";
import { Link, useSearchParams } from "react-router";
import { Pencil, Trash2, SlidersHorizontal } from "lucide-react";
import {
  Alert,
  Button,
  ConfirmDialog,
  SelectField,
  StateView,
  TextField,
} from "@/core/ui";
import { Amount } from "../components/Amount";
import { CategoryChip } from "../components/CategoryChip";
import { ExpenseDialog } from "../components/ExpenseDialog";
import { GroupFrame, useGroupId } from "../components/GroupFrame";
import { useCanWrite } from "../components/useCanWrite";
import { useDeleteExpense } from "../api/mutations";
import {
  useCategories,
  useExpenses,
  useGroup,
  useParticipants,
} from "../api/queries";
import type { ExpenseFilters } from "../api/keys";
import type { Expense } from "../api/schemas";
import { messageFor } from "../lib/errors";
import {
  cardClass,
  iconButtonClass,
  tdClass,
  textLinkClass,
  thClass,
} from "../components/styles";
import { formatDay } from "../lib/format";
import { participantLabel } from "../lib/people";
import { strings } from "../strings";

const emptyFilters: ExpenseFilters = {
  page: 1,
  q: "",
  payerId: "",
  category: "",
  from: "",
  to: "",
  order: "date_desc",
};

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
  const participants = useParticipants(groupId);
  const categories = useCategories();
  const canWrite = useCanWrite(group.data);
  // «Ver sus gastos» llega con la persona en la dirección.
  const [params] = useSearchParams();
  const [filters, setFilters] = useState({
    ...emptyFilters,
    payerId: params.get("pago") ?? "",
  });
  const expenses = useExpenses(groupId, filters);
  const remove = useDeleteExpense(groupId);
  const [editing, setEditing] = useState<Expense | null>(null);
  const [deleting, setDeleting] = useState<Expense | null>(null);
  const [showFilters, setShowFilters] = useState(false);
  if (!group.data) return null;
  const g = group.data;
  const set = (patch: Partial<ExpenseFilters>) =>
    setFilters((f) => ({ ...f, ...patch, page: patch.page ?? 1 }));
  const filtered =
    filters.q !== "" ||
    filters.payerId !== "" ||
    filters.category !== "" ||
    filters.from !== "" ||
    filters.to !== "";
  const filtersOpen =
    showFilters ||
    filters.payerId !== "" ||
    filters.category !== "" ||
    filters.from !== "" ||
    filters.to !== "";

  return (
    <div className="flex flex-col gap-3">
      <section
        aria-label={strings.expenses.filters}
        className={`${cardClass} max-sm:p-2 max-sm:[&_input]:min-h-9! max-sm:[&_label]:text-xs max-sm:[&_label]:font-normal max-sm:[&_label]:text-muted max-sm:[&_select]:min-h-9!`}
      >
        <div className="grid gap-2 sm:grid-cols-2 lg:grid-cols-[1.6fr_1fr_1fr_1fr_1fr_1fr]">
          <div className="flex items-end gap-2">
            <div className="min-w-0 flex-1">
              <TextField
                label={strings.expenses.search}
                type="search"
                value={filters.q}
                onChange={(e) => set({ q: e.target.value })}
              />
            </div>
            <Button
              variant="ghost"
              className="sm:hidden"
              aria-expanded={filtersOpen}
              onClick={() => setShowFilters((open) => !open)}
            >
              <SlidersHorizontal aria-hidden="true" className="size-4" />
              {strings.expenses.moreFilters}
            </Button>
          </div>
          <div
            className={`${filtersOpen ? "grid" : "hidden"} grid-cols-2 gap-x-2 gap-y-1.5 sm:contents`}
          >
            <SelectField
              label={strings.expenses.payer}
              value={filters.payerId}
              onChange={(e) => set({ payerId: e.target.value })}
              placeholder={strings.expenses.anyone}
              options={(participants.data ?? []).map((p) => ({
                value: p.id,
                label: participantLabel(p),
              }))}
            />
            <SelectField
              label={strings.expenses.category}
              value={filters.category}
              onChange={(e) => set({ category: e.target.value })}
              placeholder={strings.expenses.anyCategory}
              options={(categories.data ?? []).map((c) => ({
                value: c.code,
                label: c.name,
              }))}
            />
            <TextField
              label={strings.expenses.from}
              type="date"
              value={filters.from}
              onChange={(e) => set({ from: e.target.value })}
            />
            <TextField
              label={strings.expenses.to}
              type="date"
              value={filters.to}
              onChange={(e) => set({ to: e.target.value })}
            />
            <SelectField
              label={strings.expenses.order}
              value={filters.order}
              onChange={(e) => set({ order: e.target.value })}
              options={[
                { value: "date_desc", label: strings.expenses.orderNewest },
                { value: "date_asc", label: strings.expenses.orderOldest },
                { value: "amount_desc", label: strings.expenses.orderHighest },
                { value: "amount_asc", label: strings.expenses.orderLowest },
              ]}
            />
          </div>
        </div>
        {filtered ? (
          <Button
            variant="ghost"
            className="mt-1"
            onClick={() => setFilters(emptyFilters)}
          >
            {strings.expenses.clearFilters}
          </Button>
        ) : null}
      </section>

      {remove.error ? (
        <Alert variant="error" message={messageFor(remove.error)} />
      ) : null}

      {expenses.isPending ? (
        <StateView status="loading" title={strings.common.loading} />
      ) : expenses.isError ? (
        <StateView
          status="error"
          title={strings.common.loadFailed}
          description={messageFor(expenses.error)}
          action={
            <Button onClick={() => void expenses.refetch()}>
              {strings.common.retry}
            </Button>
          }
        />
      ) : expenses.data.items.length === 0 ? (
        <StateView
          status="empty"
          title={filtered ? strings.expenses.noMatches : strings.expenses.empty}
          description={filtered ? undefined : strings.expenses.emptyHint}
        />
      ) : (
        <section
          aria-label={strings.expenses.title}
          className={`${cardClass} overflow-hidden p-0! sm:px-0!`}
        >
          <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1 px-3 py-2.5 sm:px-4">
            <p aria-live="polite" className="text-muted">
              {strings.expenses.showing(
                expenses.data.items.length,
                expenses.data.total,
              )}{" "}
              · {strings.expenses.sum}{" "}
              <strong className="text-fg">
                <Amount
                  value={expenses.data.totalAmount}
                  code={g.currencyCode}
                  withCode
                />
              </strong>
            </p>
            {canWrite ? (
              <Link
                to={`/balance/grupos/${groupId}/gestion`}
                className={`${textLinkClass} max-sm:hidden`}
              >
                {strings.expenses.sheetLink}
              </Link>
            ) : null}
          </div>
          <table className="w-full">
            <caption className="sr-only">{strings.expenses.title}</caption>
            <thead>
              <tr className="border-y border-line bg-surface-sunken">
                <th
                  scope="col"
                  className={`${thClass} w-24 pl-3 max-sm:hidden sm:pl-4`}
                >
                  {strings.expenses.columnDate}
                </th>
                <th scope="col" className={`${thClass} max-sm:pl-3`}>
                  {strings.expenses.columnExpense}
                </th>
                <th scope="col" className={`${thClass} max-md:hidden`}>
                  {strings.expenses.category}
                </th>
                <th scope="col" className={`${thClass} text-right`}>
                  {strings.expenses.columnAmount}
                </th>
                <th scope="col" className={thClass}>
                  <span className="sr-only">
                    {strings.expenses.columnActions}
                  </span>
                </th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {expenses.data.items.map((e) => (
                <tr key={e.id} className="hover:bg-surface-sunken">
                  <td
                    className={`${tdClass} pl-3 whitespace-nowrap text-muted max-sm:hidden sm:pl-4`}
                  >
                    {formatDay(e.date)}
                  </td>
                  <th
                    scope="row"
                    className={`${tdClass} text-left font-normal max-sm:pl-3`}
                  >
                    <span className="block font-semibold break-words text-fg">
                      {e.description}
                    </span>
                    <span className="block text-xs text-muted">
                      {strings.expenses.paidBy(e.payerName)}
                      {e.payerId === g.myParticipantId
                        ? ` ${strings.people.you}`
                        : ""}
                      <span className="sm:hidden"> · {formatDay(e.date)}</span>
                    </span>
                    <span className="mt-0.5 block md:hidden">
                      <CategoryChip code={e.category} />
                    </span>
                  </th>
                  <td className={`${tdClass} max-md:hidden`}>
                    <CategoryChip code={e.category} />
                  </td>
                  <td className={`${tdClass} text-right font-bold text-fg`}>
                    <Amount value={e.amount} code={g.currencyCode} />
                  </td>
                  <td
                    className={`${tdClass} w-px pr-2 text-right whitespace-nowrap`}
                  >
                    {e.canEdit && canWrite ? (
                      <>
                        <button
                          type="button"
                          className={iconButtonClass}
                          aria-label={strings.expenses.editAria(e.description)}
                          title={strings.expense.editTitle}
                          onClick={() => setEditing(e)}
                        >
                          <Pencil aria-hidden="true" className="size-4" />
                        </button>
                        <button
                          type="button"
                          className={`${iconButtonClass} text-danger! hover:bg-danger-soft!`}
                          aria-label={strings.expenses.deleteAria(
                            e.description,
                          )}
                          title={strings.expenses.deleteTitle}
                          onClick={() => setDeleting(e)}
                        >
                          <Trash2 aria-hidden="true" className="size-4" />
                        </button>
                      </>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <div className="flex items-center justify-between gap-3 border-t border-line bg-surface-sunken px-3 py-2 sm:px-4">
            <Button
              variant="secondary"
              disabled={filters.page <= 1}
              onClick={() => set({ page: filters.page - 1 })}
            >
              {strings.common.previous}
            </Button>
            <span className="text-muted">
              {strings.expenses.page(
                expenses.data.page,
                Math.max(
                  1,
                  Math.ceil(expenses.data.total / expenses.data.pageSize),
                ),
              )}
            </span>
            <Button
              variant="secondary"
              disabled={
                filters.page * expenses.data.pageSize >= expenses.data.total
              }
              onClick={() => set({ page: filters.page + 1 })}
            >
              {strings.common.next}
            </Button>
          </div>
        </section>
      )}

      {editing && participants.data ? (
        <ExpenseDialog
          groupId={groupId}
          group={g}
          participants={participants.data}
          expense={editing}
          onClose={() => setEditing(null)}
        />
      ) : null}
      {deleting ? (
        <ConfirmDialog
          title={strings.expenses.deleteTitle}
          message={strings.expenses.deleteMessage(deleting.description)}
          confirmLabel={strings.common.delete}
          cancelLabel={strings.common.cancel}
          pending={remove.isPending}
          pendingLabel={strings.common.deleting}
          onClose={() => setDeleting(null)}
          onConfirm={() =>
            remove.mutate(
              { id: deleting.id, version: deleting.version },
              { onSettled: () => setDeleting(null) },
            )
          }
        />
      ) : null}
    </div>
  );
}
