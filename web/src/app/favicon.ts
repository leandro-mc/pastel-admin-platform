/**
 * El `index.html` trae el icono de Pastel. Cada aplicación pone el suyo al entrar y lo quita al salir; mientras haya uno
 * ajeno, el de Pastel se aparta (los navegadores no eligen igual entre varios) y vuelve cuando ya no queda ninguno.
 */
export function keepSingleFavicon(): void {
  const head = document.head;
  const base = Array.from(
    head.querySelectorAll<HTMLLinkElement>("link[data-base-icon]"),
  );
  if (base.length === 0) return;

  const sync = () => {
    const own = head.querySelector('link[rel~="icon"]:not([data-base-icon])');
    for (const link of base) {
      if (own && link.isConnected) link.remove();
      else if (!own && !link.isConnected) head.append(link);
    }
  };
  new MutationObserver(sync).observe(head, { childList: true });
  sync();
}
