import type { NavigateOptions } from "react-router";

// Los enlaces de react-aria aceptan `routerOptions`; así viajan al `navigate` de React Router (p. ej. `state`).
declare module "react-aria-components" {
  interface RouterConfig {
    routerOptions: NavigateOptions;
  }
}
