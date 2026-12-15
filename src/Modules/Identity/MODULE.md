# Identity — ficha técnica backend

Estado: **implementación completa y validada en lo esencial** (backend 51/51, PostgreSQL 46/46; ver `docs/progress/PLATAFORMA.md`). Las pruebas diferidas pertenecen a la Etapa 2 (`docs/PROGRESS.md` §5).

- Código: `identity`; esquema PostgreSQL: `identity`.
- Proyecto: `src/Modules/Identity/Pastel.Modules.Identity`.
- Contexto: `IdentityDbContext`; migraciones propias. No usar `EnsureCreated`.
- Responsabilidad: sesión, login local/Google, cuentas, roles, permisos de plataforma, catálogo de módulos y auditoría.
- Identity siempre se incluye en cualquier build `PASTEL_MODULES`.

## Contratos actuales

- `/api/auth/options`, `/api/auth/csrf`, login, registro si está habilitado, refresh, logout, cuenta actual y cambio de contraseña.
- Google opcional: `/api/auth/google/start` y `/api/auth/google/complete`, con callback según `App:PublicBaseUrl`.
- Recuperación de contraseña por correo: `POST /api/auth/forgot-password` (siempre 202) y `POST /api/auth/reset-password` (204, no abre sesión); `passwordReset` en las opciones. Códigos: `identity.password_reset.unavailable` (403), `.invalid` (400, enlace malo, vencido o usado) y `.email_invalid` (400). Enlace de un uso, 30 min, solo su hash en `identity.password_reset_tokens`; la retención lo borra 7 días tras vencer. Correo en `Email/`: `IEmailSender` (Brevo por HTTPS o Log), `EmailOutbox` y `EmailDispatchService` (envío en segundo plano), `EmailTemplates`; `PasswordResetRequestLimiter` (3 por correo y hora). Reglas y configuración: `docs/SECURITY.md`, `docs/OPERATIONS.md` §8.
- Administración: usuarios, roles, permisos, módulos y auditoría en `/api/admin/*`.
- Accesos por aplicación: `GET /api/auth/apps` y `PUT`/`DELETE /api/auth/apps/{code}` (propia cuenta); `GET /api/admin/apps`, `GET /api/admin/apps/{code}/access` y `PUT …/access/{userId}`. Códigos: `identity.app.not_found` (404), `identity.app.activation_unavailable` (409), `identity.app.role_not_in_app` (400). El registro acepta `apps` y las opciones de ingreso las listan. Reglas en `docs/SECURITY.md`.
- Modo desarrollador: `GET /api/admin/developer/roles?app=<código>` (permiso `platform.developer.mode`) con las definiciones de rol de una app para la vista previa de la interfaz; no concede nada. Códigos propios: `identity.developer.app_not_found` (404) e `identity.privilege.developer_mode_individual_only` (403, no se concede a roles). Ver `docs/SECURITY.md`.
- Agentes de IA (MCP): Identity guarda y audita lo que decide `Pastel.Agents` (`AgentStore` implementa `IAgentStore`; tablas `agent_clients`, `agent_auth_codes`, `agent_grants`, `agent_tokens` y `agent_activity`, solo hashes de tokens). `GET /api/agents`, `GET`/`POST /api/agents/authorize` (aprobación), `PUT …/grants/{id}/scopes`, `DELETE …/grants/{id}` y `GET …/grants/{id}/activity` exigen sesión y filtran por la cuenta (la concesión ajena es 404). `SessionIssuer.RevokeAllAsync` revoca también las concesiones. La retención borra actividad (90 días), tokens y códigos vencidos. Reglas: `docs/SECURITY.md`.
- Permisos funcionales: `dashboard.view`, `settings.*` y permisos reservados `platform.*`.
- La autorización se aplica en servidor con `RequirePermission`, `RequireSession` o `AllowAnonymousExplicit`; denegación por defecto.
- Las cookies de sesión son `HttpOnly`; las escrituras verifican CSRF. Refresh tokens se almacenan como hash y se rotan.
- El registro de login/Google no debe revelar si una cuenta existe; nunca registrar contraseñas, tokens, cookies, OAuth `code` o `state`.

## Arranque y privilegios

