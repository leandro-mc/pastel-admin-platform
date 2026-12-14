import { Settings as Cog } from "lucide-react";
import { useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router";
import { Alert, Badge } from "@/core/ui";
import { linkButton } from "@/core/ui/styles";
import { useConversations, useScopes, useSettings } from "../api/queries";
import {
  ALL_SCOPE,
  NEW_CONVERSATION,
  SELECTED_PARAM,
  asistentePaths,
} from "../paths";
import { useAppName } from "../state/useAppName";
import { usePageTitle } from "../state/usePageTitle";
import { strings } from "../strings";
import { ChatPane } from "./ChatPane";
import { ConversationList } from "./ConversationList";

/**
 * Pantalla del chat, la misma para el panel global (`scope = all`) y para la entrada de cada app (`scope = <app>`): lista de
 * conversaciones y conversación abierta. En pantallas anchas se ven juntas; en teléfono, primero la lista y luego el chat.
 * La conversación abierta vive en la dirección (`?c=<id>` o `?c=nueva`), así «atrás» y recargar funcionan.
 */
export function ChatWorkspace({ scope }: { scope: string }) {
  usePageTitle(strings.name);
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const [freshToken, setFreshToken] = useState(0);
  const settings = useSettings();
  const scopes = useScopes();
  const conversations = useConversations(scope);
  const appName = useAppName();

  const param = params.get(SELECTED_PARAM);
  const selected = param && param !== NEW_CONVERSATION ? param : null;
  const total = conversations.data?.pages[0]?.total;
  // En teléfono sin `?c`, la lista; si todavía no hay conversaciones, directo a escribir.
  const showList = param === null && total !== 0;

  const go = (next: string | null, replace = false) =>
    void navigate(
      { search: next ? `?${SELECTED_PARAM}=${next}` : "" },
      { replace },
    );
  const provider = settings.data?.providers.find(
    (p) => p.id === settings.data.provider,
  );
  const unavailable =
    scope !== ALL_SCOPE &&
    scopes.data &&
    !scopes.data.apps.some((app) => app.code === scope);

  return (
    <section className="mx-auto flex w-full max-w-6xl flex-col gap-3 p-3 sm:p-5">
      <header className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <h1 className="text-xl font-semibold tracking-tight text-fg">
          {strings.name}
        </h1>
        <Badge variant="accent">
          {scope === ALL_SCOPE
            ? strings.scope.all
            : strings.scope.only(appName(scope))}
        </Badge>
        <span className="flex-1" />
        {settings.data?.configured && provider ? (
          <span className="max-w-full truncate text-sm text-muted">
            {strings.model(
              provider.label,
              settings.data.model ?? provider.defaultModel,
            )}
          </span>
        ) : null}
        <Link to={asistentePaths.settings} className={`${linkButton} gap-1`}>
          <Cog aria-hidden="true" className="size-4" />
          {strings.settingsLink}
        </Link>
      </header>
      {unavailable ? (
        <Alert variant="warning" message={strings.noTools(appName(scope))} />
      ) : null}
      <div className="grid items-start gap-4 md:grid-cols-[17rem_minmax(0,1fr)]">
        <aside
          aria-label={strings.list.title}
          className={`${showList ? "block" : "hidden"} md:sticky md:top-[calc(var(--shell-topbar-height)+1rem)] md:block md:max-h-[calc(100dvh-var(--shell-topbar-height)-2rem)] md:overflow-y-auto`}
        >
          <ConversationList
            query={conversations}
            scope={scope}
            selected={selected}
            onNew={() => {
              setFreshToken((token) => token + 1);
              go(NEW_CONVERSATION);
            }}
            onDeleted={(id) => {
              if (id === selected) go(null, true);
            }}
          />
        </aside>
        <div
          className={`${showList ? "hidden" : "flex"} min-h-[60dvh] min-w-0 md:flex md:min-h-[calc(100dvh-11rem)]`}
        >
          <ChatPane
            selected={selected}
            freshToken={freshToken}
            scope={scope}
            settings={settings.data}
            onCreated={(id) => go(id, true)}
            onDeleted={() => go(null, true)}
            onOpenList={() => go(null)}
            onStartNew={() => {
              setFreshToken((token) => token + 1);
              go(NEW_CONVERSATION);
            }}
          />
        </div>
      </div>
    </section>
  );
}
