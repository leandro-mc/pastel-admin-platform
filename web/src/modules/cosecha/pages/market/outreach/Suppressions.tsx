import { useState, type FormEvent } from "react";
import { Button, ConfirmDialog, StateView, TextField } from "@/core/ui";
import {
  useAddSuppression,
  useRemoveSuppression,
  useSuppressions,
} from "../../../api/market";
import { useFormatDateTime } from "../../../api/zone";
import { DataTable } from "../../../components/DataTable";
import { FormAlert } from "../../../components/FormAlert";
import { Pager } from "../../../components/Pager";
import { Panel } from "../../../components/Panel";
import { QueryState } from "../../../components/QueryState";
import { fieldMessage } from "../../../errors";
import { strings } from "../../../strings";
import { ghostButton, td, th } from "../../../styles";

const t = strings.market.outreach;

export function SuppressionsPanel({ canManage }: { canManage: boolean }) {
  const formatDateTime = useFormatDateTime();
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const list = useSuppressions(search.trim(), page);
  const add = useAddSuppression();
  const remove = useRemoveSuppression();
  const [value, setValue] = useState("");
  const [note, setNote] = useState("");
  const [removing, setRemoving] = useState<{ id: string; value: string }>();

  const submit = (event: FormEvent) => {
    event.preventDefault();
    add.mutate(
      { value, note: note.trim() || undefined },
      {
        onSuccess: () => {
          setValue("");
          setNote("");
        },
      },
    );
  };

  return (
    <Panel title={t.suppressions} description={t.suppressionsHint}>
      {canManage ? (
        <form
          onSubmit={submit}
          noValidate
          className="grid items-end gap-2 sm:grid-cols-[minmax(0,1fr)_minmax(0,1.5fr)_auto]"
        >
          <TextField
            label={t.suppressionValue}
            value={value}
            onChange={(event) => setValue(event.target.value)}
            error={fieldMessage(add.error, "value")}
            maxLength={200}
          />
          <TextField
            label={strings.common.noteLabel}
            value={note}
            onChange={(event) => setNote(event.target.value)}
            maxLength={200}
          />
          <Button
            type="submit"
            variant="secondary"
            loading={add.isPending}
            loadingLabel={strings.common.saving}
          >
            {t.addSuppression}
          </Button>
        </form>
      ) : null}
      <FormAlert error={add.error} />
      <TextField
        label={strings.common.search}
        type="search"
        value={search}
        onChange={(event) => {
          setSearch(event.target.value);
          setPage(1);
        }}
      />
      <QueryState query={list}>
        {(data) =>
          data.items.length === 0 ? (
            <StateView status="empty" title={t.noSuppressions} />
          ) : (
            <>
              <DataTable>
                <thead>
                  <tr>
                    <th className={th}>{t.suppressionValue}</th>
                    <th className={th}>{t.reason}</th>
                    <th className={th}>{strings.market.prices.observed}</th>
                    <th className={th}>{t.noteColumn}</th>
                    {canManage ? <th className={th}>{t.actions}</th> : null}
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((item) => (
                    <tr key={item.id}>
                      <td className={`${td} break-all`}>{item.value}</td>
                      <td className={td}>
                        {t.reasons[item.reason] ?? item.reason}
                      </td>
                      <td className={td}>{formatDateTime(item.createdAt)}</td>
                      <td className={td}>{item.note ?? strings.common.none}</td>
                      {canManage ? (
                        <td className={td}>
                          <button
                            type="button"
                            onClick={() => setRemoving(item)}
                            className={`${ghostButton} px-2!`}
                          >
                            {strings.common.remove}
                          </button>
                        </td>
                      ) : null}
                    </tr>
                  ))}
                </tbody>
              </DataTable>
              <Pager
                page={data.page}
                totalPages={data.totalPages}
                onPage={setPage}
              />
            </>
          )
        }
      </QueryState>
      {removing ? (
        <ConfirmDialog
          title={t.removeTitle}
          message={t.removeBody(removing.value)}
          confirmLabel={strings.common.remove}
          cancelLabel={strings.common.cancel}
          pendingLabel={strings.common.saving}
          pending={remove.isPending}
          onConfirm={() =>
            remove.mutate(removing.id, {
              onSuccess: () => setRemoving(undefined),
            })
          }
          onClose={() => setRemoving(undefined)}
        >
          <FormAlert error={remove.error} />
        </ConfirmDialog>
      ) : null}
    </Panel>
  );
}
