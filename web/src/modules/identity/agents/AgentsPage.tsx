import { Plug } from "lucide-react";
import { useState } from "react";
import { useNotify } from "@/core/notifications";
import {
  Alert,
  Button,
  ConfirmDialog,
  Dialog,
  PageHeader,
  Panel,
  StateView,
} from "@/core/ui";
import { useAgentOverview, useRevokeGrant, useUpdateGrantScopes } from "./api";
import { CopyField } from "./components";
import { GrantCard } from "./GrantCard";
import { ScopePicker } from "./ScopePicker";
import type { AgentScope, Grant, Overview } from "./schemas";
import { agentStrings } from "./strings";

const t = agentStrings.manage;

function ConnectPanel({ servers }: { servers: Overview["servers"] }) {
  return (
    <Panel title={t.connectTitle} description={t.connectHint}>
      <ol className="mb-5 list-decimal space-y-1.5 pl-5 text-sm text-fg">
        {t.steps.map((step) => (
          <li key={step}>{step}</li>
        ))}
      </ol>
      <div className="flex flex-col gap-4">
        {servers.map((server) =>
          !server.canConnect ? (
            <Alert
              key={server.code}
              variant="info"
              message={t.cannotConnect(server.name)}
            />
          ) : server.url ? (
            <CopyField
              key={server.code}
              label={t.url(server.name)}
              value={server.url}
            />
          ) : (
            <Alert key={server.code} variant="warning" message={t.noUrl} />
          ),
        )}
      </div>
    </Panel>
  );
}

function EditScopes({
  grant,
  server,
  onClose,
}: {
  grant: Grant;
  server: Overview["servers"][number] | undefined;
  onClose: () => void;
}) {
  const update = useUpdateGrantScopes();
  const notify = useNotify();
  const [value, setValue] = useState<AgentScope[]>(
    grant.scopes.filter((s): s is AgentScope =>
      ["read", "write", "delete"].includes(s),
    ),
  );
  return (
    <Dialog
      title={t.editTitle(grant.clientName)}
      description={t.editHelp}
      onClose={onClose}
    >
      <ScopePicker
        options={server?.scopes ?? []}
        value={value}
        onChange={setValue}
        disabled={update.isPending}
      />
      <div className="flex flex-wrap justify-end gap-3">
        <Button variant="secondary" onClick={onClose}>
          {t.cancel}
        </Button>
        <Button
          loading={update.isPending}
          loadingLabel={t.saving}
          onClick={() =>
            update.mutate(
              { grantId: grant.id, scopes: value },
              {
                onSuccess: () => {
                  notify(t.saved);
                  onClose();
                },
                onError: (error) =>
                  notify(error.message || t.saveFailed, "error"),
              },
            )
          }
        >
          {t.save}
        </Button>
      </div>
    </Dialog>
  );
}

/** `/agentes`: conectar agentes de IA, ver su actividad, cambiar sus permisos y revocarlos. */
export function Component() {
  const overview = useAgentOverview();
  const revoke = useRevokeGrant();
  const notify = useNotify();
  const [editing, setEditing] = useState<Grant | null>(null);
  const [revoking, setRevoking] = useState<Grant | null>(null);

  return (
    <section className="mx-auto flex w-full max-w-4xl flex-col gap-6 px-4 py-8 sm:px-6">
      <PageHeader
        title={t.title}
        description={t.description}
        eyebrow="Mi espacio"
      />
      {overview.isPending ? (
        <StateView status="loading" title="Cargando…" />
      ) : overview.isError ? (
        <StateView
          status="error"
          title={t.loadError}
          action={
            <Button variant="secondary" onClick={() => void overview.refetch()}>
              {t.retry}
            </Button>
          }
        />
      ) : (
        <Loaded
          data={overview.data}
          onEdit={setEditing}
          onRevoke={setRevoking}
        />
      )}
      {editing ? (
        <EditScopes
          grant={editing}
          server={overview.data?.servers.find((s) => s.code === editing.module)}
          onClose={() => setEditing(null)}
        />
      ) : null}
      {revoking ? (
        <ConfirmDialog
          title={t.revokeTitle(revoking.clientName)}
          message={t.revokeMessage}
          confirmLabel={t.revokeConfirm}
          pendingLabel={t.revoking}
          cancelLabel={t.cancel}
          pending={revoke.isPending}
          onClose={() => setRevoking(null)}
          onConfirm={() =>
            revoke.mutate(revoking.id, {
              onSuccess: () => {
                notify(t.revoked);
                setRevoking(null);
              },
              onError: (error) =>
                notify(error.message || t.revokeFailed, "error"),
            })
          }
        />
      ) : null}
    </section>
  );
}

function Loaded({
  data,
  onEdit,
  onRevoke,
}: {
  data: Overview;
  onEdit: (grant: Grant) => void;
  onRevoke: (grant: Grant) => void;
}) {
  const appName = (code: string) =>
    data.servers.find((s) => s.code === code)?.name ?? code;
  const current = data.grants.filter((g) => g.status === "active");
  const past = data.grants.filter((g) => g.status !== "active");
  return (
    <>
      <ConnectPanel servers={data.servers} />
      <h2 className="text-lg font-semibold text-fg">{t.connectedTitle}</h2>
      {current.length === 0 ? (
        <StateView
          status="empty"
          icon={Plug}
          title={t.connectedEmpty}
          description={t.connectedEmptyHelp}
        />
      ) : (
        current.map((grant) => (
          <GrantCard
            key={grant.id}
            grant={grant}
            appName={appName(grant.module)}
            onEdit={onEdit}
            onRevoke={onRevoke}
          />
        ))
      )}
      {past.length > 0 ? (
        <details className="rounded-2xl border border-line bg-surface p-4">
          <summary className="min-h-11 cursor-pointer text-sm font-semibold text-fg">
            {t.previous} ({past.length})
          </summary>
          <div className="mt-3 flex flex-col gap-4">
            {past.map((grant) => (
              <GrantCard
                key={grant.id}
                grant={grant}
                appName={appName(grant.module)}
                onEdit={onEdit}
                onRevoke={onRevoke}
              />
            ))}
          </div>
        </details>
      ) : null}
    </>
  );
}
