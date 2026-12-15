import {
  cleanup,
  fireEvent,
  render,
  screen,
  waitFor,
} from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { MemoryRouter, Route, Routes } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { axe } from "vitest-axe";
import { ApiError } from "../../src/core/api/errors";
import { EmailChangeForm } from "../../src/modules/identity/components/EmailChangeForm";
import {
  ProfileForm,
  normalizeName,
} from "../../src/modules/identity/components/ProfileForm";
import { Component as AccountPage } from "../../src/modules/identity/pages/AccountPage";
import { Component as ConfirmEmailPage } from "../../src/modules/identity/pages/ConfirmEmailPage";
import { identityStrings } from "../../src/modules/identity/strings";

const state = vi.hoisted(() => ({
  get: vi.fn(),
  put: vi.fn(),
  send: vi.fn(),
  notify: vi.fn(),
  reload: vi.fn(),
  logout: vi.fn(),
}));

vi.mock("@/core/api", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/core/api")>();
  return {
    ...actual,
    api: { ...actual.api, get: state.get, put: state.put, send: state.send },
  };
});
vi.mock("@/core/auth", () => ({
  useAuth: () => ({
    status: "authenticated",
    user: {
      id: "u1",
      email: "ana@example.test",
      displayName: "Ana Pérez",
      isActive: true,
      mustChangePassword: false,
      accessFailedCount: 0,
      lockoutEnd: null,
      createdAt: "2026-01-15T12:00:00Z",
      roles: ["Administrator"],
    },
    permissions: new Set(["settings.users.read"]),
    reload: state.reload,
    logout: state.logout,
  }),
  useAuthOptions: () => ({ data: undefined }),
}));
vi.mock("@/core/notifications", () => ({ useNotify: () => state.notify }));
vi.mock("@/core/apps", () => ({
  useMyApps: () => ({ data: [] }),
  useSetMyApp: () => ({ mutate: vi.fn(), isPending: false }),
}));

const p = identityStrings.account.profile;
const e = identityStrings.account.emailChange;
const v = identityStrings.validation;
const c = identityStrings.confirmEmail;

type AccountData = {
  displayName: string;
  email: string;
  timeZoneId: string | null;
  defaultTimeZoneId: string;
  hasPassword: boolean;
  googleLinked: boolean;
  emailChange: { available: boolean; reason: string | null };
};

const account: AccountData = {
  displayName: "Ana Pérez",
  email: "ana@example.test",
  timeZoneId: null,
  defaultTimeZoneId: "America/Costa_Rica",
  hasPassword: true,
  googleLinked: false,
  emailChange: { available: true, reason: null },
};

function renderWithClient(ui: ReactNode, path = "/cuenta") {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>{ui}</MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  state.get.mockReset().mockResolvedValue(account);
  state.put.mockReset();
  state.send.mockReset();
  state.notify.mockReset();
  state.reload.mockReset().mockResolvedValue(undefined);
  state.logout.mockReset().mockResolvedValue(undefined);
  window.location.hash = "";
});
afterEach(cleanup);

describe("normalizeName", () => {
  it("recorta y junta los espacios repetidos, como el servidor", () => {
    expect(normalizeName("  Ana   María \t Pérez  ")).toBe("Ana María Pérez");
  });
});

