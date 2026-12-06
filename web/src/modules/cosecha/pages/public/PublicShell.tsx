import { useEffect, type ReactNode } from "react";
import logo from "../../assets/cosecha-logo.svg";
import { strings } from "../../strings";
import { densityClass } from "../../styles";

/**
 * Marco de las páginas públicas (sin sesión): paleta de Cosecha, sin indexar y sin enviar la dirección —que lleva el
 * token— como referente. El servidor repite ambas cosas en las cabeceras de su API.
 */
export function PublicShell({
  title,
  lang = "es",
  children,
}: {
  title: string;
  lang?: string;
  children: ReactNode;
}) {
  useEffect(() => {
    const created: HTMLElement[] = [];
    for (const [name, content] of [
      ["robots", "noindex, nofollow, noarchive"],
      ["referrer", "no-referrer"],
    ] as const) {
      const meta = document.createElement("meta");
      meta.name = name;
      meta.content = content;
      created.push(meta);
    }
    const icon = document.createElement("link");
    icon.rel = "icon";
    icon.type = "image/svg+xml";
    icon.href = logo;
    created.push(icon);
    document.head.append(...created);
    document.body.dataset.module = "cosecha";
    return () => {
      created.forEach((element) => element.remove());
      delete document.body.dataset.module;
    };
  }, []);

  useEffect(() => {
    const previous = document.title;
    document.title = title;
    return () => {
      document.title = previous;
    };
  }, [title]);

  return (
    <div
      data-module="cosecha"
      lang={lang}
      className={`min-h-dvh bg-app text-fg ${densityClass}`}
    >
      <main className="mx-auto flex w-full max-w-3xl flex-col gap-4 p-4 sm:py-8">
        <p className="flex items-center gap-2 text-sm font-bold text-accent-strong">
          <img src={logo} alt="" className="size-7" />
          {strings.name}
        </p>
        {children}
      </main>
    </div>
  );
}
