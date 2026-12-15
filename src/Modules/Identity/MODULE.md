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

## Panel y Seguridad de Workspace

Solo datos reales y agregados; sin valores de configuración, hashes ni tokens. Permisos `settings.overview.read`, `settings.security.read` y `settings.security.manage` (se siembran a Administrator y Owner; pueden ir en un rol de Workspace). Códigos `identity.security.*`.

- `GET /api/admin/overview` (`overview.read`): personas, seguridad, agentes, postura (resumen), eventos recientes (gravedad ≥ media, 7 días) y salud. Cada sección exige además el permiso de su fuente (`users.read`, `security.read`, `audit.read`) y llega `null` si falta; la salud solo pide el del panel. Salud: migraciones por módulo vía `IMigrationStatusProbe` (la registra `AddPastelDbContext`; nadie lee el esquema ajeno), versión, revisión (`App:Revision` o `+sha` del SDK; no hay otra fuente), entorno y arranque.
- `GET /api/admin/security/posture` (`security.read`): `Security/Posture/SecurityPosture.cs`, función pura de `PostureInput` (22 verificaciones, cada una con área, resultado `ok|attention|info`, gravedad, detalle, acción y destino simbólico). `PostureService` reúne los hechos (configuración de esta instancia, la petición y conteos agregados) y nunca copia un valor secreto. Reglas por tipo de entorno: lo normal en desarrollo es `info`, no falla.
- `GET /api/admin/security/sessions` (`security.read`): sesiones activas paginadas (cadena de renovaciones; «última actividad» = su última renovación; IP de la última renovación). `isCurrent` sale de la huella de la cookie de renovación (`CurrentSession`).
- `DELETE /api/admin/security/sessions/{id}` y `POST /api/admin/security/users/{userId}/revoke-sessions` (`security.manage`): cierran una sesión o todas y suben `TokenVersion` (corta el acceso en el acto). Nunca cierran la sesión actual (409 `current_session`); sobre sí mismo, «todas» conserva la actual. Sobre otra cuenta, `IPrivilegeGuard` (Owner solo lo toca Owner; Administrator solo quien es administrador). «Todas» revoca además las conexiones de agentes de esa cuenta.
- `GET /api/admin/security/agents` y `DELETE /api/admin/security/agents/{grantId}`: conexiones MCP (cliente, módulo, niveles, uso y llamadas/errores de 7 días en una consulta agrupada). Revocar usa el guardián y deja `RevokedReason="admin"`.
- `GET /api/admin/security/accounts?kind=privileged|locked|temporary`: cuentas con acceso de administración (rol Owner/Administrator o cualquier `settings.*`, `platform.workspace.access`, `platform.owner`, por rol o por excepción), bloqueadas por contraseña o con cambio pendiente. Sin «último ingreso» en el modelo: la actividad es la última renovación de sesión (el historial dura ~37 días).
- `POST /api/admin/security/users/{userId}/require-password-change` (`security.manage`): marca `MustChangePassword`. Rechaza la propia cuenta, las cuentas bloqueadas y las sin contraseña (Google): 409. Bloquear/desbloquear reutiliza `…/users/{id}/block|unblock` (`users.lock`).
- Caché: `SecuritySnapshotCache` (30 s, por instancia); toda escritura de seguridad la vacía. Índices propios (`AddSecurityIndexes`): sesiones activas, auditoría por acción y fecha, actividad de agentes por fecha.
- Auditoría: `admin.session.revoked`, `admin.session.revoked-all`, `admin.agent.revoked`, `admin.user.password-change-required`, `admin.audit.exported`. `AuditActions` fija gravedad (`low|medium|high|critical`) y categorías por prefijo (`access|session|admin|privilege|agents`).
- `GET /api/admin/audit` (`audit.read`) suma `category`, `severity` (mínima) y `hideRoutine`; ahora incluye el módulo `platform` (denegaciones de acceso). `GET /api/admin/audit/export`: CSV UTF-8 (fecha, gravedad, acción, módulo, actor, objetivo, traza; sin IP ni detalle; celdas neutralizadas contra fórmulas), tope 5000 filas (`X-Pastel-Export-Truncated`), una por persona cada 15 s (429) y deja `admin.audit.exported`. `GET /api/admin/audit/stats`: retención (`Identity:Retention:AuditLogRetentionDays`, 365 por defecto; 30–3650), evento más antiguo y tope.
- Fuera de alcance por ahora: dispositivo/agente de usuario por sesión (no se guarda), MFA, uso de Asistente (viviría en su módulo, no en Identity).

## Arranque y privilegios

- `ProductionSecurityValidationTask` (orden -100) rechaza secretos de ejemplo, `TestingSeed:Enabled=true` y `Email:Provider=Log` en Production.
- `CatalogSyncTask` (10) sincroniza permisos y roles de sistema.
- `BootstrapAdminTask` (20) crea/restaura el administrador de arranque y el rol Owner/Superuser.
- `TestingSeedUsersTask` (30) crea tres fixtures únicamente cuando `TestingSeed:Enabled=true` y el entorno es Development/Testing.
- Administrator general no equivale a Owner/Superuser; las API administrativas no pueden conceder el rol Owner.
- Las reservas al propietario de cada app las declara su módulo con `PermissionGroup.GrantPolicy`; `PrivilegeGuard` y `CatalogSyncTask` las aplican sin nombrar módulos (`docs/SECURITY.md`).
- `platform.developer.mode` lo reciben automáticamente `Administrator` y `Owner/Superuser` en `CatalogSyncTask`; se concede además a cuentas concretas por excepción individual, nunca a roles personalizados (la sincronización lo retira de ellos).

## Pendientes explícitos

Validado en PostgreSQL real (46/46): sesiones y refresh concurrentes, jerarquía de privilegios, CSRF, Google con el handler directo, migraciones desde base vacía, errores, logs y sembrador de QA; Google real se verificó a mano. Confirmar siempre que el sembrador de QA (`TESTING_SEED_ENABLED`) no esté activo en ningún entorno compartido. El resto de pruebas diferidas está en `docs/PROGRESS.md` §5.
