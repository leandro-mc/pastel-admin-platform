import { ExternalLink, ShieldCheck } from "lucide-react";
import { useMemo, useState } from "react";
import { useSearchParams } from "react-router";
import { isApiError } from "@/core/api";
import { useNotify } from "@/core/notifications";
import { Alert, Button, PageHeader, Panel, StateView } from "@/core/ui";
import { useAuthorizePreview, useDecideAuthorization } from "./api";
import { ScopePicker } from "./ScopePicker";
import { external, safeRedirect } from "./safeRedirect";
import {
  AUTHORIZE_PARAMS,
  type AgentScope,
  type AuthorizeParams,
} from "./schemas";
import { agentStrings } from "./strings";

const t = agentStrings.authorize;

function paramsOf(search: URLSearchParams): AuthorizeParams {
  const result: AuthorizeParams = {};
  for (const key of AUTHORIZE_PARAMS) {
    const value = search.get(key);
    if (value) result[key] = value;
  }
  return result;
}

/**
 * `/agentes/autorizar`: la persona (ya con sesión) decide qué puede hacer el agente que pidió conectarse. El servidor valida la
 * solicitud completa y solo concede niveles que la cuenta posee; esta pantalla solo muestra y reenvía la decisión.
 */
export function Component() {
  const [search] = useSearchParams();
  const params = useMemo(() => paramsOf(search), [search]);
  const preview = useAuthorizePreview(params);
  const decide = useDecideAuthorization();
  const notify = useNotify();
  const [chosen, setChosen] = useState<AgentScope[] | null>(null);
  const [leaving, setLeaving] = useState<{ url: string; host: string } | null>(
    null,
  );

  if (preview.isPending) {
    return (
      <Shell>
        <StateView status="loading" title="Cargando la solicitud…" />
      </Shell>
    );
  }

  if (preview.isError) {
    const forbidden = isApiError(preview.error) && preview.error.status === 403;
    return (
      <Shell>
        <StateView
          status="error"
          title={forbidden ? t.noAccessTitle : t.invalidTitle}
          description={`${preview.error.message} ${forbidden ? "" : t.invalidHelp}`.trim()}
        />
      </Shell>
    );
  }

  const { client, module, scopes } = preview.data;
  const value = chosen ?? scopes.filter((s) => s.selected).map((s) => s.scope);

  function finish(approve: boolean) {
    decide.mutate(
      { params, approve, scopes: value },
      {
        onSuccess: ({ redirectUrl }) => {
          const url = safeRedirect(redirectUrl);
          if (!url) {
            notify(t.unsafeRedirect, "error");
            return;
          }
          setLeaving({ url, host: client.redirectHost });
          external.go(url);
        },
        onError: (error) => notify(error.message || t.failed, "error"),
      },
    );
  }

  if (leaving) {
    return (
      <Shell>
        <StateView
          status="success"
          title={t.returning(leaving.host)}
          description={t.returningHelp}
          action={
            <a
              href={leaving.url}
              rel="noreferrer noopener"
              className="inline-flex min-h-11 items-center gap-2 text-sm font-semibold text-accent-strong underline"
            >
              {t.continue}
              <ExternalLink aria-hidden="true" size={15} />
            </a>
          }
        />
      </Shell>
    );
  }

  return (
    <Shell>
      <PageHeader
        title={t.title(module.name)}
        description={t.lead}
        eyebrow="Agentes de IA"
      />
      <Panel title={t.client}>
        <p className="text-lg font-semibold break-words text-fg">
          «{client.name}»
        </p>
        <p className="mt-1 flex items-center gap-2 text-sm text-muted">
          <ShieldCheck aria-hidden="true" size={16} />
          {t.returnsTo(client.redirectHost)}
        </p>
        <Alert variant="warning" className="mt-4" message={t.unverified} />
      </Panel>
      <Panel title={t.permissions}>
        <ScopePicker
          options={scopes}
          value={value}
          onChange={setChosen}
          disabled={decide.isPending}
        />
        <p className="mt-4 text-sm text-muted">{t.revocable}</p>
        <div className="mt-5 flex flex-wrap justify-end gap-3">
          <Button
            variant="secondary"
            disabled={decide.isPending}
            onClick={() => finish(false)}
          >
            {t.deny}
          </Button>
          <Button
            disabled={decide.isPending}
            loading={decide.isPending}
            loadingLabel={t.approving}
            onClick={() => finish(true)}
          >
            {t.approve}
          </Button>
        </div>
      </Panel>
    </Shell>
  );
}

function Shell({ children }: { children: React.ReactNode }) {
  return (
    <section className="mx-auto flex w-full max-w-2xl flex-col gap-6 px-4 py-8 sm:px-6">
      {children}
    </section>
  );
}
