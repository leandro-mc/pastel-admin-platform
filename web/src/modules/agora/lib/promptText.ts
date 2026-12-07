/** Utilidades de texto comunes a los prompts para la IA (investigaciones y noticias). */

export type PromptFile = { name: string; type: string };

/** Una celda de tabla Markdown: sin saltos de línea ni barras que la rompan. */
export const cell = (text: string | null | undefined): string =>
  (text ?? "")
    .replace(/\s*\r?\n\s*/g, " ")
    .replace(/\|/g, "/")
    .trim();

/** Lo que sigue a la primera línea de un elemento de lista se sangra para que siga dentro de él. */
export const inBullet = (text: string): string =>
  text.trim().replace(/\r?\n/g, "\n  ");

/** Descarga un texto como archivo, sin pasar por el servidor. */
export function downloadTextFile(content: string, file: PromptFile): void {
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
