import { useState, type FormEvent } from "react";
import { useNotify } from "@/core/notifications";
import { Alert, Button, TextField } from "@/core/ui";
import {
  useCheckDomain,
  useSaveSender,
  useSender,
  type Sender,
} from "../../../api/market";
import { useFormatDateTime } from "../../../api/zone";
import { FormAlert } from "../../../components/FormAlert";
import { Panel } from "../../../components/Panel";
import { QueryState } from "../../../components/QueryState";
import { fieldMessage } from "../../../errors";
import { strings } from "../../../strings";
import { orUndefined, Tag } from "../shared";

const t = strings.market.outreach;

function SenderForm({
  sender,
  canManage,
}: {
  sender: Sender;
  canManage: boolean;
}) {
  const formatDateTime = useFormatDateTime();
  const notify = useNotify();
  const save = useSaveSender();
  const check = useCheckDomain();
  const [data, setData] = useState({
    name: sender.name ?? "",
    email: sender.email ?? "",
    organization: sender.organization ?? "",
    physicalAddress: sender.physicalAddress ?? "",
    dkimSelector: sender.dkimSelector ?? "",
  });
  const set =
    (key: keyof typeof data) => (event: { target: { value: string } }) =>
      setData((current) => ({ ...current, [key]: event.target.value }));

  const submit = (event: FormEvent) => {
    event.preventDefault();
    save.mutate(
      {
        name: orUndefined(data.name),
        email: orUndefined(data.email),
        organization: orUndefined(data.organization),
        physicalAddress: orUndefined(data.physicalAddress),
        dkimSelector: orUndefined(data.dkimSelector),
        version: sender.version,
      },
      { onSuccess: () => notify(strings.market.lead.saved) },
    );
  };

  return (
    <>
      <form onSubmit={submit} noValidate>
        <fieldset disabled={!canManage} className="flex flex-col gap-3">
          <div className="grid gap-3 sm:grid-cols-2">
            <TextField
              label={t.senderName}
              value={data.name}
              onChange={set("name")}
              error={fieldMessage(save.error, "name")}
              maxLength={120}
            />
            <TextField
              label={t.senderEmail}
              type="email"
              value={data.email}
              onChange={set("email")}
              error={fieldMessage(save.error, "email")}
              maxLength={200}
            />
            <TextField
              label={t.senderOrg}
              value={data.organization}
              onChange={set("organization")}
              error={fieldMessage(save.error, "organization")}
              maxLength={150}
            />
            <TextField
              label={t.senderAddress}
              value={data.physicalAddress}
              onChange={set("physicalAddress")}
              error={fieldMessage(save.error, "physicalAddress")}
              maxLength={300}
            />
            <TextField
              label={t.dkimSelector}
              hint={t.dkimHint}
              value={data.dkimSelector}
              onChange={set("dkimSelector")}
              error={fieldMessage(save.error, "dkimSelector")}
              maxLength={60}
            />
          </div>
          <FormAlert error={save.error} />
          {canManage ? (
            <Button
              type="submit"
              className="self-end"
              loading={save.isPending}
              loadingLabel={strings.common.saving}
            >
              {strings.common.save}
            </Button>
          ) : null}
        </fieldset>
      </form>
      <div className="flex flex-col gap-2 border-t border-line pt-3">
        <p className="flex flex-wrap items-center gap-2">
          {sender.domain ? (
            <span className="font-semibold text-fg">{sender.domain}</span>
          ) : null}
          {(["spf", "dkim", "dmarc"] as const).map((record) => (
            <Tag key={record} variant={sender[record] ? "success" : "neutral"}>
              {t.auth[record]}: {sender[record] ? t.found : t.missing}
            </Tag>
          ))}
          <span className="text-xs text-muted">
            {sender.checkedAt
              ? t.checkedAt(formatDateTime(sender.checkedAt))
              : t.notChecked}
          </span>
        </p>
        {sender.email && !sender.ownDomain ? (
          <Alert variant="warning" message={t.ownDomain} />
        ) : null}
        <Alert
          variant={sender.ready ? "success" : "info"}
          message={sender.ready ? t.ready : t.notReady}
        />
        <p className="text-xs text-muted">{t.checkHint}</p>
        <FormAlert error={check.error} />
        {canManage ? (
          <Button
            variant="secondary"
            className="self-start"
            disabled={!sender.email}
            loading={check.isPending}
            loadingLabel={strings.common.loading}
            onClick={() => check.mutate(undefined)}
          >
            {t.check}
          </Button>
        ) : null}
      </div>
    </>
  );
}

/** Quién firma los correos y si su dominio está autenticado (SPF, DKIM y DMARC). */
export function SenderPanel({ canManage }: { canManage: boolean }) {
  const sender = useSender();
  return (
    <Panel title={t.sender} description={t.senderHint}>
      <QueryState query={sender}>
        {(data) => (
          <SenderForm key={data.version} sender={data} canManage={canManage} />
        )}
      </QueryState>
    </Panel>
  );
}
