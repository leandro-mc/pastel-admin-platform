import { cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, useNavigate } from "react-router";
import { afterEach, describe, expect, it } from "vitest";
import { useFocusHeadingOnNavigation } from "../../src/app/shell/useFocusHeadingOnNavigation";
import { KEEP_FOCUS, keepsFocus } from "../../src/core/routes";

afterEach(cleanup);

function Page() {
  useFocusHeadingOnNavigation();
  const navigate = useNavigate();
  return (
    <main id="contenido">
      <h1>Título</h1>
      <button onClick={() => void navigate("/otra")}>pantalla</button>
      <button onClick={() => void navigate("/misma", { state: KEEP_FOCUS })}>
        interna
      </button>
    </main>
  );
}

const heading = () => document.querySelector("#contenido h1");

describe("shell — foco al navegar", () => {
  it("la primera carga no mueve el foco", async () => {
    render(
      <MemoryRouter>
        <Page />
      </MemoryRouter>,
    );
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(document.activeElement).toBe(document.body);
  });

  it("una pantalla nueva lleva el foco a su encabezado", async () => {
    render(
      <MemoryRouter>
        <Page />
      </MemoryRouter>,
    );
    await userEvent.click(screen.getByRole("button", { name: "pantalla" }));
    await waitFor(() => expect(document.activeElement).toBe(heading()));
  });

  it("un cambio de dirección marcado con KEEP_FOCUS deja el foco donde estaba", async () => {
    render(
      <MemoryRouter>
        <Page />
      </MemoryRouter>,
    );
    const button = screen.getByRole("button", { name: "interna" });
    await userEvent.click(button);
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(document.activeElement).toBe(button);
  });

  it("solo `keepFocus: true` cuenta como marca", () => {
    expect(keepsFocus(KEEP_FOCUS)).toBe(true);
    for (const other of [null, undefined, "x", { keepFocus: "sí" }, {}])
      expect(keepsFocus(other)).toBe(false);
  });
});
