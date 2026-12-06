import { describe, expect, it } from "vitest";
import { isSafeReturnUrl } from "@/modules/identity/returnUrl";

describe("isSafeReturnUrl", () => {
  it("acepta rutas internas de las apps y de la cuenta", () => {
    expect(isSafeReturnUrl("/balance")).toBe(true);
    expect(isSafeReturnUrl("/huella/estudio?tab=cv")).toBe(true);
    expect(isSafeReturnUrl("/cuenta")).toBe(true);
  });

  it("rechaza destinos externos y rutas que se escapan del sitio", () => {
    expect(isSafeReturnUrl("https://example.org/balance")).toBe(false);
    expect(isSafeReturnUrl("//example.org")).toBe(false);
    expect(isSafeReturnUrl("/\\example.org")).toBe(false);
    expect(isSafeReturnUrl("%2F%2Fexample.org")).toBe(false);
    expect(isSafeReturnUrl(null)).toBe(false);
  });

  it("no devuelve al ingreso ni a la pantalla de cambio de contraseña", () => {
    expect(isSafeReturnUrl("/ingresar")).toBe(false);
    expect(isSafeReturnUrl("/cuenta/contrasena")).toBe(false);
    expect(isSafeReturnUrl("/cuenta/contrasena?x=1")).toBe(false);
    expect(isSafeReturnUrl("/CUENTA/Contrasena/")).toBe(false);
    expect(isSafeReturnUrl(encodeURIComponent("/cuenta/contrasena"))).toBe(
      false,
    );
  });
});
