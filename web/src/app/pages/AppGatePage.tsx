import { CirclePlus } from "lucide-react";
import { useMyApps, useSetMyApp } from "@/core/apps";
import { Alert, Button } from "@/core/ui";
import { strings } from "../strings";
import ForbiddenPage from "./ForbiddenPage";
import LoadingScreen from "./LoadingScreen";
import StatusPage from "./StatusPage";

/** Sin permiso para entrar a una app: si se activa por cuenta propia se ofrece hacerlo; si no, es un 403. */
export default function AppGatePage({ code }: { code: string }) {
  const apps = useMyApps();
  const setApp = useSetMyApp();
  if (apps.isPending) return <LoadingScreen />;
  const app = apps.data?.find((item) => item.code === code && !item.active);
  if (!app) return <ForbiddenPage />;

  return (
    // El botón toma el color de la aplicación que se va a activar.
    <div data-module={code}>
      <StatusPage
        icon={CirclePlus}
        title={strings.activate.title(app.name)}
        message={strings.activate.message}
        action={
          <div className="flex flex-col items-center gap-2">
            {setApp.isError ? (
              <Alert variant="error" message={setApp.error.message} />
            ) : null}
            <Button
              loading={setApp.isPending}
              onClick={() => setApp.mutate({ code, active: true })}
            >
              {strings.activate.button(app.name)}
            </Button>
          </div>
        }
      />
    </div>
  );
}
