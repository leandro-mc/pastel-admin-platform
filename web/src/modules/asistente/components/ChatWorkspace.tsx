import { Settings as Cog } from "lucide-react";
import { useState } from "react";
import {
  Link,
  Navigate,
  useLocation,
  useNavigate,
  useSearchParams,
} from "react-router";
import { KEEP_FOCUS } from "@/core/routes";
import { Alert, Badge } from "@/core/ui";
import { linkButton } from "@/core/ui/styles";
import { useConversations, useScopes, useSettings } from "../api/queries";
import {
  ALL_SCOPE,
  LEGACY_PARAM,
  NEW_CONVERSATION,
  asistentePaths,
  conversationPath,
  parseChatPath,
} from "../paths";
import { useAppName } from "../state/useAppName";
import { usePageTitle } from "../state/usePageTitle";
import { strings } from "../strings";
import { ChatPane } from "./ChatPane";
import { ConversationList } from "./ConversationList";

/**
 * Pantalla del chat, la misma para el panel global (`scope = all`) y para la entrada de cada app (`scope = <app>`): lista de
 * conversaciones y conversación abierta. En pantallas anchas se ven juntas; en teléfono, primero la lista y luego el chat.
 * La conversación abierta es una pantalla hija en la dirección (`…/c/<id>` o `…/c/nueva`), así el shell dibuja sus migas y
 * «volver», y «atrás» y recargar funcionan. Las direcciones antiguas `?c=<id>` se redirigen a ella.
 */
export function ChatWorkspace({ scope }: { scope: string }) {
  const [params] = useSearchParams();
  const { pathname } = useLocation();
  const legacy = params.get(LEGACY_PARAM);
  if (legacy)
    return (
      <Navigate
        to={conversationPath(parseChatPath(pathname).base, legacy)}
        state={KEEP_FOCUS}
        replace
      />
    );
  return <Workspace scope={scope} />;
}

function Workspace({ scope }: { scope: string }) {
  usePageTitle(strings.name);
  const { pathname } = useLocation();
  const navigate = useNavigate();
  const [freshToken, setFreshToken] = useState(0);
  const settings = useSettings();
  const scopes = useScopes();
  const conversations = useConversations(scope);
  const appName = useAppName();

  const { base, open } = parseChatPath(pathname);
  const selected = open && open !== NEW_CONVERSATION ? open : null;
  const total = conversations.data?.pages[0]?.total;
  // En teléfono sin conversación abierta, la lista; si todavía no hay conversaciones, directo a escribir.
  const showList = open === null && total !== 0;

  /** Cambia la conversación abierta (`null` vuelve a la lista). `keepFocus`: el foco se queda donde estaba. */
  const go = (next: string | null, replace: boolean, keepFocus = false) =>
    void navigate(next ? conversationPath(base, next) : base, {
      replace,
      state: keepFocus ? KEEP_FOCUS : undefined,
    });
  const startNew = (replace: boolean, keepFocus: boolean) => {
    setFreshToken((token) => token + 1);
    go(NEW_CONVERSATION, replace, keepFocus);
  };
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
      <div className="grid md:grid-cols-[17rem_minmax(0,1fr)]">
        <aside
          aria-label={strings.list.title}
          className={`${showList ? "block" : "hidden"} md:block md:border-r md:border-line md:pr-5`}
        >
          <div className="md:sticky md:top-[calc(var(--shell-topbar-height)+1rem)] md:-mx-1 md:max-h-[calc(100dvh-var(--shell-topbar-height)-2rem)] md:overflow-y-auto md:px-1">
            <ConversationList
              query={conversations}
              scope={scope}
              base={base}
              selected={selected}
              replaceOnPick={open !== null}
              onNew={() => startNew(open !== null, true)}
              onDeleted={(id) => {
                if (id === selected) go(null, true);
              }}
            />
          </div>
        </aside>
        <div
          className={`${showList ? "hidden" : "flex"} min-h-[60dvh] min-w-0 md:flex md:min-h-[calc(100dvh-11rem)] md:pl-5`}
        >
          <ChatPane
            selected={selected}
            freshToken={freshToken}
            scope={scope}
            settings={settings.data}
            onCreated={(id) => go(id, true, true)}
            onDeleted={() => go(null, true)}
            onStartNew={() => startNew(true, false)}
          />
        </div>
      </div>
    </section>
  );
}
