import {
  cleanup,
  render,
  screen,
  waitFor,
  within,
} from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { axe } from "vitest-axe";
import { ApiError } from "@/core/api";
import { Component as BackupsPage } from "../../src/modules/identity/settings/BackupsPage";
import { Component as StoragePage } from "../../src/modules/identity/settings/StoragePage";
import {
  ageLabel,
  formatBytes,
  formatDuration,
  formatSignedBytes,
  hourLabel,
  nextScheduledCycle,
} from "../../src/modules/identity/settings/operationsFormat";

const state = vi.hoisted(() => ({
  get: vi.fn(),
  put: vi.fn(),
  post: vi.fn(),
  notify: vi.fn(),
  permissions: [] as string[],
}));

vi.mock("@/core/api", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/core/api")>();
  return {
    ...actual,
    api: { ...actual.api, get: state.get, put: state.put, post: state.post },
  };
});
vi.mock("@/core/notifications", () => ({ useNotify: () => state.notify }));
vi.mock("@/core/auth", () => ({
  useAuth: () => ({
    hasPermission: (code: string) => state.permissions.includes(code),
  }),
}));

const NOW = "2026-12-15T09:30:00Z";

const run = (overrides: Record<string, unknown> = {}) => ({
  id: "r1",
  startedAt: "2026-12-15T07:20:00Z",
  finishedAt: "2026-12-15T07:22:10Z",
  status: "success",
  label: "programado",
  sizeBytes: 5_242_880,
  durationMs: 130_000,
  errorCode: null,
  ...overrides,
});

const backupStatus = (overrides: Record<string, unknown> = {}) => ({
  now: NOW,
  settings: {
    frequency: "daily",
    preferredHourUtc: 7,
    retentionDays: 30,
    updatedAt: "2026-12-10T12:00:00Z",
  },
  settingsSaved: true,
  requestPendingSince: null,
  lastSuccess: run(),
  lastRun: run(),
  nextRunAt: "2026-12-16T07:17:00Z",
  health: "ok",
  staleAfterHours: 48,
  options: {
    frequencies: [
      { value: "every_6h", periodHours: 6 },
      { value: "every_12h", periodHours: 12 },
      { value: "daily", periodHours: 24 },
      { value: "weekly", periodHours: 168 },
      { value: "disabled", periodHours: null },
    ],
    retentionDays: [7, 14, 30, 60, 90, 180, 365],
    gateMinuteUtc: 17,
    gateHoursUtc: [0, 5, 10, 15, 20],
    failureBackoffHours: 3,
  },
  ...overrides,
});

const history = (items: unknown[] = [run()], totalCount = items.length) => ({
  items,
  page: 1,
  pageSize: 10,
  totalCount,
});

const MiB = 1024 * 1024;

const schema = (overrides: Record<string, unknown> = {}) => ({
  schema: "identity",
  name: "Workspace",
  kind: "app",
  totalBytes: 12 * MiB,
  tableBytes: 8 * MiB,
  indexBytes: 3 * MiB,
  toastBytes: MiB,
  estimatedRows: 12_500,
  tableCount: 20,
  sharePercent: 60,
  growthBytes: 2 * MiB,
  topTables: [
    { name: "audit_logs", totalBytes: 7 * MiB, estimatedRows: 9000 },
    { name: "users", totalBytes: MiB, estimatedRows: 40 },
  ],
  ...overrides,
});

