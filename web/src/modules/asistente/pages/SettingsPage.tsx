import { Alert, Button, PageHeader, Panel, StateView } from "@/core/ui";
import { useSettings } from "../api/queries";
import { PrivacyNotice } from "../components/PrivacyNotice";
import { SettingsForm } from "../components/SettingsForm";
import { usePageTitle } from "../state/usePageTitle";
import { strings } from "../strings";

/** `/asistente/ajustes`: proveedor, modelo y clave del asistente de esta persona. */
export function Component() {
  usePageTitle(strings.settings.title);
  const settings = useSettings();
  const t = strings.settings;

  return (
    <section className="mx-auto flex w-full max-w-2xl flex-col gap-4 p-3 sm:p-5">
      <PageHeader title={t.title} description={t.description} />
      <PrivacyNotice />
      {settings.isPending ? (
        <StateView status="loading" title={strings.loading} />
      ) : settings.isError ? (
        <StateView
          status="error"
          title={strings.list.loadFailed}
          action={
            <Button onClick={() => void settings.refetch()}>
              {strings.retry}
            </Button>
          }
        />
      ) : (
        <Panel>
          {settings.data.configured ? null : (
            <Alert variant="info" message={t.notConfigured} className="mb-4" />
          )}
          <SettingsForm settings={settings.data} />
        </Panel>
      )}
    </section>
  );
}
