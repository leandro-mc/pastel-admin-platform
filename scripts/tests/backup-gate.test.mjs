import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { chmodSync, existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";

// Prueba de scripts/backup-gate.sh sin base de datos: un `psql` falso (primero en el PATH) devuelve la salida que cada caso
// necesita. Comprueba que la salida se valida contra listas cerradas, que ante cualquier duda se respalda a la cadencia diaria
// por defecto sin borrar respaldos antiguos, y que nada de lo que devuelva la base llega a un comando de shell ni a los registros.
// Con BACKUP_GATE_TEST_DATABASE_URL (una base de pruebas con las tablas de Identity) también se ejecuta el script contra una base real.

const root = resolve(dirname(fileURLToPath(import.meta.url)), "..", "..");
const scripts = join(root, "scripts");
const gate = join(scripts, "backup-gate.sh");
const isWindows = process.platform === "win32";

const shim = `#!/usr/bin/env bash
printf '%s\\n' "$PGOPTIONS" > "$FAKE_PSQL_DIR/pgoptions"
printf '%s\\n' "$@" > "$FAKE_PSQL_DIR/args"
if [ -n "\${FAKE_PSQL_STDERR:-}" ]; then printf '%s\\n' "$FAKE_PSQL_STDERR" >&2; fi
printf '%b' "\${FAKE_PSQL_OUTPUT:-}"
exit "\${FAKE_PSQL_EXIT:-0}"
`;

function sandbox() {
  const dir = mkdtempSync(join(tmpdir(), "backup-gate-"));
  const bin = join(dir, "bin");
  spawnSync("mkdir", ["-p", bin]);
  writeFileSync(join(bin, "psql"), shim);
  chmodSync(join(bin, "psql"), 0o755);
  return { dir, bin, output: join(dir, "github-output") };
}

function runGate(box, { psql = "", exit = 0, stderr = "", event = "schedule", fallbackHour, databaseUrl = "url-falsa-de-prueba" } = {}) {
  const env = {
    PATH: `${box.bin}:${process.env.PATH}`,
    HOME: box.dir,
    FAKE_PSQL_DIR: box.dir,
    FAKE_PSQL_OUTPUT: psql,
    FAKE_PSQL_EXIT: String(exit),
    FAKE_PSQL_STDERR: stderr,
    BACKUP_GATE_EVENT: event,
    GITHUB_OUTPUT: box.output,
  };
  if (databaseUrl !== null) env.DATABASE_URL = databaseUrl;
  if (fallbackHour !== undefined) env.BACKUP_GATE_FALLBACK_HOUR = String(fallbackHour);
  const result = spawnSync("bash", [gate], { env, encoding: "utf8" });
  const github = existsSync(box.output) ? readFileSync(box.output, "utf8") : "";
  return { status: result.status, stdout: result.stdout, stderr: result.stderr, github };
}

function parse(text) {
  return Object.fromEntries(
    text
      .split("\n")
      .filter((line) => line.includes("="))
      .map((line) => [line.slice(0, line.indexOf("=")), line.slice(line.indexOf("=") + 1)]),
  );
}

function withBox(fn) {
  const box = sandbox();
  try {
    return fn(box);
  } finally {
    rmSync(box.dir, { recursive: true, force: true });
  }
}

const options = { skip: isWindows ? "requiere bash" : false };

test("la sintaxis de los scripts de respaldo es válida (bash -n)", options, () => {
  for (const script of ["backup-gate.sh", "backup-db.sh", "backup-lib.sh", "install-age.sh"]) {
    const result = spawnSync("bash", ["-n", join(scripts, script)], { encoding: "utf8" });
    assert.equal(result.status, 0, `${script}: ${result.stderr}`);
  }
});

test("toca por ciclo vencido: lo dice por stdout y en GITHUB_OUTPUT con la etiqueta y la retención", options, () =>
  withBox((box) => {
    const run = runGate(box, { psql: "t|slot|programado|30|daily\n" });
    assert.equal(run.status, 0);
    assert.deepEqual(parse(run.stdout), { due: "true", label: "programado", retention_days: "30", reason: "slot" });
    assert.deepEqual(parse(run.github), { due: "true", label: "programado", retention_days: "30", reason: "slot" });
  }));

test("una solicitud inmediata toca con la etiqueta solicitado y la retención configurada", options, () =>
  withBox((box) => {
    const run = runGate(box, { psql: "t|requested|solicitado|90|weekly\n" });
    assert.deepEqual(parse(run.stdout), { due: "true", label: "solicitado", retention_days: "90", reason: "requested" });
  }));

for (const [reason, frequency] of [
  ["none", "daily"],
  ["disabled", "disabled"],
  ["backoff", "every_6h"],
]) {
  test(`no toca (${reason}): due=false y etiqueta vacía`, options, () =>
    withBox((box) => {
      const run = runGate(box, { psql: `f|${reason}||30|${frequency}\n` });
      assert.equal(run.status, 0);
      assert.deepEqual(parse(run.stdout), { due: "false", label: "", retention_days: "30", reason });
    }));
}

test("un disparo manual (workflow_dispatch) siempre respalda con la etiqueta manual", options, () =>
  withBox((box) => {
    const run = runGate(box, { psql: "f|none||60|daily\n", event: "workflow_dispatch" });
    assert.deepEqual(parse(run.stdout), { due: "true", label: "manual", retention_days: "60", reason: "manual" });
  }));

const invalidOutputs = {
  "texto sin formato": "hola\n",
  "salida vacía": "",
  "dos filas": "t|slot|programado|30|daily\nt|slot|programado|30|daily\n",
  "etiqueta inventada": "t|slot|programado;touch ETIQUETA|30|daily\n",
  "etiqueta fuera de la lista": "t|slot|rm|30|daily\n",
  "toca sin etiqueta": "t|slot||30|daily\n",
  "no toca con etiqueta": "f|none|programado|30|daily\n",
  "motivo desconocido": "t|otro|programado|30|daily\n",
  "motivo incoherente con toca": "t|none|programado|30|daily\n",
  "retención menor al mínimo": "t|slot|programado|5|daily\n",
  "retención mayor al máximo": "t|slot|programado|400|daily\n",
  "retención con comando": "t|slot|programado|30; touch RETENCION|daily\n",
  "frecuencia desconocida": "t|slot|programado|30|hourly\n",
  "toca con valor no booleano": "x|slot|programado|30|daily\n",
  "columnas de más": "t|slot|programado|30|daily|extra\n",
};

for (const [name, output] of Object.entries(invalidOutputs)) {
  test(`salida inválida de la base (${name}): cadencia diaria por defecto, sin retención y sin ejecutar nada`, options, () =>
    withBox((box) => {
      const hour = new Date().getUTCHours();
      const run = runGate(box, { psql: output, fallbackHour: hour });
      assert.equal(run.status, 0);
      const out = parse(run.stdout);
      if (new Date().getUTCHours() === hour) {
        assert.deepEqual(out, { due: "true", label: "programado", retention_days: "", reason: "fallback" });
      }
      // La retención vacía hace que backup-db.sh no borre respaldos antiguos.
      assert.equal(out.retention_days, "");
      assert.match(run.stderr, /::warning::/);
      assert.equal(existsSync(join(box.dir, "ETIQUETA")) || existsSync(join(box.dir, "RETENCION")), false);
      assert.equal(existsSync("ETIQUETA") || existsSync("RETENCION"), false);
    }));
}

test("si la base no responde (psql falla), respalda diario a la hora por defecto y no otras horas", options, () =>
  withBox((box) => {
    const hour = new Date().getUTCHours();
    const onHour = runGate(box, { exit: 2, fallbackHour: hour });
    const offHour = runGate(box, { exit: 2, fallbackHour: (hour + 12) % 24 });
    if (new Date().getUTCHours() === hour) {
      assert.deepEqual(parse(onHour.stdout), { due: "true", label: "programado", retention_days: "", reason: "fallback" });
      assert.deepEqual(parse(offHour.stdout), { due: "false", label: "", retention_days: "", reason: "fallback" });
    }
  }));

test("sin base y disparo manual respalda igualmente", options, () =>
  withBox((box) => {
    const run = runGate(box, { exit: 2, event: "workflow_dispatch" });
    assert.deepEqual(parse(run.stdout), { due: "true", label: "manual", retention_days: "", reason: "fallback" });
  }));

test("una hora de respaldo por defecto inválida vuelve a 07 UTC (no se interpreta como código)", options, () =>
  withBox((box) => {
    const run = runGate(box, { exit: 2, fallbackHour: "7; touch HORA" });
    assert.equal(run.status, 0);
    assert.equal(existsSync(join(box.dir, "HORA")), false);
    assert.equal(existsSync("HORA"), false);
    assert.equal(parse(run.stdout).reason, "fallback");
  }));

test("el error de psql (que puede nombrar el servidor) no llega a los registros", options, () =>
  withBox((box) => {
    const run = runGate(box, { exit: 2, stderr: "FATAL: no se pudo conectar a ep-servidor-secreto.region.example", fallbackHour: 3 });
    assert.doesNotMatch(run.stdout + run.stderr + run.github, /servidor-secreto|ep-/);
    assert.doesNotMatch(run.stdout + run.stderr + run.github, /url-falsa-de-prueba/);
  }));

test("sin DATABASE_URL falla con un error claro y no decide nada", options, () =>
  withBox((box) => {
    const run = runGate(box, { databaseUrl: null });
    assert.equal(run.status, 1);
    assert.match(run.stderr, /::error::/);
    assert.doesNotMatch(run.stdout + run.github, /due=/);
  }));

test("la consulta corre en solo lectura, con tiempo límite y deteniéndose ante errores", options, () =>
  withBox((box) => {
    runGate(box, { psql: "f|none||30|daily\n" });
    const pgoptions = readFileSync(join(box.dir, "pgoptions"), "utf8");
    assert.match(pgoptions, /default_transaction_read_only=on/);
    assert.match(pgoptions, /statement_timeout=30000/);
    const args = readFileSync(join(box.dir, "args"), "utf8").split("\n");
    assert.ok(args.includes("ON_ERROR_STOP=1"));
    assert.ok(args.includes("-X"));
    assert.ok(args.some((arg) => arg.endsWith("scripts/backup-gate.sql")));
    assert.ok(args.includes("-f"));
  }));

test("el SQL de la compuerta es una sola sentencia fija de solo lectura", () => {
  const sql = readFileSync(join(scripts, "backup-gate.sql"), "utf8");
  const code = sql
    .split("\n")
    .filter((line) => !line.trim().startsWith("--"))
    .join("\n");
  assert.doesNotMatch(code, /\b(insert|update|delete|drop|alter|create|truncate|grant|revoke|copy)\b/i);
  assert.doesNotMatch(code, /\\|:'/);
  assert.equal((code.match(/;/g) ?? []).length, 1);
});

test("contra una base real (BACKUP_GATE_TEST_DATABASE_URL) devuelve una decisión válida", {
  skip: isWindows || !process.env.BACKUP_GATE_TEST_DATABASE_URL ? "defina BACKUP_GATE_TEST_DATABASE_URL" : false,
}, () => {
  const output = join(mkdtempSync(join(tmpdir(), "backup-gate-real-")), "github-output");
  const result = spawnSync("bash", [gate], {
    env: { PATH: process.env.PATH, HOME: process.env.HOME, DATABASE_URL: process.env.BACKUP_GATE_TEST_DATABASE_URL, GITHUB_OUTPUT: output },
    encoding: "utf8",
  });
  assert.equal(result.status, 0, result.stderr);
  const out = parse(result.stdout);
  assert.match(out.due, /^(true|false)$/);
  assert.notEqual(out.reason, "fallback", "con la base de pruebas migrada no debería recurrir al respaldo por defecto");
  assert.match(out.retention_days, /^\d{1,3}$/);
  assert.deepEqual(parse(readFileSync(output, "utf8")), out);
});
