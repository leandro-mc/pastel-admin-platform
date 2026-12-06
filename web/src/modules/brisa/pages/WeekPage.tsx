import { BrisaFrame } from "../components/BrisaFrame";
import { WeekView } from "../components/WeekView";
import { strings } from "../strings";

export function Component() {
  return (
    <BrisaFrame
      section={strings.nav.week}
      title={strings.week.title}
      description={strings.week.description}
      ownPhoneHeader
    >
      <WeekView />
    </BrisaFrame>
  );
}
