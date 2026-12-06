import { BrisaFrame } from "../components/BrisaFrame";
import { MonthView } from "../components/MonthView";
import { strings } from "../strings";

export function Component() {
  return (
    <BrisaFrame
      section={strings.nav.month}
      title={strings.month.title}
      description={strings.month.hint}
    >
      <MonthView />
    </BrisaFrame>
  );
}
