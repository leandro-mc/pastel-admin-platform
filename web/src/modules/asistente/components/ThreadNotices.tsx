import { Link } from "react-router";
import { Alert } from "@/core/ui";
import { linkButton } from "@/core/ui/styles";
import { asistentePaths } from "../paths";
import type { ChatState } from "../state/chatTypes";
import { describeError } from "../state/errors";
import { isWaitingForModel } from "../state/chatMessages";
import { strings } from "../strings";

/** Tres puntos que respiran mientras se espera al modelo; con movimiento reducido quedan quietos. */
function TypingDots() {
  return (
    <div className="flex items-center gap-2 text-sm text-muted">
      <span aria-hidden="true" className="flex gap-1">
        {[0, 150, 300].map((delay) => (
          <span
            key={delay}
            style={{ animationDelay: `${delay}ms` }}
            className="size-2 animate-pulse rounded-full bg-accent motion-reduce:animate-none"
          />
        ))}
      </span>
      <span>{strings.thread.working}</span>
    </div>
  );
}

/** Lo que hay debajo del último mensaje: indicador de escritura, aviso de tope o de detención y el error del turno. */
export function ThreadNotices({ state }: { state: ChatState }) {
  const error = state.error ? describeError(state.error) : null;
  return (
    <div className="flex flex-col gap-3">
      {isWaitingForModel(state) ? <TypingDots /> : null}
      {state.phase === "idle" && state.stopReason === "step_limit" ? (
        <Alert variant="info" message={strings.thread.stepLimit} />
      ) : null}
      {state.phase === "idle" && state.stopReason === "cancelled" ? (
        <p className="text-sm text-muted">{strings.thread.stopped}</p>
      ) : null}
      {error ? (
        <Alert
          variant="error"
          message={
            <>
              {error.message}{" "}
              {error.settings ? (
                <Link to={asistentePaths.settings} className={linkButton}>
                  {strings.errors.settingsAction}
                </Link>
              ) : null}
            </>
          }
        />
      ) : null}
    </div>
  );
}