const storageReport = (overrides: Record<string, unknown> = {}) => ({
  generatedAt: NOW,
  limit: { bytes: 512 * MiB, isDefault: true },
  databaseBytes: 20 * MiB,
  usagePercent: 3.9,
  level: "normal",
  warningPercent: 80,
  criticalPercent: 90,
  databaseIssue: null,
  schemasIssue: null,
  otherBytes: 2 * MiB,
  schemas: [
    schema(),
    schema({
      schema: "brisa",
      name: "Brisa",
      totalBytes: 6 * MiB,
      tableBytes: 5 * MiB,
      indexBytes: MiB,
      toastBytes: 0,
      sharePercent: 30,
      growthBytes: null,
      tableCount: 1,
      estimatedRows: 1,
      topTables: [],
    }),
  ],
  growth: {
    trend: "growing",
    windowDays: 30,
    bytesPerDay: MiB,
    daysToLimit: 32,
    projectedFullOn: "2027-01-16",
  },
  history: [
    { date: "2026-12-12", bytes: 17 * MiB },
    { date: "2026-12-13", bytes: 18 * MiB },
    { date: "2026-12-14", bytes: 19 * MiB },
    { date: "2026-12-15", bytes: 20 * MiB },
  ],
  ...overrides,
});

function route(responses: {
  status?: unknown;
  history?: unknown;
  storage?: unknown;
}) {
  state.get.mockImplementation((path: string) => {
    if (path.startsWith("/api/admin/backups/history"))
      return Promise.resolve(responses.history ?? history());
    if (path.startsWith("/api/admin/backups"))
      return Promise.resolve(responses.status ?? backupStatus());
    if (path.startsWith("/api/admin/storage"))
      return Promise.resolve(responses.storage ?? storageReport());
    return Promise.reject(new Error(`ruta inesperada ${path}`));
  });
}

function renderPage(page: ReactNode, path = "/") {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>{page}</MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  state.get.mockReset();
  state.put.mockReset();
  state.post.mockReset();
  state.notify.mockReset();
  state.permissions = [
    "platform.backups.read",
    "platform.backups.manage",
    "platform.storage.read",
  ];
  // La pantalla calcula antigüedades contra la hora del servidor (`now`), no contra el reloj del equipo.
});

afterEach(cleanup);

describe("formato de Respaldos y Almacenamiento", () => {
  it("formatBytes usa unidades binarias con un decimal", () => {
    expect(formatBytes(0)).toBe("0 B");
    expect(formatBytes(1023)).toMatch(/^1\D023 B$/);
    expect(formatBytes(1024)).toMatch(/^1,0 KiB$/);
    expect(formatBytes(512 * 1024 * 1024)).toMatch(/^512,0 MiB$/);
    expect(formatBytes(1.5 * 1024 ** 3)).toMatch(/^1,5 GiB$/);
    expect(formatSignedBytes(2 * 1024 * 1024)).toMatch(/^\+2,0 MiB$/);
    expect(formatSignedBytes(0)).toBe("0 B");
  });

  it("muestra la hora UTC y la de Costa Rica (UTC−6)", () => {
    expect(hourLabel(7)).toBe("07:00 UTC (01:00 hora de Costa Rica)");
    expect(hourLabel(0)).toBe("00:00 UTC (18:00 hora de Costa Rica)");
    expect(hourLabel(5)).toBe("05:00 UTC (23:00 hora de Costa Rica)");
  });

  it("formatDuration y ageLabel son legibles", () => {
    expect(formatDuration(400)).toBe("menos de 1 s");
    expect(formatDuration(42_000)).toBe("42 s");
    expect(formatDuration(130_000)).toBe("2 min 10 s");
    const now = new Date("2026-12-15T09:30:00Z");
    expect(ageLabel("2026-12-15T09:10:00Z", now)).toBe(
      "hace menos de una hora",
    );
    expect(ageLabel("2026-12-15T07:20:00Z", now)).toBe("hace 2 horas");
    expect(ageLabel("2026-12-10T07:20:00Z", now)).toBe("hace 5 días");
  });

  it.each([
    ["2026-12-15T09:30:00Z", "daily", 7, "2026-12-16T10:17:00Z"],
    ["2026-12-15T06:00:00Z", "daily", 7, "2026-12-15T10:17:00Z"],
    ["2026-12-15T09:30:00Z", "every_6h", 7, "2026-12-15T15:17:00Z"],
    ["2026-12-15T09:30:00Z", "every_12h", 7, "2026-12-15T20:17:00Z"],
    ["2026-12-15T09:30:00Z", "weekly", 7, "2026-12-20T10:17:00Z"],
    ["2026-12-13T08:00:00Z", "weekly", 7, "2026-12-20T10:17:00Z"],
  ])(
    "el próximo ciclo desde %s (%s, hora %i) es %s",
    (now, frequency, hour, expected) => {
      expect(
        nextScheduledCycle(
          new Date(now),
          frequency,
          hour,
          17,
          [0, 5, 10, 15, 20],
        )
          ?.toISOString()
          .replace(".000", ""),
      ).toBe(expected);
    },
  );

  it("desactivado no tiene próximo ciclo", () => {
    expect(
      nextScheduledCycle(new Date(NOW), "disabled", 7, 17, [0, 5, 10, 15, 20]),
    ).toBeNull();
  });
});

