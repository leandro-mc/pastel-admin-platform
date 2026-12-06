import { BrisaFrame } from "../components/BrisaFrame";
import { OverdueView } from "../components/OverdueView";
import { strings } from "../strings";

export function Component() {
  return (
    <BrisaFrame
      section={strings.nav.overdue}
      title={strings.overdue.title}
      description={strings.overdue.description}
    >
      <OverdueView />
    </BrisaFrame>
  );
}
