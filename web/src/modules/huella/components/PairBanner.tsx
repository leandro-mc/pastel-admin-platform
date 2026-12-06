import { Alert, Button } from "@/core/ui";
import type { Pair } from "../api/schemas";
import { languageName, type usePairSync } from "../lib/usePairSync";
import { strings } from "../strings";

const t = strings.studio.editor.pair;

/** Aviso de un documento desactualizado respecto de su pareja (español/inglés), con el botón para ponerlo al día con IA. */
export function PairBanner({
  pair,
  self,
  sync,
}: {
  pair: Pair;
  self: { id: string; language: string; name: string };
  sync: ReturnType<typeof usePairSync>;
}) {
  if (!pair?.pending) return null;
  return (
    <div className="mb-4">
      <Alert
        variant="warning"
        message={
          <span className="flex flex-wrap items-center gap-3">
            <span>
              {t.stale(languageName(pair.twinLanguage), pair.twinName)}
            </span>
            <Button
              variant="tonal"
              type="button"
              loading={sync.running}
              loadingLabel={strings.common.saving}
              onClick={() =>
                void sync.run({
                  id: self.id,
                  language: self.language,
                  name: self.name,
                })
              }
            >
              {t.update}
            </Button>
          </span>
        }
      />
    </div>
  );
}

/** Nota bajo un editor: este documento tiene pareja y al guardar se actualiza la otra. */
export function PairNote({ pair }: { pair: Pair }) {
  return pair ? (
    <p className="text-xs text-fg-secondary">
      {t.freeNote(languageName(pair.twinLanguage))}
    </p>
  ) : null;
}
