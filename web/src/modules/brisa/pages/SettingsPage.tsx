import { BrisaFrame } from "../components/BrisaFrame";
import { SettingsView } from "../components/SettingsView";
import { strings } from "../strings";

export function Component() {
  return (
    <BrisaFrame
      section={strings.nav.settings}
      title={strings.settings.title}
      description={strings.settings.description}
    >
      <SettingsView />
    </BrisaFrame>
  );
}
