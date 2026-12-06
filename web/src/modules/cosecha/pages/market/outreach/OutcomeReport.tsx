import { useState } from "react";
import { Button, SelectField } from "@/core/ui";
import { useOutcome } from "../../../api/market";
import { FormAlert } from "../../../components/FormAlert";
import { strings } from "../../../strings";
import { toOptions } from "../shared";

const t = strings.market.outreach;

/** Lo que pasó después de un envío (rebote, respuesta, baja o queja): detiene la secuencia y actualiza las métricas. */
export function OutcomeReport({ enrollmentId }: { enrollmentId: string }) {
  const report = useOutcome();
  const [outcome, setOutcome] = useState("");
  return (
    <div className="flex flex-col gap-1">
      <div className="flex flex-wrap items-end gap-2">
        <SelectField
          label={t.reportLabel}
          value={outcome}
          placeholder={strings.common.none}
          options={toOptions(t.outcomes)}
          onChange={(event) => setOutcome(event.target.value)}
        />
        {outcome === "" ? null : (
          <Button
            variant="secondary"
            loading={report.isPending}
            loadingLabel={strings.common.saving}
            onClick={() =>
              report.mutate(
                { enrollmentId, outcome },
                { onSuccess: () => setOutcome("") },
              )
            }
          >
            {strings.common.confirm}
          </Button>
        )}
      </div>
      <FormAlert error={report.error} />
    </div>
  );
}
