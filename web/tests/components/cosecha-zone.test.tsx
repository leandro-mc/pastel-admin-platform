import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderHook, waitFor } from "@testing-library/react";
import type { ReactNode } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "../../src/core/api/errors";
import { useFormatDateTime } from "../../src/modules/cosecha/api/zone";
import {
  formatDate,
  formatDateTime,
  todayIso,
} from "../../src/modules/cosecha/format";

const state = vi.hoisted(() => ({ get: vi.fn() }));

vi.mock("@/core/api", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/core/api")>();
  return { ...actual, api: { ...actual.api, get: state.get } };
});

/** 03:30 UTC: 21:30 del 15 en Costa Rica y ya 12:30 del 16 en Tokio. */
const NEAR_MIDNIGHT = "2026-12-16T03:30:00Z";
const costaRica = formatDateTime(NEAR_MIDNIGHT, "America/Costa_Rica");

function wrapper({ children }: { children: ReactNode }) {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return <QueryClientProvider client={client}>{children}</QueryClientProvider>;
}

afterEach(() => vi.useRealTimers());

describe("Cosecha: instantes en la zona de la persona", () => {
  it("muestra el instante en la zona indicada", () => {
    const tokyo = formatDateTime(NEAR_MIDNIGHT, "Asia/Tokyo");

    expect(costaRica).toContain("15/12");
    expect(costaRica).toMatch(/(9|21):30/);
    expect(tokyo).toContain("16/12");
    expect(tokyo).toMatch(/12:30/);
  });

  it("sin zona o con una desconocida usa Costa Rica y no falla", () => {
    expect(formatDateTime(NEAR_MIDNIGHT)).toBe(costaRica);
    expect(formatDateTime(NEAR_MIDNIGHT, null)).toBe(costaRica);
    expect(formatDateTime(NEAR_MIDNIGHT, "Not/AZone")).toBe(costaRica);
    expect(formatDateTime(NEAR_MIDNIGHT, "../../etc/passwd")).toBe(costaRica);
  });

  it("aplica el horario de verano de la zona según la fecha", () => {
    const winter = formatDateTime("2026-01-15T17:00:00Z", "America/New_York");
    const summer = formatDateTime("2026-07-15T17:00:00Z", "America/New_York");

    expect(winter).toMatch(/\b12:00/);
    expect(summer).toMatch(/\b(1|13):00/);
  });

  it("un valor vacío se muestra como raya", () => {
    expect(formatDateTime(null, "Asia/Tokyo")).toBe("—");
    expect(formatDateTime(undefined)).toBe("—");
  });

  it("las fechas de calendario no cambian con la zona y el día del negocio sigue en Costa Rica", () => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date(NEAR_MIDNIGHT));

    expect(formatDate("2026-12-15")).toBe("15/12/2026");
    expect(todayIso()).toBe("2026-12-15");
  });
});

describe("Cosecha: useFormatDateTime", () => {
  it("usa la zona que la persona eligió en Mi cuenta", async () => {
    state.get.mockResolvedValue({
      timeZoneId: "Asia/Tokyo",
      defaultTimeZoneId: "America/Costa_Rica",
    });
    const { result } = renderHook(() => useFormatDateTime(), { wrapper });

    await waitFor(() =>
      expect(result.current(NEAR_MIDNIGHT)).toContain("16/12"),
    );
    expect(state.get).toHaveBeenCalledWith(
      "/api/auth/account",
      expect.anything(),
      expect.anything(),
    );
  });

  it("si no eligió zona usa la predeterminada de la plataforma", async () => {
    state.get.mockResolvedValue({
      timeZoneId: null,
      defaultTimeZoneId: "America/Costa_Rica",
    });
    const { result } = renderHook(() => useFormatDateTime(), { wrapper });

    await waitFor(() => expect(state.get).toHaveBeenCalled());
    await waitFor(() => expect(result.current(NEAR_MIDNIGHT)).toBe(costaRica));
  });

  it("si la cuenta no se puede leer sigue mostrando la hora de Costa Rica", async () => {
    state.get.mockRejectedValue(
      new ApiError({
        status: 403,
        code: "identity.password.change_required",
        detail: "Cambio de contraseña pendiente",
        traceId: "t",
      }),
    );
    const { result } = renderHook(() => useFormatDateTime(), { wrapper });

    await waitFor(() => expect(state.get).toHaveBeenCalled());
    expect(result.current(NEAR_MIDNIGHT)).toBe(costaRica);
  });
});