describe("ProfileForm (datos personales y preferencias)", () => {
  async function renderForm() {
    renderWithClient(<ProfileForm />);
    return screen.findByLabelText(p.name);
  }

  it("muestra los datos vigentes y no deja guardar sin cambios", async () => {
    const name = await renderForm();

    expect(name).toHaveValue("Ana Pérez");
    expect(screen.getByLabelText(p.timeZone)).toHaveValue("");
    expect(screen.getByRole("button", { name: p.save })).toBeDisabled();
    expect(
      screen.getByText(/Los roles, los permisos y el estado de la cuenta/),
    ).toBeInTheDocument();
  });

  it("valida el nombre mientras se escribe y no envía nada si es inválido", async () => {
    const user = userEvent.setup();
    const name = await renderForm();

    await user.clear(name);
    expect(await screen.findByText(v.nameRequired)).toBeInTheDocument();

    await user.type(name, "A");
    expect(await screen.findByText(v.nameLength)).toBeInTheDocument();

    // Un salto de línea o una marca de dirección de texto falsificarían lo que se lee en correos y auditoría.
    fireEvent.change(name, { target: { value: "Ana‮evil" } });
    expect(await screen.findByText(p.nameCharacters)).toBeInTheDocument();
    expect(name).toHaveAttribute("aria-invalid", "true");

    await user.click(screen.getByRole("button", { name: p.save }));
    expect(state.put).not.toHaveBeenCalled();
  });

  it("guarda solo el nombre normalizado y la zona, recarga la sesión y confirma", async () => {
    const user = userEvent.setup();
    state.put.mockResolvedValue({
      ...account,
      displayName: "Ana María",
      timeZoneId: "America/Bogota",
    });
    const name = await renderForm();

    await user.clear(name);
    await user.type(name, "  Ana   María ");
    await user.selectOptions(
      screen.getByLabelText(p.timeZone),
      "America/Bogota",
    );
    await user.click(screen.getByRole("button", { name: p.save }));

    await waitFor(() => expect(state.put).toHaveBeenCalledTimes(1));
    const [path, , body] = state.put.mock.calls[0] as [string, unknown, object];
    expect(path).toBe("/api/auth/account/profile");
    // Solo estos dos campos viajan: nada administrativo (roles, estado, correo, identificador).
    expect(body).toEqual({
      displayName: "Ana María",
      timeZoneId: "America/Bogota",
    });
    expect(state.reload).toHaveBeenCalled();
    expect(await screen.findByText(p.saved)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: p.save })).toBeDisabled();
  });

  it("permite volver a la zona predeterminada de la plataforma", async () => {
    const user = userEvent.setup();
    state.get.mockResolvedValue({ ...account, timeZoneId: "America/Bogota" });
    state.put.mockResolvedValue(account);
    await renderForm();

    const zone = screen.getByLabelText(p.timeZone);
    expect(zone).toHaveValue("America/Bogota");
    await user.selectOptions(zone, "");
    await user.click(screen.getByRole("button", { name: p.save }));

    await waitFor(() =>
      expect(state.put).toHaveBeenCalledWith(
        "/api/auth/account/profile",
        expect.anything(),
        { displayName: "Ana Pérez", timeZoneId: "" },
      ),
    );
  });

  it("muestra bajo el campo el error que devuelve el servidor", async () => {
    const user = userEvent.setup();
    state.put.mockRejectedValue(
      new ApiError({
        status: 400,
        code: "identity.account.invalid",
        detail: "Revise los datos.",
        errors: { timeZoneId: ["Elija una zona horaria de la lista."] },
      }),
    );
    await renderForm();

    await user.selectOptions(
      screen.getByLabelText(p.timeZone),
      "America/Bogota",
    );
    await user.click(screen.getByRole("button", { name: p.save }));

    expect(
      await screen.findByText("Elija una zona horaria de la lista."),
    ).toBeInTheDocument();
    expect(state.reload).not.toHaveBeenCalled();
  });

  it("ante un conflicto de concurrencia recarga los datos vigentes y avisa", async () => {
    const user = userEvent.setup();
    state.put.mockRejectedValue(
      new ApiError({
        status: 409,
        code: "platform.concurrency_conflict",
        detail: "conflicto",
      }),
    );
    const name = await renderForm();

    await user.type(name, " Jr");
    state.get.mockResolvedValue({ ...account, displayName: "Ana P." });
    await user.click(screen.getByRole("button", { name: p.save }));

    expect(await screen.findByText(p.conflict)).toBeInTheDocument();
    await waitFor(() => expect(name).toHaveValue("Ana P."));
  });

  it("ofrece reintentar si no se pudo cargar la cuenta", async () => {
    const user = userEvent.setup();
    state.get.mockRejectedValueOnce(
      new ApiError({ status: 500, code: "x", detail: "falla" }),
    );
    renderWithClient(<ProfileForm />);

    await user.click(await screen.findByRole("button", { name: p.retry }));

    expect(await screen.findByLabelText(p.name)).toBeInTheDocument();
  });

  it("no tiene violaciones de accesibilidad", async () => {
    const { container } = renderWithClient(<ProfileForm />);
    await screen.findByLabelText(p.name);

    expect(await axe(container)).toHaveNoViolations();
  });
});

