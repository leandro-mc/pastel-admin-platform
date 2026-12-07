import {
  Bold,
  Heading2,
  Heading3,
  Italic,
  Link2,
  List,
  ListOrdered,
  Pilcrow,
  Quote,
  Redo2,
  Undo2,
  type LucideIcon,
} from "lucide-react";
import {
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type ClipboardEvent,
  type FormEvent,
  type KeyboardEvent,
} from "react";
import { Button, Dialog, TextField } from "@/core/ui";
import { focusClass, labelClass } from "@/core/ui/styles";
import { domToMarkdown } from "../lib/richText/domToMarkdown";
import {
  activeBlock,
  applyBlock,
  closestLink,
  getOffsets,
  setOffsets,
  type ActiveBlock,
  type BlockKind,
  type SelectionOffsets,
} from "../lib/richText/editing";
import { markdownToFragment } from "../lib/richText/markdownToDom";
import { pastedContent } from "../lib/richText/paste";
import { isSafeHref } from "../lib/markdown";
import { strings } from "../strings";

const t = strings.editorial.editor.rich;

/** Pasos de «Deshacer» que se conservan. */
const MAX_HISTORY = 80;
/** Lo que se escribe sin pausa mayor a esto cuenta como un solo paso de «Deshacer». */
const TYPING_WINDOW_MS = 700;

/** Estilo del texto del editor: el mismo que ve quien lee la pieza (`MarkdownView`). */
const prose = [
  "[&>*+*]:mt-3",
  "[&_h2]:mt-6 [&_h2]:text-lg [&_h2]:font-bold [&_h2]:tracking-tight",
  "[&_h3]:mt-5 [&_h3]:text-base [&_h3]:font-semibold",
  "[&_h4]:mt-3 [&_h4]:font-semibold",
  "[&_p]:leading-relaxed",
  "[&_a]:font-medium [&_a]:text-accent-strong [&_a]:underline [&_a]:underline-offset-4",
  "[&_blockquote]:flex [&_blockquote]:flex-col [&_blockquote]:gap-2 [&_blockquote]:border-l-4 [&_blockquote]:border-accent [&_blockquote]:pl-4 [&_blockquote]:text-fg-secondary",
  "[&_ul]:list-disc [&_ul]:pl-6 [&_ol]:list-decimal [&_ol]:pl-6 [&_li]:leading-relaxed [&_li+li]:mt-1",
  "[&_pre]:overflow-x-auto [&_pre]:rounded-lg [&_pre]:bg-surface-sunken [&_pre]:p-3 [&_pre]:font-mono [&_pre]:text-sm",
  "[&_code]:rounded [&_code]:bg-surface-sunken [&_code]:px-1 [&_code]:font-mono [&_code]:text-[0.9em]",
  "[&_hr]:border-line",
].join(" ");

type Snapshot = { nodes: DocumentFragment; offsets: SelectionOffsets | null };

type Active = { block: ActiveBlock; bold: boolean; italic: boolean };

type LinkDraft = {
  url: string;
  hasLink: boolean;
  offsets: SelectionOffsets | null;
};

/** Único punto que usa `execCommand`: no hay otra API del navegador para dar formato a texto editable. */
function exec(command: string, value?: string): boolean {
  try {
    // eslint-disable-next-line @typescript-eslint/no-deprecated -- sin alternativa estándar para editar texto enriquecido
    return document.execCommand(command, false, value);
  } catch {
    return false;
  }
}

function commandState(command: "bold" | "italic"): boolean {
  try {
    // eslint-disable-next-line @typescript-eslint/no-deprecated -- ver `exec`
    return document.queryCommandState(command);
  } catch {
    return false;
  }
}

/** Dirección que acepta el enlace: se completa `https://` o `mailto:` y se rechaza lo inseguro (`javascript:`…). */
export function normalizeLink(raw: string): string | null {
  const value = raw.trim();
  if (value === "") return null;
  const candidate = /^[a-z][a-z0-9+.-]*:/i.test(value)
    ? value
    : /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value)
      ? `mailto:${value}`
      : `https://${value}`;
  return isSafeHref(candidate) ? candidate : null;
}

const toolButton = `inline-grid size-8 shrink-0 place-items-center rounded-md text-fg-secondary hover:bg-accent-soft hover:text-fg aria-pressed:bg-accent-soft aria-pressed:text-accent-strong disabled:cursor-not-allowed disabled:opacity-40 pointer-coarse:size-11 ${focusClass}`;