describe("Respaldos", () => {
  it("muestra el estado, el próximo respaldo y la configuración vigente", async () => {
    route({});
    renderPage(<BackupsPage />);

    expect(await screen.findByText(/Al día\./)).toBeInTheDocument();
    expect(
      screen.getByText(/hace 2 horas · 5,0 MiB · 2 min 10 s/),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/\(hora de Costa Rica\)/, { selector: "dd span" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("combobox", { name: /Frecuencia/ })).toHaveValue(
      "daily",
    );
    expect(
      screen.getByRole("combobox", { name: /Hora de referencia/ }),
    ).toHaveValue("7");
    expect(
      screen.getByRole("combobox", { name: /Cuánto se conservan/ }),
    ).toHaveValue("30");
    expect(
      screen.getByText(/Los cambios se aplican en el próximo ciclo del flujo/),
    ).toBeInTheDocument();
  });

  it.each([
    ["stale", /Atrasado\./, /más del doble de la frecuencia elegida \(48 h\)/],
    ["failing", /Fallando\./, /Se reintenta automáticamente pasadas 3 horas/],
    ["never", /Sin respaldos\./, /Todavía no hay ningún respaldo correcto/],
    ["disabled", /Desactivado\./, /respaldos automáticos están desactivados/],
  ])("avisa con texto cuando la salud es %s", async (health, title, text) => {
    route({
      status: backupStatus({
        health,
        lastSuccess: health === "never" ? null : run(),
      }),
    });
    renderPage(<BackupsPage />);

    const alert = await screen.findByText(title);
    expect(alert.closest("[role='status'], [role='alert']")).toHaveTextContent(
      text,
    );
  });

  it("la vista previa cambia con la frecuencia elegida y explica cuándo aplican los cambios", async () => {
    route({});
    const user = userEvent.setup();
    renderPage(<BackupsPage />);
    await screen.findByText(/Al día\./);

    expect(
      screen.getByText(/próximo ciclo programado correría el/),
    ).toBeInTheDocument();
    await user.selectOptions(
      screen.getByRole("combobox", { name: /Frecuencia/ }),
      "disabled",
    );
    expect(
      screen.getByText(/no se harán respaldos automáticos/),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("combobox", { name: /Hora de referencia/ }),
    ).toBeDisabled();
  });

  it("guarda solo lo permitido y refleja el resultado", async () => {
    route({});
    state.put.mockResolvedValue(
      backupStatus({
        settings: {
          frequency: "weekly",
          preferredHourUtc: 3,
          retentionDays: 90,
          updatedAt: "2026-12-15T09:31:00Z",
        },
      }),
    );
    const user = userEvent.setup();
    renderPage(<BackupsPage />);
    await screen.findByText(/Al día\./);

    const save = screen.getByRole("button", { name: "Guardar cambios" });
    expect(save).toBeDisabled();
    await user.selectOptions(
      screen.getByRole("combobox", { name: /Frecuencia/ }),
      "weekly",
    );
    await user.selectOptions(
      screen.getByRole("combobox", { name: /Hora de referencia/ }),
      "3",
    );
    await user.selectOptions(
      screen.getByRole("combobox", { name: /Cuánto se conservan/ }),
      "90",
    );
    await user.click(save);

    await waitFor(() => expect(state.put).toHaveBeenCalledTimes(1));
    expect(state.put.mock.calls[0]?.[0]).toBe("/api/admin/backups/settings");
    expect(state.put.mock.calls[0]?.[2]).toEqual({
      frequency: "weekly",
      preferredHourUtc: 3,
      retentionDays: 90,
    });
    await waitFor(() =>
      expect(state.notify).toHaveBeenCalledWith(
        "Configuración guardada.",
        "success",
      ),
    );
  });

  it("muestra el error del servidor si la configuración no es válida", async () => {
    route({});
    state.put.mockRejectedValue(
      new ApiError({
        status: 400,
        code: "identity.backups.invalid_settings",
        detail: "Elija una de las frecuencias de la lista.",
        traceId: "t-1",
      }),
    );
    const user = userEvent.setup();
    renderPage(<BackupsPage />);
    await screen.findByText(/Al día\./);

    await user.selectOptions(
      screen.getByRole("combobox", { name: /Frecuencia/ }),
      "weekly",
    );
    await user.click(screen.getByRole("button", { name: "Guardar cambios" }));

    expect(
      await screen.findByText("Elija una de las frecuencias de la lista."),
    ).toBeInTheDocument();
  });

  it("pide un respaldo y avisa cuánto puede tardar; una solicitud en espera bloquea el botón", async () => {
    route({});
    state.post.mockResolvedValue(
      backupStatus({ requestPendingSince: "2026-12-15T09:31:00Z" }),
    );
    const user = userEvent.setup();
    renderPage(<BackupsPage />);
    await screen.findByText(/Al día\./);

    expect(
      screen.getByText(/puede tardar hasta unas 5 horas/),
    ).toBeInTheDocument();
    await user.click(
      screen.getByRole("button", { name: "Pedir respaldo ahora" }),
    );
    await waitFor(() =>
      expect(state.post).toHaveBeenCalledWith(
        "/api/admin/backups/request",
        expect.anything(),
      ),
    );
    expect(
      await screen.findByText(
        /Respaldo pedido el .* Está en espera del próximo ciclo/,
      ),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Pedir respaldo ahora" }),
    ).toBeDisabled();
  });

  it("sin permiso de gestión es de solo lectura", async () => {
    state.permissions = ["platform.backups.read"];
    route({});
    renderPage(<BackupsPage />);

    expect(
      await screen.findByText(/no cambiar su configuración/),
    ).toBeInTheDocument();
    expect(screen.getByRole("combobox", { name: /Frecuencia/ })).toBeDisabled();
    expect(
      screen.queryByRole("button", { name: "Guardar cambios" }),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Pedir respaldo ahora" }),
    ).not.toBeInTheDocument();
  });

  it("lista el historial con el resultado en texto y la etapa que falló", async () => {
    route({
      history: history(
        [
          run({
            id: "a",
            status: "failed",
            errorCode: "upload_failed",
            sizeBytes: null,
            label: "solicitado",
          }),
          run({ id: "b", label: "pre-deploy" }),
          run({ id: "c", label: "inventado" }),
        ],
        23,
      ),
    });
    renderPage(<BackupsPage />, "/?page=1");

    const list = await screen.findByRole("list", {
      name: "Historial de respaldos",
    });
    const rows = within(list).getAllByRole("listitem");
    expect(rows).toHaveLength(3);
    expect(within(rows[0]!).getByText("Fallido")).toBeInTheDocument();
    expect(
      within(rows[0]!).getByText("No se pudo guardar la copia cifrada"),
    ).toBeInTheDocument();
    expect(within(rows[0]!).getByText(/Pedido desde aquí/)).toBeInTheDocument();
    expect(within(rows[1]!).getByText("Correcto")).toBeInTheDocument();
    expect(
      within(rows[1]!).getByText(/Antes de un despliegue/),
    ).toBeInTheDocument();
    expect(within(rows[2]!).getByText(/Otro/)).toBeInTheDocument();
    expect(screen.getByText(/23 resultados/)).toBeInTheDocument();
  });

  it("el historial vacío lo dice", async () => {
    route({ history: history([]) });
    renderPage(<BackupsPage />);

    expect(
      await screen.findByText(/Todavía no hay respaldos en el historial/),
    ).toBeInTheDocument();
  });

  it("no tiene violaciones de accesibilidad", async () => {
    route({});
    const { container } = renderPage(<BackupsPage />);
    await screen.findByText(/Al día\./);
    await screen.findByRole("list", { name: "Historial de respaldos" });

    expect(await axe(container)).toHaveNoViolations();
  });
});

describe("Almacenamiento", () => {
  it("muestra el uso con el valor en texto y el medidor accesible", async () => {
    route({});
    renderPage(<StoragePage />);

    expect(
      await screen.findByText("20,0 MiB", { selector: "p" }),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/20,0 MiB de 512,0 MiB \(3,9 %\)/),
    ).toBeInTheDocument();
    const meter = screen.getByRole("meter", {
      name: "Uso de la base de datos frente al límite",
    });
    expect(meter).toHaveAttribute("aria-valuenow", "3.9");
    expect(meter).toHaveAttribute(
      "aria-valuetext",
      expect.stringContaining("3,9 %"),
    );
    expect(
      screen.getByText("Aviso desde 80 % · Crítico desde 90 %"),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/Límite del plan gratuito de Neon/),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/Identity__Storage__LimitBytes/),
    ).toBeInTheDocument();
  });

  it.each([
    ["warning", 84.2, /Atención/, /Conviene revisar qué crece/],
    ["critical", 93.5, /Crítico/, /actúe pronto/],
  ])(
    "el nivel %s se dice con texto y aviso, no solo con color",
    async (level, usagePercent, badge, text) => {
      route({ storage: storageReport({ level, usagePercent }) });
      renderPage(<StoragePage />);

      expect(
        await screen.findByText(badge, { selector: "span" }),
      ).toBeInTheDocument();
      expect(screen.getByText(text)).toBeInTheDocument();
    },
  );

  it("lista cada aplicación con su tamaño, su porcentaje y el desglose en texto", async () => {
    route({});
    const user = userEvent.setup();
    renderPage(<StoragePage />);

    const list = await screen.findByRole("list", {
      name: "Tamaño por aplicación",
    });
    const rows = Array.from(list.children) as HTMLElement[];
    expect(rows).toHaveLength(2);
    expect(within(rows[0]!).getByText("12,0 MiB")).toBeInTheDocument();
    expect(within(rows[0]!).getByText("60,0 % de la base")).toBeInTheDocument();
    expect(
      within(rows[0]!).getByText(
        /Tablas 8,0 MiB · Índices 3,0 MiB · TOAST 1,0 MiB/,
      ),
    ).toBeInTheDocument();
    expect(
      within(rows[0]!).getByText(/\+2,0 MiB en los últimos 30 días/),
    ).toBeInTheDocument();
    expect(
      within(rows[0]!).getByRole("meter", { name: /Workspace: 12,0 MiB/ }),
    ).toBeInTheDocument();

    await user.click(within(rows[0]!).getByText(/Tablas más grandes/));
    expect(within(rows[0]!).getByText("audit_logs")).toBeVisible();
    expect(
      screen.getByText(/Fuera de estos esquemas .*: 2,0 MiB/),
    ).toBeInTheDocument();
  });

  it("explica con honestidad lo que no se pudo leer por falta de permisos", async () => {
    route({
      storage: storageReport({
        databaseBytes: null,
        usagePercent: null,
        level: "unknown",
        databaseIssue: "permission",
        schemasIssue: "unavailable",
        schemas: [],
        otherBytes: null,
        history: [],
        growth: {
          trend: "insufficient",
          windowDays: 30,
          bytesPerDay: null,
          daysToLimit: null,
          projectedFullOn: null,
        },
      }),
    });
    renderPage(<StoragePage />);

    expect(
      await screen.findByText(/no tiene permiso para leer el tamaño total/),
    ).toBeInTheDocument();
    expect(
      screen.getByText(
        /No se pudo leer el detalle por aplicación en este momento/,
      ),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("meter", { name: /Uso de la base/ }),
    ).not.toBeInTheDocument();
    expect(
      screen.getByText(/Todavía no hay suficientes días de datos/),
    ).toBeInTheDocument();
  });

  it("muestra el crecimiento, la fecha proyectada y los datos del gráfico", async () => {
    route({});
    renderPage(<StoragePage />);

    expect(
      await screen.findByText(/El tamaño crece unos 1,0 MiB por día/),
    ).toBeInTheDocument();
    expect(
      screen.getByText(
        /llegaría al límite el 16 de enero de 2027 \(en 32 días\)/,
      ),
    ).toBeInTheDocument();
    const chart = screen.getByRole("img", {
      name: /Tamaño de la base de datos: 17,0 MiB el 12 de diciembre de 2026 y 20,0 MiB el 15 de diciembre de 2026/,
    });
    expect(chart).toBeInTheDocument();
    expect(screen.getByText("Ver los datos del gráfico")).toBeInTheDocument();
  });

  it.each([
    ["stable", /El tamaño se mantiene estable/],
    ["shrinking", /El tamaño está bajando/],
  ])("tendencia %s", async (trend, text) => {
    route({
      storage: storageReport({
        growth: {
          trend,
          windowDays: 30,
          bytesPerDay: trend === "stable" ? 0 : -MiB,
          daysToLimit: null,
          projectedFullOn: null,
        },
      }),
    });
    renderPage(<StoragePage />);

    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(screen.queryByText(/llegaría al límite/)).not.toBeInTheDocument();
  });

  it("crecimiento sin fecha previsible lo dice", async () => {
    route({
      storage: storageReport({
        growth: {
          trend: "growing",
          windowDays: 30,
          bytesPerDay: 5000,
          daysToLimit: null,
          projectedFullOn: null,
        },
      }),
    });
    renderPage(<StoragePage />);

    expect(
      await screen.findByText(
        /no se prevé llegar al límite en los próximos 10 años/,
      ),
    ).toBeInTheDocument();
  });

  it("muestra la composición (tablas, índices y TOAST) con cifras", async () => {
    route({});
    renderPage(<StoragePage />);

    const img = await screen.findByRole("img", {
      name: /Composición del almacenamiento/,
    });
    expect(img).toHaveAttribute(
      "aria-label",
      expect.stringContaining("Tablas 13,0 MiB"),
    );
    expect(screen.getByText("TOAST (valores largos)")).toBeInTheDocument();
  });

  it("no tiene violaciones de accesibilidad", async () => {
    route({ storage: storageReport({ level: "warning", usagePercent: 84.2 }) });
    const { container } = renderPage(<StoragePage />);
    await screen.findByRole("list", { name: "Tamaño por aplicación" });

    expect(await axe(container)).toHaveNoViolations();
  });

  it("si la consulta falla ofrece reintentar", async () => {
    state.get.mockRejectedValue(new Error("red"));
    renderPage(<StoragePage />);

    expect(
      await screen.findByRole("button", { name: "Reintentar" }),
    ).toBeInTheDocument();
  });
});
