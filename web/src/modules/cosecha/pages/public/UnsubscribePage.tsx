import { useMutation } from "@tanstack/react-query";
import { useLocation } from "react-router";
import { isApiError } from "@/core/api";
import { Alert, Button } from "@/core/ui";
import { unsubscribe } from "../../api/market";
import { FormAlert } from "../../components/FormAlert";
import { Panel } from "../../components/Panel";
import { strings } from "../../strings";
import { PublicShell } from "./PublicShell";

const t = strings.market.unsubscribe;

/** Baja de los correos (`/cosecha/baja#token`): pide confirmación para que un lector automático de enlaces no la dispare. */
export function Component() {
  const token = useLocation().hash.slice(1);
  const confirm = useMutation({ mutationFn: () => unsubscribe(token) });
  const invalid = isApiError(confirm.error) && confirm.error.isNotFound;
  return (
    <PublicShell title={t.title}>
      <Panel title={t.title}>
        {confirm.isSuccess ? (
          <Alert variant="success" message={t.done} />
        ) : invalid ? (
          <Alert variant="error" message={t.invalid} />
        ) : (
          <>
            <p className="text-sm">{t.body}</p>
            <FormAlert error={confirm.error} />
            <Button
              className="self-start"
              loading={confirm.isPending}
              loadingLabel={strings.common.saving}
              onClick={() => confirm.mutate()}
            >
              {t.confirm}
            </Button>
          </>
        )}
      </Panel>
    </PublicShell>
  );
}
