import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { chmodSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";

// Prueba de scripts/backup-db.sh con una base PostgreSQL de pruebas real (tablas de Identity migradas) y sin servicios externos:
// `docker` (el volcado) y `gh` (el repositorio de respaldos) son simulados; `age` y `psql` son los reales. Se omite sin
// BACKUP_GATE_TEST_DATABASE_URL (URI de la base de pruebas), bash, psql, age o jq. Comprueba el cifrado, el historial (éxito y cada
// etapa de fallo), la atención de la solicitud inmediata, la retención y que los registros no lleven el repositorio ni el servidor.

const root = resolve(dirname(fileURLToPath(import.meta.url)), "..", "..");
const script = join(root, "scripts", "backup-db.sh");
const databaseUrl = process.env.BACKUP_GATE_TEST_DATABASE_URL;
const has = (command) => spawnSync("bash", ["-c", `command -v ${command}`], { encoding: "utf8" }).status === 0;
const missing = process.platform === "win32" ? "bash" : ["psql", "age", "age-keygen", "jq"].find((tool) => !has(tool));
const skip = !databaseUrl ? "defina BACKUP_GATE_TEST_DATABASE_URL" : missing ? `falta ${missing}` : false;

const dockerShim = `#!/usr/bin/env bash
if [ "\${FAKE_DUMP_FAIL:-}" = 1 ]; then echo "pg_dump: error: servidor-secreto.example no responde" >&2; exit 1; fi
head -c "\${FAKE_DUMP_BYTES:-8192}" /dev/urandom
`;

const ghShim = `#!/usr/bin/env bash
printf '%s\\n' "$*" >> "$FAKE_DIR/gh.log"
case "$1 $2" in
  "release create")
    if [ "\${FAKE_GH_FAIL:-}" = 1 ]; then echo "gh: fallo con servidor-secreto.example" >&2; exit 1; fi
    cp "$4" "$FAKE_DIR/uploaded/" ;;
  "release list")
    if [ "\${FAKE_GH_LIST_FAIL:-}" = 1 ]; then echo "gh: HTTP 404 en propietario-falso/repositorio-falso" >&2; exit 1; fi
    cat "$FAKE_DIR/releases.json" ;;
  "release delete") printf '%s\\n' "$3" >> "$FAKE_DIR/deleted.log" ;;
esac
`;

const psql = (sql) => {
  const result = spawnSync("psql", [databaseUrl, "-X", "-q", "-tA", "-v", "ON_ERROR_STOP=1", "-c", sql], { encoding: "utf8" });
  assert.equal(result.status, 0, result.stderr);
  return result.stdout.trim();
};

const iso = (daysAgo, extraSeconds = 0) =>
  new Date(Date.now() - daysAgo * 86_400_000 + extraSeconds * 1000).toISOString().replace(/\.\d+Z$/, "Z");

function sandbox() {
  const dir = mkdtempSync(join(tmpdir(), "backup-db-"));
  const bin = join(dir, "bin");
  mkdirSync(bin);
  mkdirSync(join(dir, "uploaded"));
  for (const [name, body] of [["docker", dockerShim], ["gh", ghShim]]) {
    writeFileSync(join(bin, name), body);
    chmodSync(join(bin, name), 0o755);
  }
  const key = join(dir, "key.txt");
  spawnSync("age-keygen", ["-o", key], { encoding: "utf8" });
  const recipient = spawnSync("age-keygen", ["-y", key], { encoding: "utf8" }).stdout.trim();
  writeFileSync(join(dir, "releases.json"), "[]");
  return { dir, bin, key, recipient };
}

function run(box, args, extra = {}) {
  const env = {
    PATH: `${box.bin}:${process.env.PATH}`,
    HOME: box.dir,
    FAKE_DIR: box.dir,
    DATABASE_URL: databaseUrl,
    BACKUP_AGE_RECIPIENT: box.recipient,
    BACKUP_REPO: "propietario-falso/repositorio-falso",
    GH_TOKEN: "token-falso-de-prueba",
    ...extra,
  };
  const result = spawnSync("bash", [script, ...args], { env, cwd: box.dir, encoding: "utf8" });
  return { status: result.status, out: result.stdout, err: result.stderr, all: result.stdout + result.stderr };
}

function withBox(fn) {
  const box = sandbox();
  psql("TRUNCATE identity.backup_runs; DELETE FROM identity.backup_settings");
  try {
    return fn(box);
  } finally {
    psql("TRUNCATE identity.backup_runs; DELETE FROM identity.backup_settings");
    rmSync(box.dir, { recursive: true, force: true });
  }
}

const runs = () => psql("SELECT status || '|' || label || '|' || coalesce(error_code, '') || '|' || coalesce(size_bytes::text, '') FROM identity.backup_runs ORDER BY finished_at").split("\n").filter(Boolean);
const deleted = (box) => (existsSync(join(box.dir, "deleted.log")) ? readFileSync(join(box.dir, "deleted.log"), "utf8").split("\n").filter(Boolean) : []);

test("éxito: sube el volcado cifrado, registra el respaldo y no imprime el repositorio ni la base", { skip }, () =>
  withBox((box) => {
    const result = run(box, ["programado"], { BACKUP_RETENTION_DAYS: "30" });
    assert.equal(result.status, 0, result.all);
    assert.doesNotMatch(result.all, /repositorio-falso|propietario-falso|token-falso|postgres/);

    const [row] = runs();
    assert.match(row, /^success\|programado\|\|\d+$/);
    assert.ok(Number(row.split("|")[3]) >= 2048);

    // Lo subido está cifrado con age y el destinatario puede recuperarlo; nada queda en el directorio de trabajo.
    const uploaded = readdirSync(join(box.dir, "uploaded"));
    assert.equal(uploaded.length, 1);
    assert.match(uploaded[0], /^pastel-\d{8}T\d{6}Z-programado\.dump\.age$/);
    const plain = spawnSync("age", ["-d", "-i", box.key, join(box.dir, "uploaded", uploaded[0])]);
    assert.equal(plain.status, 0);
    assert.equal(plain.stdout.length, 8192);
    assert.equal(readdirSync(box.dir).some((name) => name.endsWith(".dump.age")), false);
    assert.match(readFileSync(join(box.dir, "gh.log"), "utf8"), /release create backup-\d{8}T\d{6}Z-programado/);
  }));

test("la solicitud inmediata hecha antes del respaldo se atiende y una posterior queda pendiente", { skip }, () =>
  withBox((box) => {
    psql(`INSERT INTO identity.backup_settings (id, frequency, preferred_hour_utc, retention_days, run_requested_at, updated_at) VALUES (1, 'daily', 7, 30, now() - interval '5 minutes', now())`);
    assert.equal(run(box, ["solicitado"], { BACKUP_RETENTION_DAYS: "30" }).status, 0);
    assert.equal(psql("SELECT count(*) FROM identity.backup_settings WHERE run_requested_at IS NULL"), "1");

    psql("UPDATE identity.backup_settings SET run_requested_at = now() + interval '1 hour'");
    assert.equal(run(box, ["programado"], { BACKUP_RETENTION_DAYS: "30" }).status, 0);
    assert.equal(psql("SELECT count(*) FROM identity.backup_settings WHERE run_requested_at IS NOT NULL"), "1");
  }));

test("fallo del volcado: se registra la etapa dump_failed y el error del servidor no llega al registro", { skip }, () =>
  withBox((box) => {
    const result = run(box, ["programado"], { FAKE_DUMP_FAIL: "1", BACKUP_RETENTION_DAYS: "30" });
    assert.notEqual(result.status, 0);
    assert.deepEqual(runs(), ["failed|programado|dump_failed|"]);
    assert.doesNotMatch(result.all, /servidor-secreto|repositorio-falso|token-falso/);
    assert.match(result.err, /etapa: dump_failed/);
    assert.equal(readdirSync(join(box.dir, "uploaded")).length, 0);
  }));

test("un volcado ínfimo se descarta como too_small y no se sube", { skip }, () =>
  withBox((box) => {
    const result = run(box, ["programado"], { FAKE_DUMP_BYTES: "100", BACKUP_RETENTION_DAYS: "30" });
    assert.notEqual(result.status, 0);
    // El tamaño de lo descartado queda en el historial: ayuda a diagnosticar.
    assert.equal(runs().length, 1);
    assert.match(runs()[0], /^failed\|programado\|too_small\|\d+$/);
    assert.ok(Number(runs()[0].split("|")[3]) < 2048);
    assert.equal(readdirSync(join(box.dir, "uploaded")).length, 0);
  }));

test("fallo al subir: se registra upload_failed, se borra el archivo local y no se oculta el fallo", { skip }, () =>
  withBox((box) => {
    const result = run(box, ["manual"], { FAKE_GH_FAIL: "1", BACKUP_RETENTION_DAYS: "30" });
    assert.notEqual(result.status, 0);
    assert.equal(runs().length, 1);
    assert.match(runs()[0], /^failed\|manual\|upload_failed\|\d+$/);
    assert.doesNotMatch(result.all, /servidor-secreto|repositorio-falso/);
    assert.equal(readdirSync(box.dir).some((name) => name.endsWith(".dump.age")), false);
  }));

test("una etiqueta inválida se rechaza antes de hacer nada", { skip }, () =>
  withBox((box) => {
    for (const label of ["Programado", "a;touch X", "con espacio", "x".repeat(25), "../x"]) {
      const result = run(box, [label]);
      assert.equal(result.status, 2, label);
    }
    assert.deepEqual(runs(), []);
    assert.equal(existsSync(join(box.dir, "X")), false);
    assert.equal(existsSync(join(box.dir, "gh.log")), false);
  }));

test("sin DATABASE_URL, destinatario o repositorio no corre", { skip }, () =>
  withBox((box) => {
    for (const name of ["DATABASE_URL", "BACKUP_AGE_RECIPIENT", "BACKUP_REPO", "GH_TOKEN"]) {
      const result = run(box, ["programado"], { [name]: "" });
      assert.notEqual(result.status, 0, name);
    }
    assert.deepEqual(runs(), []);
  }));

test("si la poda falla después de subir, el respaldo queda registrado como correcto y se avisa sin nombrar el repositorio", { skip }, () =>
  withBox((box) => {
    const result = run(box, ["programado"], { FAKE_GH_LIST_FAIL: "1", BACKUP_RETENTION_DAYS: "30" });
    assert.notEqual(result.status, 0); // el flujo debe marcarse en rojo para que alguien lo vea
    assert.equal(runs().length, 1);
    assert.match(runs()[0], /^success\|programado\|\|\d+$/);
    assert.match(result.err, /falló un paso posterior/);
    assert.doesNotMatch(result.all, /repositorio-falso|propietario-falso/);
  }));

function seedReleases(box) {
  // Dos respaldos del mismo mes hace 61 días (el segundo es el último del mes), uno reciente y uno ajeno a los respaldos.
  const old = [iso(61), iso(61, 1)];
  writeFileSync(
    join(box.dir, "releases.json"),
    JSON.stringify([
      { tagName: "backup-viejo-1", createdAt: old[0] },
      { tagName: "backup-viejo-2", createdAt: old[1] },
      { tagName: "backup-reciente", createdAt: iso(2) },
      { tagName: "otra-cosa", createdAt: iso(300) },
    ]),
  );
}

test("retención de 30 días: borra el respaldo antiguo que no es el último de su mes y respeta el resto", { skip }, () =>
  withBox((box) => {
    seedReleases(box);
    assert.equal(run(box, ["programado"], { BACKUP_RETENTION_DAYS: "30" }).status, 0);
    assert.deepEqual(deleted(box), ["backup-viejo-1"]);
  }));

test("sin la variable de retención lee la de la base (90 días: no borra nada de hace 61 días)", { skip }, () =>
  withBox((box) => {
    psql("INSERT INTO identity.backup_settings (id, frequency, preferred_hour_utc, retention_days, updated_at) VALUES (1, 'daily', 7, 90, now())");
    seedReleases(box);
    assert.equal(run(box, ["programado"]).status, 0);
    assert.deepEqual(deleted(box), []);
  }));

test("sin la variable de retención ni fila en la base rige el valor por defecto de 30 días", { skip }, () =>
  withBox((box) => {
    seedReleases(box);
    assert.equal(run(box, ["programado"]).status, 0);
    assert.deepEqual(deleted(box), ["backup-viejo-1"]);
  }));

test("una retención inválida en la variable no se usa: se lee de la base y nunca se interpreta como comando", { skip }, () =>
  withBox((box) => {
    seedReleases(box);
    const result = run(box, ["programado"], { BACKUP_RETENTION_DAYS: "30; touch RETENCION" });
    assert.equal(result.status, 0, result.all);
    assert.equal(existsSync(join(box.dir, "RETENCION")), false);
    assert.deepEqual(deleted(box), ["backup-viejo-1"]);
  }));