function ToolButton({
  icon: Icon,
  label,
  onClick,
  pressed,
  disabled,
}: {
  icon: LucideIcon;
  label: string;
  onClick: () => void;
  pressed?: boolean;
  disabled: boolean;
}) {
  return (
    <button
      type="button"
      title={label}
      aria-label={label}
      aria-pressed={pressed}
      disabled={disabled}
      // El botón no debe quitarle el foco ni la selección al texto.
      onMouseDown={(event) => event.preventDefault()}
      onClick={onClick}
      className={toolButton}
    >
      <Icon aria-hidden="true" size={17} />
    </button>
  );
}

const Divider = () => (
  <span aria-hidden="true" className="mx-1 h-5 w-px shrink-0 bg-line" />
);

function LinkDialog({
  draft,
  onApply,
  onRemove,
  onClose,
}: {
  draft: LinkDraft;
  onApply: (url: string) => void;
  onRemove: () => void;
  onClose: () => void;
}) {
  const [url, setUrl] = useState(draft.url);
  const [error, setError] = useState<string>();
  const submit = (event: FormEvent) => {
    event.preventDefault();
    // El diálogo vive en un portal, pero los eventos de React suben por el árbol: sin esto «Aplicar» también enviaría
    // el formulario de la pieza que contiene al editor.
    event.stopPropagation();
    const normalized = normalizeLink(url);
    if (normalized === null) setError(t.linkInvalid);
    else onApply(normalized);
  };
  return (
    <Dialog title={t.linkTitle} description={t.linkHint} onClose={onClose}>
      <form className="flex flex-col gap-4" onSubmit={submit} noValidate>
        <TextField
          label={t.linkField}
          value={url}
          inputMode="url"
          autoComplete="off"
          placeholder="https://"
          error={error}
          onChange={(event) => {
            setUrl(event.target.value);
            setError(undefined);
          }}
        />
        <div className="flex flex-wrap justify-end gap-2">
          {draft.hasLink ? (
            <Button variant="quietDanger" onClick={onRemove}>
              {t.linkRemove}
            </Button>
          ) : null}
          <Button variant="ghost" onClick={onClose}>
            {strings.editorial.common.cancel}
          </Button>
          <Button type="submit">{t.linkApply}</Button>
        </div>
      </form>
    </Dialog>
  );
}

/**
 * Editor de texto enriquecido para el cuerpo de una pieza. Quien escribe ve el resultado (títulos, negritas, listas, citas,
 * enlaces) sin saber Markdown; por debajo se guarda Markdown, el mismo formato de siempre, así que la pieza se lee igual en
 * todas partes. Lo que se pega desde Word, Google Docs o una página web se limpia, y el Markdown pegado como texto se
 * interpreta. Sin dependencias: el formato en línea lo hace el navegador y los bloques, `lib/richText/editing.ts`.
 *
 * Es un componente no controlado en el sentido práctico: el contenido vive en el DOM y hacia afuera sale como Markdown en
 * `onChange`; `value` solo se vuelca de nuevo si cambia desde afuera (por ejemplo al recargar la pieza).
 */
