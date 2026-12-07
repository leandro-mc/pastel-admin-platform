import { useRef, useState, type ReactNode } from "react";
import { Alert, Button } from "@/core/ui";
import { inputClass, labelClass } from "@/core/ui/styles";
import { describeError } from "../lib/format";
import {
  MAX_IMPORT_ITEMS,
  readImportText,
  type ImportParseFailure,
} from "../lib/importInput";
import { useLeaveGuard } from "../lib/useLeaveGuard";
import { LeaveGuard } from "./LeaveGuard";
import { Section } from "./Section";
import { compactButton } from "./styles";
import { TextAreaField } from "./TextAreaField";

export type ImportFormTexts = {
  importTitle: string;
  importDescription: string;
  fileLabel: string;
  textLabel: string;
  textHint: string;
  review: string;
  working: string;
  parse: {
    empty: string;
    invalid: string;
    none: string;
    tooMany: (max: number) => string;
    fileFailed: string;
  };
};

/**
 * Subir o pegar lo que entregó la IA y pedir su revisión o su importación. Lo comparten el importador de investigaciones y el de
 * noticias; cada uno decide qué hace con los elementos leídos (`onRun`) y qué muestra del resultado (`children`).
 */
export function ImportForm({
  id,
  texts,
  importLabel,
  pending,
  error,
  disabled = false,
  options,
  onRun,
  onInputChange,
  children,
}: {
  /** Prefijo de los ids del campo de archivo. */
  id: string;
  texts: ImportFormTexts;
  /** Lo que dice la acción que importa de verdad. */
  importLabel: string;
  pending: boolean;
  /** El error de la última importación, o `null`. */
  error: unknown;
  /** Sin permiso para importar: la revisión y la importación quedan apagadas. */
  disabled?: boolean;
  /** Opciones propias del importador, entre el texto y las acciones. */
  options?: ReactNode;
  /** Se llama con lo leído; `clear` vacía el campo (para cuando todo entró). */
  onRun: (items: unknown[], dryRun: boolean, clear: () => void) => void;
  /** Cambió el contenido (otro archivo): el resultado anterior ya no corresponde. */
  onInputChange: () => void;
  /** El resultado, debajo del formulario. */
  children?: ReactNode;
}) {
  const [text, setText] = useState("");
  const [problem, setProblem] = useState<string | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);
  const { blocker } = useLeaveGuard(text.trim() !== "");

  const parseMessage = (reason: ImportParseFailure) =>
    reason === "tooMany"
      ? texts.parse.tooMany(MAX_IMPORT_ITEMS)
      : texts.parse[reason];

  const onFile = async (file: File | undefined) => {
    if (!file) return;
    try {
      setText(await file.text());
      setProblem(null);
      onInputChange();
    } catch {
      setProblem(texts.parse.fileFailed);
    }
    if (fileInput.current) fileInput.current.value = "";
  };

  const run = (dryRun: boolean) => {
    const parsed = readImportText(text);
    if (!parsed.ok) {
      setProblem(parseMessage(parsed.reason));
      return;
    }
    setProblem(null);
    onRun(parsed.items, dryRun, () => setText(""));
  };

  return (
    <>
      <Section title={texts.importTitle} description={texts.importDescription}>
        <div className="flex flex-col gap-3">
          <div className="flex flex-col gap-1.5">
            <label htmlFor={`${id}-file`} className={labelClass}>
              {texts.fileLabel}
            </label>
            <input
              ref={fileInput}
              id={`${id}-file`}
              type="file"
              accept=".json,.txt,application/json,text/plain"
              onChange={(event) => void onFile(event.target.files?.[0])}
              className={`${inputClass} py-1.5 text-sm file:mr-3 file:rounded-md file:border-0 file:bg-accent-soft file:px-3 file:py-1.5 file:text-sm file:font-semibold file:text-accent-strong`}
            />
          </div>
          <TextAreaField
            label={texts.textLabel}
            hint={texts.textHint}
            rows={10}
            spellCheck={false}
            value={text}
            onChange={(event) => setText(event.target.value)}
          />
          {options}
          {problem ? <Alert variant="error" message={problem} /> : null}
          {error ? (
            <Alert variant="error" message={describeError(error)} />
          ) : null}
          <div className="flex flex-wrap gap-2">
            <Button
              variant="secondary"
              className={compactButton}
              disabled={pending || disabled}
              onClick={() => run(true)}
            >
              {pending ? texts.working : texts.review}
            </Button>
            <Button
              variant="primary"
              className={compactButton}
              disabled={pending || disabled}
              onClick={() => run(false)}
            >
              {importLabel}
            </Button>
          </div>
        </div>
      </Section>
      {children}
      <LeaveGuard blocker={blocker} />
    </>
  );
}