describe("EmailChangeForm (operación sensible)", () => {
  async function openForm() {
    const user = userEvent.setup();
    renderWithClient(<EmailChangeForm />);
    await user.click(await screen.findByRole("button", { name: e.change }));
    return user;
  }

  it("muestra el correo actual sin formulario hasta que se pide cambiarlo", async () => {
    renderWithClient(<EmailChangeForm />);

    expect(await screen.findByText("ana@example.test")).toBeInTheDocument();
    expect(screen.queryByLabelText(e.password)).not.toBeInTheDocument();
  });

  it.each([
    ["google", e.unavailable.google],
    ["mail_unavailable", e.unavailable.mail_unavailable],
    ["reserved", e.unavailable.reserved],
    ["otro-motivo", e.unavailable.other],
  ])(
    "sin cambio disponible (%s) explica por qué y no ofrece el formulario",
    async (reason, text) => {
      state.get.mockResolvedValue({
        ...account,
        emailChange: { available: false, reason },
      });
      renderWithClient(<EmailChangeForm />);

      expect(await screen.findByText(text)).toBeInTheDocument();
      expect(
        screen.queryByRole("button", { name: e.change }),
      ).not.toBeInTheDocument();
    },
  );

  it("exige la contraseña actual y un correo distinto antes de enviar", async () => {
    const user = await openForm();

    await user.type(screen.getByLabelText(e.newEmail), "otro@example.test");
    await user.click(screen.getByRole("button", { name: e.submit }));
    expect(await screen.findByText(e.passwordRequired)).toBeInTheDocument();

    await user.clear(screen.getByLabelText(e.newEmail));
    await user.type(screen.getByLabelText(e.newEmail), "ANA@example.test");
    expect(await screen.findByText(e.sameEmail)).toBeInTheDocument();

    await user.clear(screen.getByLabelText(e.newEmail));
    await user.type(screen.getByLabelText(e.newEmail), "no-es-correo");
    expect(await screen.findByText(v.emailInvalid)).toBeInTheDocument();
    expect(state.send).not.toHaveBeenCalled();
  });

  it("envía correo nuevo y contraseña, avisa sin prometer el envío y vacía el formulario", async () => {
    state.send.mockResolvedValue(undefined);
    const user = await openForm();

    await user.type(screen.getByLabelText(e.newEmail), " nuevo@example.test ");
    await user.type(screen.getByLabelText(e.password), "la-clave-actual-1");
    await user.click(screen.getByRole("button", { name: e.submit }));

    await waitFor(() =>
      expect(state.send).toHaveBeenCalledWith(
        "POST",
        "/api/auth/account/email",
        {
          newEmail: "nuevo@example.test",
          currentPassword: "la-clave-actual-1",
        },
      ),
    );
    expect(await screen.findByText(e.sentTitle)).toBeInTheDocument();
    expect(screen.getByText(e.sent)).toBeInTheDocument();
    // El correo mostrado sigue siendo el actual: nada cambia hasta confirmar con el enlace.
    expect(screen.getByText("ana@example.test")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: e.another }));
    expect(screen.getByLabelText(e.password)).toHaveValue("");
  });

  it("muestra bajo el campo que la contraseña es incorrecta y no avisa de envío", async () => {
    state.send.mockRejectedValue(
      new ApiError({
        status: 400,
        code: "identity.password.current_incorrect",
        detail: "La contraseña actual no es correcta.",
        errors: { currentPassword: ["La contraseña actual no es correcta."] },
      }),
    );
    const user = await openForm();

    await user.type(screen.getByLabelText(e.newEmail), "nuevo@example.test");
    await user.type(screen.getByLabelText(e.password), "incorrecta-123");
    await user.click(screen.getByRole("button", { name: e.submit }));

    expect(
      await screen.findByText("La contraseña actual no es correcta."),
    ).toBeInTheDocument();
    expect(screen.queryByText(e.sentTitle)).not.toBeInTheDocument();
  });

  it("muestra el aviso del servidor cuando hay demasiados intentos", async () => {
    state.send.mockRejectedValue(
      new ApiError({
        status: 429,
        code: "identity.reauth.locked",
        detail: "Demasiados intentos con la contraseña.",
      }),
    );
    const user = await openForm();

    await user.type(screen.getByLabelText(e.newEmail), "nuevo@example.test");
    await user.type(screen.getByLabelText(e.password), "incorrecta-123");
    await user.click(screen.getByRole("button", { name: e.submit }));

    expect(
      await screen.findByText("Demasiados intentos con la contraseña."),
    ).toBeInTheDocument();
  });

  it("no tiene violaciones de accesibilidad con el formulario abierto", async () => {
    const user = userEvent.setup();
    const { container } = renderWithClient(<EmailChangeForm />);
    await user.click(await screen.findByRole("button", { name: e.change }));

    expect(await axe(container)).toHaveNoViolations();
  });
});