export function RichTextEditor({
  label,
  hint,
  error,
  value,
  onChange,
  disabled = false,
  maxLength = 60_000,
}: {
  label: string;
  hint?: string;
  error?: string;
  value: string;
  onChange: (markdown: string) => void;
  disabled?: boolean;
  maxLength?: number;
}) {
  const id = useId();
  const rootRef = useRef<HTMLDivElement>(null);
  const lastMarkdown = useRef<string | null>(null);
  const savedSelection = useRef<SelectionOffsets | null>(null);
  const history = useRef<{ stack: Snapshot[]; index: number; at: number }>({
    stack: [],
    index: -1,
    at: 0,
  });
  /** La próxima edición abre un paso nuevo de «Deshacer» en vez de sumarse al de escribir. */
  const nextStep = useRef(false);
  const [empty, setEmpty] = useState(value.trim() === "");
  const [length, setLength] = useState(value.length);
  const [active, setActive] = useState<Active>({
    block: null,
    bold: false,
    italic: false,
  });
  const [linkDraft, setLinkDraft] = useState<LinkDraft | null>(null);

  /* ----- Historial propio: el del navegador no ve los cambios de bloque, así que se lleva uno aparte ----- */

  const snapshot = (): Snapshot => {
    const nodes = document.createDocumentFragment();
    const root = rootRef.current;
    for (const child of Array.from(root?.childNodes ?? [])) {
      nodes.append(child.cloneNode(true));
    }
    return { nodes, offsets: root ? getOffsets(root) : null };
  };

  const record = (coalesce: boolean) => {
    const h = history.current;
    const now = Date.now();
    const entry = snapshot();
    if (
      coalesce &&
      h.index > 0 &&
      h.index === h.stack.length - 1 &&
      now - h.at < TYPING_WINDOW_MS
    ) {
      h.stack[h.index] = entry;
    } else {
      h.stack = [...h.stack.slice(0, h.index + 1), entry].slice(-MAX_HISTORY);
      h.index = h.stack.length - 1;
    }
    h.at = now;
  };

  /** Lleva el contenido a Markdown y avisa hacia afuera. */
  const publish = () => {
    const root = rootRef.current;
    if (!root) return;
    const markdown = domToMarkdown(root);
    lastMarkdown.current = markdown;
    setEmpty(markdown === "");
    setLength(markdown.length);
    onChange(markdown);
  };

  const commit = (coalesce: boolean) => {
    publish();
    record(coalesce);
  };

  const load = (markdown: string) => {
    const root = rootRef.current;
    if (!root) return;
    root.replaceChildren(markdownToFragment(markdown, document));
    lastMarkdown.current = markdown;
    setEmpty(markdown.trim() === "");
    setLength(markdown.length);
    history.current = { stack: [snapshot()], index: 0, at: 0 };
  };

  const restore = (entry: Snapshot) => {
    const root = rootRef.current;
    if (!root) return;
    root.replaceChildren(
      ...Array.from(entry.nodes.cloneNode(true).childNodes),
    );
    if (entry.offsets) setOffsets(root, entry.offsets);
    history.current.at = 0;
    publish();
  };

  const undo = () => {
    const h = history.current;
    const entry = h.stack[h.index - 1];
    if (!entry) return;
    h.index -= 1;
    restore(entry);
  };

  const redo = () => {
    const h = history.current;
    const entry = h.stack[h.index + 1];
    if (!entry) return;
    h.index += 1;
    restore(entry);
  };

  // Carga el contenido al montar y cada vez que `value` cambia desde afuera (no por lo que se escribe aquí).
  useLayoutEffect(() => {
    if (lastMarkdown.current !== value) load(value);
  });

  // La selección y el estado de los botones siguen al cursor.
  useEffect(() => {
    const onSelectionChange = () => {
      const root = rootRef.current;
      const anchor = document.getSelection()?.anchorNode ?? null;
      if (!root || !anchor || !root.contains(anchor)) return;
      savedSelection.current = getOffsets(root);
      const next: Active = {
        block: activeBlock(root),
        bold: commandState("bold"),
        italic: commandState("italic"),
      };
      setActive((current) =>
        current.block === next.block &&
        current.bold === next.bold &&
        current.italic === next.italic
          ? current
          : next,
      );
    };
    document.addEventListener("selectionchange", onSelectionChange);
    return () =>
      document.removeEventListener("selectionchange", onSelectionChange);
  }, []);

  // «Deshacer» y «Rehacer» desde el menú del navegador o del teléfono pasan por el historial propio.
  useEffect(() => {
    const root = rootRef.current;
    if (!root) return;
    const onBeforeInput = (event: InputEvent) => {
      if (event.inputType === "historyUndo") {
        event.preventDefault();
        undo();
      } else if (event.inputType === "historyRedo") {
        event.preventDefault();
        redo();
      }
    };
    root.addEventListener("beforeinput", onBeforeInput);
    return () => root.removeEventListener("beforeinput", onBeforeInput);
  });

  /* ----- Acciones ----- */

  const focusEditor = () => {
    const root = rootRef.current;
    if (!root) return;
    if (document.activeElement !== root) root.focus({ preventScroll: true });
    if (savedSelection.current) setOffsets(root, savedSelection.current);
  };

  const inlineCommand = (command: "bold" | "italic") => {
    focusEditor();
    nextStep.current = true;
    exec(command);
  };

  const blockCommand = (kind: BlockKind) => {
    const root = rootRef.current;
    if (!root) return;
    focusEditor();
    applyBlock(root, kind);
    savedSelection.current = getOffsets(root);
    commit(false);
  };

  const openLink = () => {
    const root = rootRef.current;
    if (!root || disabled) return;
    const link = closestLink(root);
    setLinkDraft({
      url: link?.getAttribute("href") ?? "",
      hasLink: link !== null,
      offsets: savedSelection.current ?? getOffsets(root),
    });
  };

  const closeLink = () => {
    setLinkDraft(null);
    // Al cerrar el diálogo el foco vuelve al texto, donde estaba la persona.
    requestAnimationFrame(focusEditor);
  };

  const applyLink = (url: string) => {
    const root = rootRef.current;
    const draft = linkDraft;
    if (!root || !draft) return;
    setLinkDraft(null);
    requestAnimationFrame(() => {
      root.focus({ preventScroll: true });
      if (draft.offsets) setOffsets(root, draft.offsets);
      const existing = closestLink(root);
      if (existing) {
        existing.setAttribute("href", url);
        commit(false);
        return;
      }
      nextStep.current = true;
      const selection = document.getSelection();
      if (selection && !selection.isCollapsed) {
        exec("createLink", url);
      } else {
        // Sin texto seleccionado, el enlace muestra su propia dirección.
        const anchor = document.createElement("a");
        anchor.setAttribute("href", url);
        anchor.textContent = url;
        const holder = document.createElement("div");
        holder.append(anchor);
        exec("insertHTML", holder.innerHTML);
      }
    });
  };

  const removeLink = () => {
    const root = rootRef.current;
    const draft = linkDraft;
    if (!root || !draft) return;
    setLinkDraft(null);
    requestAnimationFrame(() => {
      root.focus({ preventScroll: true });
      if (draft.offsets) setOffsets(root, draft.offsets);
      const existing = closestLink(root);
      if (!existing) return;
      const range = document.createRange();
      range.selectNodeContents(existing);
      const selection = document.getSelection();
      selection?.removeAllRanges();
      selection?.addRange(range);
      nextStep.current = true;
      exec("unlink");
    });
  };

  const onInput = () => {
    const fresh = nextStep.current;
    nextStep.current = false;
    commit(!fresh);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const mod = event.ctrlKey || event.metaKey;
    const key = event.key.toLowerCase();
    if (mod && key === "z") {
      event.preventDefault();
      if (event.shiftKey) redo();
      else undo();
    } else if (mod && key === "y") {
      event.preventDefault();
      redo();
    } else if (mod && key === "k") {
      event.preventDefault();
      openLink();
    } else if (event.key === "Enter" && event.shiftKey && !mod) {
      // El Markdown no tiene saltos de línea suaves: Mayús+Enter abre un párrafo, como Enter.
      event.preventDefault();
      nextStep.current = true;
      exec("insertParagraph");
    }
  };

  const onPaste = (event: ClipboardEvent<HTMLDivElement>) => {
    event.preventDefault();
    if (disabled) return;
    const data = event.clipboardData;
    const pasted = pastedContent(data);
    if (!pasted) return;
    const plain = data.getData("text/plain").trim();
    const selection = document.getSelection();
    nextStep.current = true;

    // Una dirección pegada sobre texto seleccionado lo convierte en enlace.
    if (
      pasted.source !== "html" &&
      selection &&
      !selection.isCollapsed &&
      /^https?:\/\/\S+$/i.test(plain) &&
      isSafeHref(plain)
    ) {
      exec("createLink", plain);
      return;
    }
    // Una sola línea de texto simple se inserta donde está el cursor, sin abrir párrafos.
    if (pasted.source === "text" && !plain.includes("\n")) {
      exec("insertText", plain);
      return;
    }

    const fragment = markdownToFragment(pasted.markdown, document);
    const only =
      fragment.childNodes.length === 1 ? fragment.firstChild : null;
    const holder = document.createElement("div");
    if (only?.nodeName === "P") holder.append(...Array.from(only.childNodes));
    else holder.append(fragment);
    if (!exec("insertHTML", holder.innerHTML)) {
      const range = selection?.rangeCount ? selection.getRangeAt(0) : null;
      if (!range) return;
      range.deleteContents();
      range.insertNode(markdownToFragment(pasted.markdown, document));
      commit(false);
    }
  };

  const describedBy =
    [hint ? `${id}-hint` : null, error ? `${id}-error` : null]
      .filter(Boolean)
      .join(" ") || undefined;
  const over = length > maxLength;

  return (
    <div className="flex flex-col gap-1.5">
      <span id={`${id}-label`} className={labelClass}>
        {label}
      </span>
      <div
        className={`rounded-lg border bg-surface focus-within:ring-3 focus-within:ring-accent-strong/45 ${
          error || over ? "border-danger" : "border-line-strong"
        }`}
      >
        <div
          role="toolbar"
          aria-label={t.toolbar}
          aria-controls={`${id}-body`}
          className="sticky top-0 z-10 flex flex-wrap items-center gap-0.5 rounded-t-lg border-b border-line bg-surface-sunken px-1.5 py-1"
        >
          <ToolButton
            icon={Pilcrow}
            label={t.paragraph}
            pressed={active.block === "p"}
            disabled={disabled}
            onClick={() => blockCommand("p")}
          />
          <ToolButton
            icon={Heading2}
            label={t.title}
            pressed={active.block === "h2"}
            disabled={disabled}
            onClick={() => blockCommand("h2")}
          />
          <ToolButton
            icon={Heading3}
            label={t.subtitle}
            pressed={active.block === "h3"}
            disabled={disabled}
            onClick={() => blockCommand("h3")}
          />
          <Divider />
          <ToolButton
            icon={Bold}
            label={t.bold}
            pressed={active.bold}
            disabled={disabled}
            onClick={() => inlineCommand("bold")}
          />
          <ToolButton
            icon={Italic}
            label={t.italic}
            pressed={active.italic}
            disabled={disabled}
            onClick={() => inlineCommand("italic")}
          />
          <ToolButton
            icon={Link2}
            label={t.link}
            disabled={disabled}
            onClick={openLink}
          />
          <Divider />
          <ToolButton
            icon={List}
            label={t.bullets}
            pressed={active.block === "ul"}
            disabled={disabled}
            onClick={() => blockCommand("ul")}
          />
          <ToolButton
            icon={ListOrdered}
            label={t.numbers}
            pressed={active.block === "ol"}
            disabled={disabled}
            onClick={() => blockCommand("ol")}
          />
          <ToolButton
            icon={Quote}
            label={t.quote}
            pressed={active.block === "quote"}
            disabled={disabled}
            onClick={() => blockCommand("quote")}
          />
          <Divider />
          <ToolButton
            icon={Undo2}
            label={t.undo}
            disabled={disabled}
            onClick={() => {
              focusEditor();
              undo();
            }}
          />
          <ToolButton
            icon={Redo2}
            label={t.redo}
            disabled={disabled}
            onClick={() => {
              focusEditor();
              redo();
            }}
          />
        </div>

        <div className="relative">
          {empty && !disabled ? (
            <p
              aria-hidden="true"
              className="pointer-events-none absolute inset-x-4 top-3 text-muted"
            >
              {t.placeholder}
            </p>
          ) : null}
          <div
            ref={rootRef}
            id={`${id}-body`}
            role="textbox"
            aria-multiline="true"
            aria-labelledby={`${id}-label`}
            aria-describedby={describedBy}
            aria-invalid={error || over ? true : undefined}
            aria-readonly={disabled || undefined}
            tabIndex={disabled ? -1 : 0}
            contentEditable={!disabled}
            spellCheck
            lang="es"
            onFocus={() => {
              // Párrafos con `<p>` y estilos con etiquetas (no con `style`, que la política de seguridad no permite).
              exec("defaultParagraphSeparator", "p");
              exec("styleWithCSS", "false");
            }}
            onInput={onInput}
            onKeyDown={onKeyDown}
            onPaste={onPaste}
            onDrop={(event) => event.preventDefault()}
            className={`min-h-72 px-4 py-3 text-[0.9375rem] text-fg outline-none ${prose}`}
          />
        </div>
      </div>

      <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-1">
        <div className="min-w-0 flex-1">
          {hint ? (
            <p id={`${id}-hint`} className="text-sm text-muted">
              {hint}
            </p>
          ) : null}
          {error ? (
            <p id={`${id}-error`} className="text-sm text-danger">
              {error}
            </p>
          ) : null}
        </div>
        <p
          className={`shrink-0 text-xs tabular-nums ${over ? "font-semibold text-danger" : "text-muted"}`}
        >
          {t.counter(length, maxLength)}
        </p>
      </div>

      {linkDraft ? (
        <LinkDialog
          draft={linkDraft}
          onApply={applyLink}
          onRemove={removeLink}
          onClose={closeLink}
        />
      ) : null}
    </div>
  );
}
