import { cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "../../src/core/api/errors";
import { Component as ForgotPasswordPage } from "../../src/modules/identity/pages/ForgotPasswordPage";
import { Component as LoginPage } from "../../src/modules/identity/pages/LoginPage";
import { Component as ResetPasswordPage } from "../../src/modules/identity/pages/ResetPasswordPage";
import { identityStrings } from "../../src/modules/identity/strings";

const state = vi.hoisted(() => ({
  options: {
    google: false,
    localLogin: true,
    localRegistration: false,
    passwordReset: true,
    passwordPolicy: {
      minLength: 12,
      maxLength: 128,
      description: "Use al menos 12 caracteres.",
    },
  },
  send: vi.fn(),
  notify: vi.fn(),
}));

vi.mock("@/core/auth", () => ({
  useAuth: () => ({
    status: "anonymous",
    user: null,
    login: vi.fn(),
    register: vi.fn(),
  }),
  useAuthOptions: () => ({
    isPending: false,
    isError: false,
    isSuccess: true,
    data: state.options,
    refetch: vi.fn(),
  }),
}));
vi.mock("@/core/api", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/core/api")>();
  return { ...actual, api: { ...actual.api, send: state.send } };
});
vi.mock("@/core/notifications", () => ({ useNotify: () => state.notify }));
vi.mock("@/core/preferences", () => ({
  usePreferences: () => ({ theme: "light", toggleTheme: vi.fn() }),
  useTextScale: vi.fn(),
}));
vi.mock("@/core/modules/catalog", () => ({
  useAccessibleModules: () => [],
  getRememberedAppPath: () => null,
}));

const f = identityStrings.forgot;
const r = identityStrings.reset;
const GOOD_PASSWORD = "una-clave-larga-1";

beforeEach(() => {
  state.options = { ...state.options, passwordReset: true };
  state.send.mockReset();
  state.notify.mockReset();
  window.location.hash = "";
});
afterEach(cleanup);

function renderAt(path: string, page: ReactNode) {
  render(<MemoryRouter initialEntries={[path]}>{page}</MemoryRouter>);
}

describe("enlace «¿Olvidó su contraseña?» del ingreso", () => {
  it("aparece, hacia la pantalla de recuperación, cuando el servidor la ofrece", () => {
    renderAt("/ingresar", <LoginPage />);

    expect(
      screen.getByRole("link", { name: identityStrings.login.forgot }),
    ).toHaveAttribute("href", "/olvide-contrasena");
  });

  it("no aparece cuando el servidor no puede enviar correos", () => {
    state.options = { ...state.options, passwordReset: false };
    renderAt("/ingresar", <LoginPage />);

    expect(
      screen.queryByRole("link", { name: identityStrings.login.forgot }),
    ).not.toBeInTheDocument();
  });
});

describe("ForgotPasswordPage", () => {
  async function submit(email: string) {
    const user = userEvent.setup();
    renderAt("/olvide-contrasena", <ForgotPasswordPage />);
    await user.type(screen.getByLabelText(identityStrings.login.email), email);
    await user.click(screen.getByRole("button", { name: f.submit }));
  }

  it("pide el enlace y responde igual sin revelar si la cuenta existe", async () => {
    state.send.mockResolvedValue(undefined);

    await submit("ana@example.test");

    await waitFor(() =>
      expect(state.send).toHaveBeenCalledWith(
        "POST",
        "/api/auth/forgot-password",
        { email: "ana@example.test" },
      ),
    );
    expect(await screen.findByText(f.sent)).toBeInTheDocument();
  });

  it("no envía nada con un correo mal escrito", async () => {
    await submit("no-es-un-correo");

    expect(
      await screen.findByText(identityStrings.validation.emailInvalid),
    ).toBeInTheDocument();
    expect(state.send).not.toHaveBeenCalled();
  });

  it("avisa que no está disponible si el servidor la tiene apagada (403)", async () => {
    state.send.mockRejectedValue(
      new ApiError({
        status: 403,
        code: "identity.password_reset.unavailable",
        detail: "no disponible",
      }),
    );

    await submit("ana@example.test");

    expect(await screen.findByText(f.unavailable)).toBeInTheDocument();
    expect(screen.queryByText(f.sent)).not.toBeInTheDocument();
  });

  it("no muestra el formulario si las opciones dicen que no hay recuperación", () => {
    state.options = { ...state.options, passwordReset: false };
    renderAt("/olvide-contrasena", <ForgotPasswordPage />);

    expect(screen.getByText(f.unavailable)).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: f.submit }),
    ).not.toBeInTheDocument();
  });
});