- `ProductionSecurityValidationTask` (orden -100) rechaza secretos de ejemplo, `TestingSeed:Enabled=true` y `Email:Provider=Log` en Production.
- `CatalogSyncTask` (10) sincroniza permisos y roles de sistema.
- `BootstrapAdminTask` (20) crea/restaura el administrador de arranque y el rol Owner/Superuser.
- `TestingSeedUsersTask` (30) crea tres fixtures únicamente cuando `TestingSeed:Enabled=true` y el entorno es Development/Testing.
- Administrator general no equivale a Owner/Superuser; las API administrativas no pueden conceder el rol Owner.
- Las reservas al propietario de cada app las declara su módulo con `PermissionGroup.GrantPolicy`; `PrivilegeGuard` y `CatalogSyncTask` las aplican sin nombrar módulos (`docs/SECURITY.md`).
- `platform.developer.mode` lo reciben automáticamente `Administrator` y `Owner/Superuser` en `CatalogSyncTask`; se concede además a cuentas concretas por excepción individual, nunca a roles personalizados (la sincronización lo retira de ellos).

## Respaldos y almacenamiento (solo Owner)

- Permisos reservados al Owner (`OperationsPermissions`, `GrantPolicy` Owner): `platform.backups.read`, `platform.backups.manage`, `platform.storage.read`.
- `GET /api/admin/backups` (estado, calendario efectivo, salud), `GET …/history?page=` (historial paginado), `PUT …/settings` (frecuencia 6/12/24/168 h, hora UTC, retención 7/14/30/60/90/180/365 días; sin cambio no audita) y `POST …/request` (pide un respaldo en el próximo ciclo; 409 `identity.backups.request_pending` si ya hay uno). Retraso máximo declarado: un ciclo del flujo (cada hora, minuto 17).
- `GET /api/admin/storage`: informe del catálogo de PostgreSQL (esquemas, tablas, índices, TOAST, 10 mayores tablas, instantáneas diarias, proyección lineal a 30 días y nivel 80 %/90 % contra el límite). Cada consulta va en transacción de solo lectura con `statement_timeout` de 8 s; sin permiso (42501) o no disponible se degrada con un aviso honesto, nunca con 500. Caché compartida de 60 s. Límite: `Identity:Storage:LimitBytes` (por defecto 0,5 GiB; válido entre 16 MiB y 10 TiB). `StorageSnapshotter` guarda una instantánea diaria (no corre en `Testing`); la retención las borra a los 400 días.
- Tablas del esquema `identity`: `backup_settings` (una fila), `backup_runs` (historial) y `storage_snapshots`.
- Auditoría: `admin.backups.viewed` y `admin.storage.viewed` (limitadas a 1 por usuario y acción cada 5 min por `ReadAuditThrottle`), `admin.backups.settings.changed` (antes y después) y `admin.backups.requested`. Nunca se expone cadena de conexión, repositorio de respaldos ni secretos.
- Límites de tasa por usuario: `identity-ops-read` 30/min y `identity-ops-write` 6/min; configurables con `Identity:Operations:ReadPerMinute` y `WritePerMinute` (1–600; un valor inválido se ignora).
- **Acoplamiento script-esquema:** el flujo `.github/workflows/backup.yml` (cron horario) ejecuta `scripts/backup-gate.sh`, que lee `backup-gate.sql` en solo lectura y decide si toca respaldar (`BackupSchedule` es su gemelo en C#, misma tabla de casos). `backup-record.sql` escribe `backup_runs` y consume la petición. Columnas de las que dependen: `backup_settings(id, frequency, preferred_hour_utc, retention_days, run_requested_at, run_requested_by)` y `backup_runs(id, started_at, finished_at, status, label, size_bytes, duration_ms, error_code)`. Si cambia una, cambie los SQL; `BackupGateTests` y `scripts/tests/backup-*.test.mjs` lo verifican. Sin base o con configuración inválida la compuerta cae a diario 07:00 UTC y no poda.

## Pendientes explícitos

Validado en PostgreSQL real (46/46): sesiones y refresh concurrentes, jerarquía de privilegios, CSRF, Google con el handler directo, migraciones desde base vacía, errores, logs y sembrador de QA; Google real se verificó a mano. Confirmar siempre que el sembrador de QA (`TESTING_SEED_ENABLED`) no esté activo en ningún entorno compartido. El resto de pruebas diferidas está en `docs/PROGRESS.md` §5.
