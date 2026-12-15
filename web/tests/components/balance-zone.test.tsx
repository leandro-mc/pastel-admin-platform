import { cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { initialZone } from "@/modules/balance/lib/timeZones";
import { Component as NewGroupPage } from "@/modules/balance/pages/NewGroupPage";
import { strings } from "@/modules/balance/strings";

const state = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }));

vi.mock("@/core/api", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/core/api")>();
  return {
    ...actual,
    api: { ...actual.api, get: state.get, post: state.post },
  };
});

type Account = { timeZoneId: string | null; defaultTimeZoneId: string };

function serve(account: Account | "fails") {
  state.get.mockImplementation((path: string) => {
    if (path === "/api/auth/account") {
      return account === "fails"
        ? Promise.reject(new Error("sin red"))
        : Promise.resolve(account);
    }
    if (path === "/api/balance/currencies") {
      return Promise.resolve([
        {
          code: "CRC",
          name: "Colón",
          symbol: "₡",
          decimals: 2,
          featured: true,
        },
      ]);
    }
    return Promise.reject(new Error(`ruta no simulada: ${path}`));
  });
  state.post.mockResolvedValue({ id: "g1" });
}

function renderPage() {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter>
        <NewGroupPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const zoneSelect = () =>
  screen.getByLabelText(strings.newGroup.timeZone) as HTMLSelectElement;

beforeEach(() => {
  state.get.mockReset();
  state.post.mockReset();
});
afterEach(cleanup);

describe("zona inicial de un grupo nuevo", () => {
  it.each([
    ["America/Bogota", "America/Bogota"],
    ["UTC", "UTC"],
    [" Europe/Madrid ", "Europe/Madrid"],
    [undefined, "America/Costa_Rica"],
    ["", "America/Costa_Rica"],
    ["EST5EDT", "America/Costa_Rica"],
    [`America/${"x".repeat(70)}`, "America/Costa_Rica"],
  ])("initialZone(%j) → %s", (account, expected) => {
    expect(initialZone(account)).toBe(expected);
  });
});

describe("«Nuevo grupo»: la zona viene preseleccionada con la de Mi cuenta", () => {
  it("la usa y la envía al crear sin que la persona la toque", async () => {
    serve({
      timeZoneId: "America/Bogota",
      defaultTimeZoneId: "America/Costa_Rica",
    });
    renderPage();
    const user = userEvent.setup();

    await waitFor(() => expect(zoneSelect().value).toBe("America/Bogota"));
    await user.type(screen.getByLabelText(strings.newGroup.name), "Viaje");
    await user.click(
      screen.getByRole("button", { name: strings.newGroup.submit }),
    );

    await waitFor(() => expect(state.post).toHaveBeenCalledTimes(1));
    expect(state.post.mock.calls[0]?.[0]).toBe("/api/balance/groups");
    expect(state.post.mock.calls[0]?.[2]).toMatchObject({
      name: "Viaje",
      timeZone: "America/Bogota",
    });
  });

  it("sin zona en la cuenta usa la predeterminada de la plataforma", async () => {
    serve({ timeZoneId: null, defaultTimeZoneId: "America/Costa_Rica" });
    renderPage();

    await waitFor(() =>
      expect(state.get).toHaveBeenCalledWith(
        "/api/auth/account",
        expect.anything(),
        expect.anything(),
      ),
    );
    await waitFor(() => expect(zoneSelect().value).toBe("America/Costa_Rica"));
  });

  it("la zona del grupo sigue siendo elegible y lo elegido manda sobre la de la cuenta", async () => {
    serve({
      timeZoneId: "America/Bogota",
      defaultTimeZoneId: "America/Costa_Rica",
    });
    renderPage();
    const user = userEvent.setup();

    await waitFor(() => expect(zoneSelect().value).toBe("America/Bogota"));
    await user.selectOptions(zoneSelect(), "Europe/Madrid");
    expect(zoneSelect().value).toBe("Europe/Madrid");
    await user.type(screen.getByLabelText(strings.newGroup.name), "Cena");
    await user.click(
      screen.getByRole("button", { name: strings.newGroup.submit }),
    );

    await waitFor(() => expect(state.post).toHaveBeenCalledTimes(1));
    expect(state.post.mock.calls[0]?.[2]).toMatchObject({
      timeZone: "Europe/Madrid",
    });
  });

  it("si no se puede leer la cuenta, el formulario sigue funcionando con Costa Rica", async () => {
    serve("fails");
    renderPage();
    const user = userEvent.setup();

    await user.type(screen.getByLabelText(strings.newGroup.name), "Casa");
    await waitFor(() =>
      expect(
        (
          screen.getByRole("button", {
            name: strings.newGroup.submit,
          }) as HTMLButtonElement
        ).disabled,
      ).toBe(false),
    );
    expect(zoneSelect().value).toBe("America/Costa_Rica");
    await user.click(
      screen.getByRole("button", { name: strings.newGroup.submit }),
    );

    await waitFor(() => expect(state.post).toHaveBeenCalledTimes(1));
    expect(state.post.mock.calls[0]?.[2]).toMatchObject({
      timeZone: "America/Costa_Rica",
    });
  });
});
