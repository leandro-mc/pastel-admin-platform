import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Link, RouterProvider, createMemoryRouter } from "react-router";
import { afterEach, describe, expect, it } from "vitest";
import { LeaveGuard } from "../../src/modules/agora/components/LeaveGuard";
import { useLeaveGuard } from "../../src/modules/agora/lib/useLeaveGuard";
import { strings } from "../../src/modules/agora/strings";

afterEach(cleanup);

const t = strings.editorial.leave;

function Editor({ dirty }: { dirty: boolean }) {
  const { blocker } = useLeaveGuard(dirty);
  return (
    <div>
      <p>Pantalla del editor</p>
      <Link to="/otra">Ir a otra sección</Link>
      <LeaveGuard blocker={blocker} />
    </div>
  );
}

const open = (dirty: boolean) => {
  const router = createMemoryRouter(
    [
      { path: "/", element: <Editor dirty={dirty} /> },
      { path: "/otra", element: <p>Otra sección</p> },
    ],
    { initialEntries: ["/"] },
  );
  render(<RouterProvider router={router} />);
  return router;
};

describe("agora · cambios sin guardar en el panel editorial", () => {
  it("sin cambios se puede salir sin preguntar", async () => {
    open(false);

    await userEvent.click(
      screen.getByRole("link", { name: "Ir a otra sección" }),
    );

    expect(await screen.findByText("Otra sección")).toBeInTheDocument();
    expect(screen.queryByText(t.title)).toBeNull();
  });

  it("con cambios pregunta: «Volver» se queda y «Salir y descartar cambios» sale", async () => {
    const router = open(true);

    await userEvent.click(
      screen.getByRole("link", { name: "Ir a otra sección" }),
    );
    expect(await screen.findByText(t.title)).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/");

    await userEvent.click(screen.getByRole("button", { name: t.stay }));
    expect(screen.queryByText(t.title)).toBeNull();
    expect(screen.getByText("Pantalla del editor")).toBeInTheDocument();

    await userEvent.click(
      screen.getByRole("link", { name: "Ir a otra sección" }),
    );
    await userEvent.click(
      await screen.findByRole("button", { name: t.confirm }),
    );

    expect(await screen.findByText("Otra sección")).toBeInTheDocument();
  });

  it("avisa también al cerrar o recargar la pestaña", () => {
    open(true);

    const event = new Event("beforeunload", { cancelable: true });
    window.dispatchEvent(event);

    expect(event.defaultPrevented).toBe(true);
  });
});