describe("ConfirmEmailPage (/cuenta/correo#enlace)", () => {
  function renderConfirm() {
    return render(
      <MemoryRouter initialEntries={["/cuenta/correo"]}>
        <Routes>
          <Route path="/cuenta/correo" element={<ConfirmEmailPage />} />
          <Route path="/ingresar" element={<p>pantalla de ingreso</p>} />
          <Route path="/cuenta" element={<p>mi cuenta</p>} />
        </Routes>
      </MemoryRouter>,
    );
  }

  it("no cambia nada al abrirse: pide confirmar y retira el enlace de la barra de direcciones", async () => {
    window.location.hash = "#enlace-secreto";
    renderConfirm();

    expect(
      await screen.findByRole("button", { name: c.confirm }),
    ).toBeInTheDocument();
    expect(state.send).not.toHaveBeenCalled();
    expect(window.location.hash).toBe("");
  });

  it("confirma con el enlace, cierra la sesión local y lleva a ingresar", async () => {
    const user = userEvent.setup();
    state.send.mockResolvedValue(undefined);
    window.location.hash = "#enlace-secreto";
    renderConfirm();

    await user.click(await screen.findByRole("button", { name: c.confirm }));

    await waitFor(() =>
      expect(state.send).toHaveBeenCalledWith(
        "POST",
        "/api/auth/account/email/confirm",
        { token: "enlace-secreto" },
      ),
    );
    await waitFor(() => expect(state.logout).toHaveBeenCalled());
    expect(await screen.findByText("pantalla de ingreso")).toBeInTheDocument();
    expect(state.notify).toHaveBeenCalledWith(c.done, "success");
  });

  it("sin enlace en la dirección muestra el aviso único y no envía nada", () => {
    renderConfirm();

    expect(screen.getByText(c.invalid)).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: c.confirm }),
    ).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: c.back })).toHaveAttribute(
      "href",
      "/cuenta",
    );
    expect(state.send).not.toHaveBeenCalled();
  });

  it("un enlace vencido, usado o de otra cuenta muestra el mismo aviso", async () => {
    const user = userEvent.setup();
    state.send.mockRejectedValue(
      new ApiError({
        status: 400,
        code: "identity.email_change.invalid",
        detail: "El enlace no es válido.",
      }),
    );
    window.location.hash = "#enlace-secreto";
    renderConfirm();

    await user.click(await screen.findByRole("button", { name: c.confirm }));

    expect(await screen.findByText(c.invalid)).toBeInTheDocument();
    expect(state.logout).not.toHaveBeenCalled();
  });

  it("si el cambio de correo ya no está disponible lo dice (403)", async () => {
    const user = userEvent.setup();
    state.send.mockRejectedValue(
      new ApiError({
        status: 403,
        code: "identity.email_change.unavailable",
        detail: "no disponible",
      }),
    );
    window.location.hash = "#enlace-secreto";
    renderConfirm();

    await user.click(await screen.findByRole("button", { name: c.confirm }));

    expect(await screen.findByText(c.unavailable)).toBeInTheDocument();
  });
});

describe("AccountPage", () => {
  it("reemplaza el botón muerto «Solicitar cambio» por los formularios y conserva el resto", async () => {
    renderWithClient(<AccountPage />);

    expect(
      await screen.findByRole("heading", {
        name: identityStrings.account.title,
      }),
    ).toBeInTheDocument();
    expect(screen.queryByText("Solicitar cambio")).not.toBeInTheDocument();
    expect(await screen.findByText(p.personalTitle)).toBeInTheDocument();
    expect(screen.getByText(p.preferencesTitle)).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: e.title })).toBeInTheDocument();
    // Resumen, seguridad y contraseña siguen en la pantalla.
    expect(
      screen.getByRole("link", {
        name: identityStrings.account.changePassword,
      }),
    ).toHaveAttribute("href", "/cuenta/contrasena");
    expect(screen.getByText("Administrator")).toBeInTheDocument();
  });
});
