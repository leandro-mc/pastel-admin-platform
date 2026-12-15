import {
  cleanup,
  render,
  screen,
  waitFor,
  within,
} from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { axe } from "vitest-axe";
import { ApiError } from "../../src/core/api";
import { DeleteArticle } from "../../src/modules/agora/components/DeleteArticle";
import type { EditorialArticle } from "../../src/modules/agora/api/schemas";
import { agoraPermissions } from "../../src/modules/agora/permissions";
import { strings } from "../../src/modules/agora/strings";

const state = vi.hoisted(() => ({
  send: vi.fn(),
  notify: vi.fn(),
  permissions: new Set<string>(),
}));

vi.mock("@/core/api", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/core/api")>();
  return { ...actual, api: { ...actual.api, send: state.send } };
});
vi.mock("@/core/notifications", () => ({ useNotify: () => state.notify }));
vi.mock("@/core/auth", () => ({
  useAuth: () => ({
    status: "authenticated",
    hasPermission: (code: string) => state.permissions.has(code),
  }),
}));

const d = strings.editorial.editor.delete;

const article = (
  status: EditorialArticle["status"],
  extra: Partial<EditorialArticle["detail"]> = {},
): EditorialArticle => ({
  status,
  version: 3,
  categoryId: "categoria-1",
  seriesId: null,
  dailyPickOrder: null,
  substantiveVersion: 1,
  detail: {
    card: {
      id: "pieza-123",
      slug: "una-pieza",
      title: "La abolición del ejército",
      summary: "Resumen breve.",
      contentType: "facts",
      categorySlug: "historia",
      categoryName: "Historia",
      seriesSlug: null,
      seriesName: null,
      seriesOrder: null,
      publishedAt: null,
      authorName: "Autoría",
      readingMinutes: 4,
      sourceCount: 2,
      seal: {
        state: "pending",
        activeReviews: 0,
        requiredReviews: 1,
        verifiers: [],
      },
    },
    knownText: null,
    unknownText: null,
    whyItMatters: null,
    body: "Cuerpo.",
    periodLabel: null,
    updatedAt: "2026-12-01T12:00:00Z",
    tags: [],
    sources: [
      {
        title: "Fuente uno",
        author: null,
        publishedOn: null,
        url: "https://example.org/uno",
        kind: "official",
        contextNote: null,
      },
      {
        title: "Fuente dos",
        author: null,
        publishedOn: null,
        url: "https://example.org/dos",
        kind: "document",
        contextNote: null,
      },
    ],
    video: null,
    corrections: [],
    verifications: [],
    ...extra,
  },
});

function show(piece: EditorialArticle, onDeleted = vi.fn()) {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  const view = render(
    <QueryClientProvider client={client}>
      <DeleteArticle article={piece} onDeleted={onDeleted} />
    </QueryClientProvider>,
  );
  return { ...view, onDeleted };
}

beforeEach(() => {
  state.permissions = new Set([
    agoraPermissions.access,
    agoraPermissions.manage,
    agoraPermissions.contentDelete,
  ]);
  state.send.mockResolvedValue(undefined);
});
afterEach(cleanup);

describe("agora · eliminar una pieza", () => {
  it("sin el permiso de eliminar no aparece nada, aunque pueda gestionar contenido", () => {
    state.permissions.delete(agoraPermissions.contentDelete);

    const { container } = show(article("archived"));

    expect(container).toBeEmptyDOMElement();
  });

  it("una pieza publicada no se elimina: se explica que primero hay que despublicarla o archivarla", () => {
    show(article("published"));

    expect(screen.getByText(d.publishedNote)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: d.action })).toBeNull();
  });

  it("pide confirmación, dice que es definitivo y qué se borra, y cancelar no llama al servidor", async () => {
    show(
      article("archived", {
        corrections: [
          { id: "c1", correctedAt: "2026-12-01", text: "Corregida" },
        ],
      }),
    );

    await userEvent.click(screen.getByRole("button", { name: d.action }));

    const dialog = await screen.findByRole("dialog", { name: d.dialogTitle });
    expect(
      within(dialog).getByText(/se borrará de forma definitiva/),
    ).toHaveTextContent("La abolición del ejército");
    expect(
      within(dialog).getByText(/No se puede deshacer/),
    ).toBeInTheDocument();
    expect(within(dialog).getByText(d.content(2))).toBeInTheDocument();
    expect(within(dialog).getByText(d.reviews(1, 0))).toBeInTheDocument();
    expect(within(dialog).getByText(d.people)).toBeInTheDocument();
    expect(within(dialog).getByText(d.kept)).toBeInTheDocument();
    expect(within(dialog).getByText(d.archiveInstead)).toBeInTheDocument();

    await userEvent.click(
      within(dialog).getByRole("button", {
        name: strings.editorial.common.cancel,
      }),
    );

    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(state.send).not.toHaveBeenCalled();
  });

  it("al confirmar elimina esa pieza, avisa y entrega el control para salir de la pantalla", async () => {
    const { onDeleted } = show(article("draft"));

    await userEvent.click(screen.getByRole("button", { name: d.action }));
    await userEvent.click(
      await screen.findByRole("button", { name: d.confirm }),
    );

    await waitFor(() => expect(onDeleted).toHaveBeenCalledTimes(1));
    expect(state.send).toHaveBeenCalledTimes(1);
    expect(state.send).toHaveBeenCalledWith(
      "DELETE",
      "/api/agora/editorial/articles/pieza-123",
    );
    expect(state.notify).toHaveBeenCalledWith(d.deleted);
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("si el servidor la rechaza muestra el motivo, conserva el diálogo y no sale de la pantalla", async () => {
    const reason =
      "Una pieza publicada no se elimina directamente. Despublíquela o archívela primero.";
    state.send.mockRejectedValue(
      new ApiError({
        status: 409,
        code: "agora.article.delete_published",
        detail: reason,
      }),
    );
    const { onDeleted } = show(article("draft"));

    await userEvent.click(screen.getByRole("button", { name: d.action }));
    await userEvent.click(
      await screen.findByRole("button", { name: d.confirm }),
    );

    expect(await screen.findByRole("alert")).toHaveTextContent(reason);
    expect(screen.getByRole("dialog")).toBeInTheDocument();
    expect(onDeleted).not.toHaveBeenCalled();
    expect(state.notify).not.toHaveBeenCalled();
  });

  it("si otra persona ya la eliminó (404) lo trata como hecho y sale de la pantalla", async () => {
    state.send.mockRejectedValue(
      new ApiError({
        status: 404,
        code: "agora.article.not_found",
        detail: "No encontramos esa pieza.",
      }),
    );
    const { onDeleted } = show(article("archived"));

    await userEvent.click(screen.getByRole("button", { name: d.action }));
    await userEvent.click(
      await screen.findByRole("button", { name: d.confirm }),
    );

    await waitFor(() => expect(onDeleted).toHaveBeenCalledTimes(1));
    expect(state.notify).toHaveBeenCalledWith(d.alreadyGone);
  });

  it("la sección y el diálogo no tienen problemas de accesibilidad detectables", async () => {
    const { container } = show(article("archived"));
    expect(await axe(container)).toHaveNoViolations();

    await userEvent.click(screen.getByRole("button", { name: d.action }));
    const dialog = await screen.findByRole("dialog");
    expect(await axe(dialog)).toHaveNoViolations();
  });
});
