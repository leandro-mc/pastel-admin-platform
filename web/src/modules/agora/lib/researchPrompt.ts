import prompt from "../assets/prompt-investigacion-costa-rica.md?raw";

/**
 * El prompt general para la IA de investigación (`assets/prompt-investigacion-costa-rica.md`). Es la única copia: lo que se
 * muestra, se copia y se descarga sale de ese archivo.
 */
export const researchPrompt: string = prompt;

export const researchPromptFiles = {
  md: { name: "prompt-investigacion-costa-rica.md", type: "text/markdown" },
  txt: { name: "prompt-investigacion-costa-rica.txt", type: "text/plain" },
} as const;

/** Descarga un texto como archivo, sin pasar por el servidor. */
export function downloadTextFile(
  content: string,
  file: { name: string; type: string },
): void {
  const url = URL.createObjectURL(
    new Blob([content], { type: `${file.type};charset=utf-8` }),
  );
  const link = document.createElement("a");
  link.href = url;
  link.download = file.name;
  document.body.append(link);
  link.click();
  link.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}
