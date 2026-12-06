import { useState } from "react";
import { Badge, Button, ConfirmDialog } from "@/core/ui";
import { strings } from "../strings";

const t = strings.saveBar;

type Props = {
  /** Hay cambios sin guardar. */
  dirty: boolean;
  saving: boolean;
  /** Impide guardar aunque haya cambios (p. ej. falta un dato obligatorio). */
  blocked?: boolean;
  onSave: () => void;
  /** Vuelve el contenido a como está guardado; se llama tras confirmar. */
  onDiscard: () => void;
  /** Texto del aviso al descartar, según el documento. */
  discardMessage?: string;
};

/**
 * Barra de guardado de los editores: siempre visible al pie (se pega a la ventana mientras el editor esté en pantalla),
 * con el estado («Cambios sin guardar» / «Todo guardado») y los botones «Descartar cambios» y «Guardar cambios».
 */
export function SaveBar({
  dirty,
  saving,
  blocked = false,
  onSave,
  onDiscard,
  discardMessage = t.discardMessage,
}: Props) {
  const [discarding, setDiscarding] = useState(false);
  return (
    <>
      <div className="sticky bottom-2 z-10 flex flex-wrap items-center gap-3 rounded-xl border border-line-strong bg-surface p-2.5 shadow-(--shadow)">
        <Badge variant={dirty ? "warning" : "success"}>
          {dirty ? t.unsaved : t.allSaved}
        </Badge>
        <div className="ml-auto flex flex-wrap gap-2">
          <Button
            variant="secondary"
            type="button"
            disabled={!dirty || saving}
            onClick={() => setDiscarding(true)}
          >
            {t.discard}
          </Button>
          <Button
            variant="primary"
            type="button"
            disabled={!dirty || blocked}
            loading={saving}
            loadingLabel={t.saving}
            onClick={onSave}
          >
            {t.save}
          </Button>
        </div>
      </div>
      {discarding ? (
        <ConfirmDialog
          title={t.discardTitle}
          message={discardMessage}
          confirmLabel={t.discard}
          cancelLabel={strings.common.cancel}
          onClose={() => setDiscarding(false)}
          onConfirm={() => {
            onDiscard();
            setDiscarding(false);
          }}
        />
      ) : null}
    </>
  );
}
