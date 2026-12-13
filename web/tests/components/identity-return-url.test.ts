import { describe, expect, it } from "vitest";
import { isSafeReturnUrl } from "@/modules/identity/returnUrl";

describe("isSafeReturnUrl", () => {
  it("acepta rutas internas de las apps y de la cuenta", () => {
    expect(isSafeReturnUrl("/balance")).toBe(true);
    expect(isSafeReturnUrl("/huella/estudio?tab=cv")).toBe(true);
    expect(isSafeReturnUrl("/cuenta")).toBe(true);
  });

  it("conserva la solicitud de un agente de IA al pasar por el ingreso", () => {
    const query =
      "client_id=pastel_abc&redirect_uri=https%3A%2F%2Fclaude.ai%2Fapi%2Fmcp%2Fauth_callback&response_type=code&state=xyz";
    expect(isSafeReturnUrl(`/agentes/autorizar?${query}`)).toBe(true);
    expect(isSafeReturnUrl("/agentes")).toBe(true);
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
