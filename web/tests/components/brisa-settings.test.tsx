import { cleanup, render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  BrisaContext,
  type BrisaContextValue,
} from "@/modules/brisa/state/BrisaContext";
import { SettingsView } from "@/modules/brisa/components/SettingsView";
import { strings } from "@/modules/brisa/strings";

vi.mock("@/core/preferences", () => ({
  usePreferences: () => ({
    theme: "light",
    setTheme: vi.fn(),
    textSize: "normal",
    setTextSize: vi.fn(),
  }),
}));

function renderSettings(zone: string, today = "2026-10-18") {
  const value: BrisaContextValue = {
    tasks: [],
    today,
    zone,
    focusDate: today,
    setFocusDate: vi.fn(),
    createFor: vi.fn(),
    edit: vi.fn(),
    toggle: vi.fn(),
    busyIds: new Set(),
  };
  return render(
    <MemoryRouter>
      <BrisaContext.Provider value={value}>
        <SettingsView />
      </BrisaContext.Provider>
    </MemoryRouter>,
  );
}

afterEach(cleanup);

describe("Configuración de Brisa: la zona horaria es la de Mi cuenta", () => {
  it("muestra la zona vigente y no ofrece cambiarla aquí", () => {
    renderSettings("America/Costa_Rica");

    expect(screen.getByText("America/Costa Rica")).toBeTruthy();
    expect(screen.getByText(/Para ti hoy es/)).toBeTruthy();
    // Ni selector de zona ni botón de guardar: la zona ya no es un ajuste de Brisa.
    expect(screen.queryByRole("combobox")).toBeNull();
    expect(screen.queryByRole("button", { name: /guardar/i })).toBeNull();
  });

  it("remite a Mi cuenta (/cuenta) para cambiarla", () => {
    renderSettings("Asia/Tokyo");

    const link = screen.getByRole("link", {
      name: strings.settings.timeZoneChange,
    });
    expect(link.getAttribute("href")).toBe("/cuenta");
    expect(screen.getByText("Asia/Tokyo")).toBeTruthy();
  });
});
