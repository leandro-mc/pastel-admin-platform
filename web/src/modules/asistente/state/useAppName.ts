import { useScopes } from "../api/queries";

const capitalize = (code: string) =>
  code ? code[0]!.toUpperCase() + code.slice(1) : code;

/** Nombre visible de una app a partir de su código (usa la lista del servidor; sin ella, el código con mayúscula). */
export function useAppName(): (code: string) => string {
  const scopes = useScopes();
  return (code) =>
    scopes.data?.apps.find((app) => app.code === code)?.name ??
    capitalize(code);
}