describe("ResetPasswordPage", () => {
  async function fill(password: string, confirmation = password) {
    const user = userEvent.setup();
    await user.type(screen.getByLabelText(r.next), password);
    await user.type(screen.getByLabelText(r.confirmation), confirmation);
    await user.click(screen.getByRole("button", { name: r.submit }));
  }

  it("toma el enlace del fragmento, lo quita de la URL y lo envía con la contraseña nueva", async () => {
    window.location.hash = "#enlace-secreto";
    state.send.mockResolvedValue(undefined);
    renderAt("/restablecer-contrasena", <ResetPasswordPage />);

    await waitFor(() => expect(window.location.hash).toBe(""));
    await fill(GOOD_PASSWORD);

    await waitFor(() =>
      expect(state.send).toHaveBeenCalledWith(
        "POST",
        "/api/auth/reset-password",
        { token: "enlace-secreto", newPassword: GOOD_PASSWORD },
      ),
    );
    expect(state.notify).toHaveBeenCalledWith(r.done, "success");
  });

  it("sin enlace en la URL muestra el aviso y la salida para pedir otro", () => {
    renderAt("/restablecer-contrasena", <ResetPasswordPage />);

    expect(screen.getByText(r.invalid)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: r.requestNew })).toHaveAttribute(
      "href",
      "/olvide-contrasena",
    );
    expect(
      screen.queryByRole("button", { name: r.submit }),
    ).not.toBeInTheDocument();
  });

  it("si el servidor rechaza el enlace (vencido o ya usado) cambia al aviso de enlace inválido", async () => {
    window.location.hash = "#viejo";
    state.send.mockRejectedValue(
      new ApiError({
        status: 400,
        code: "identity.password_reset.invalid",
        detail: "El enlace no es válido o ya venció.",
      }),
    );
    renderAt("/restablecer-contrasena", <ResetPasswordPage />);

    await fill(GOOD_PASSWORD);

    expect(await screen.findByText(r.invalid)).toBeInTheDocument();
    expect(state.notify).not.toHaveBeenCalled();
  });

  it("una contraseña débil según el servidor se corrige en el mismo formulario", async () => {
    window.location.hash = "#vigente";
    state.send.mockRejectedValue(
      new ApiError({
        status: 400,
        code: "identity.password.weak",
        detail: "La contraseña no cumple los requisitos de seguridad.",
        errors: { newPassword: ["El servidor rechazó esa contraseña."] },
      }),
    );
    renderAt("/restablecer-contrasena", <ResetPasswordPage />);

    await fill(GOOD_PASSWORD);

    expect(
      await screen.findByText("El servidor rechazó esa contraseña."),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: r.submit }),
    ).toBeInTheDocument();
  });

  it("no envía nada si la confirmación no coincide con la contraseña", async () => {
    window.location.hash = "#vigente";
    renderAt("/restablecer-contrasena", <ResetPasswordPage />);

    await fill(GOOD_PASSWORD, GOOD_PASSWORD + "x");
    expect(
      await screen.findByText(identityStrings.validation.passwordMismatch),
    ).toBeInTheDocument();

    expect(state.send).not.toHaveBeenCalled();
  });
});
