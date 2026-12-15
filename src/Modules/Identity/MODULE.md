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
- Autoservicio de la cuenta («Mi cuenta»): `GET /api/auth/account` (nombre, correo, zona horaria, si tiene contraseña o Google) y `PUT /api/auth/account/profile` (`{displayName, timeZoneId}`). La cuenta sale siempre de la sesión: no hay id en ruta, consulta ni cuerpo, y el cuerpo es cerrado (`JsonUnmappedMemberHandling.Disallow`: `roles`, `isActive`, `email`… dan 400, no se ignoran). Validación en `Common/DisplayNames` (2–100, sin control ni marcas de dirección de texto) y `Common/AccountTimeZones` (IANA resoluble; vacío = la predeterminada `America/Costa_Rica`). Concurrencia optimista por `xmin` (409). Auditoría `user.profile.updated` con solo los campos que cambiaron. Código `identity.account.invalid` (400). Con contraseña temporal quedan bloqueados (no están en `AllowedPaths`).
- Cambio de correo propio (`Features/ChangeEmail`; tabla `email_change_tokens`, solo hash): `POST /api/auth/account/email` (`{newEmail, currentPassword}`) y `POST /api/auth/account/email/confirm` (`{token}`), ambos con sesión y `AuthRateLimit`. Solo existe con proveedor de correo y `App:PublicBaseUrl` (`EmailChangePolicy.MailAvailable`); `GET /api/auth/account` informa `emailChange {available, reason}` (`mail_unavailable`, `google`, `reserved`). Reautentica con la contraseña actual (`Reauthentication`: misma política de bloqueo que el ingreso; fallo = 400 `identity.password.current_incorrect`, bloqueada = 429 `identity.reauth.locked`). Responde 202 igual con la dirección libre u ocupada (si está ocupada no sale el enlace y la solicitud queda consumida); la dirección actual siempre recibe un aviso con la nueva enmascarada. Enlace de un uso, 30 min, en el fragmento de `/cuenta/correo`; límite de 3 solicitudes por hora y 1 por minuto contado sobre las solicitudes (no delata direcciones). Confirmar exige la sesión de la misma cuenta (enlace ajeno, usado, vencido o dirección tomada: un único 400 `identity.email_change.invalid`), cambia el correo, sube `TokenVersion`, cierra sesiones y concesiones de agentes, audita `user.email-change.completed` (antes/después) y avisa a la dirección anterior. Bloqueado (403) para cuentas solo-Google (`identity.email_change.google_managed`), propietario o de arranque (`.reserved`: `BootstrapAdminTask` la busca por correo) y sin correo (`.unavailable`). La retención borra los tokens 7 días tras vencer.
- Zona horaria de la persona: `AppUser.TimeZoneId` (nulo = predeterminada). Se carga en la misma consulta que valida la sesión y `ICurrentUser.TimeZoneId` la entrega a otros módulos (hoy el Asistente); `ICurrentUser.DisplayName` también sale de esa consulta, así un cambio de nombre se ve de inmediato aunque el token aún lleve el viejo.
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

## Pendientes explícitos

Validado en PostgreSQL real (46/46): sesiones y refresh concurrentes, jerarquía de privilegios, CSRF, Google con el handler directo, migraciones desde base vacía, errores, logs y sembrador de QA; Google real se verificó a mano. Confirmar siempre que el sembrador de QA (`TESTING_SEED_ENABLED`) no esté activo en ningún entorno compartido. El resto de pruebas diferidas está en `docs/PROGRESS.md` §5.
