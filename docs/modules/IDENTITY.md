# Identity — alcance de producto

Identity administra el acceso transversal a Pastel y la configuración de plataforma; no es una subaplicación de negocio ni sustituye los permisos de cada módulo.

## Roles de plataforma

- **Owner/Superuser:** rol de sistema reservado; tiene acceso global y los privilegios que los módulos reservan al propietario (`PermissionGrantPolicy`; ver `docs/SECURITY.md`). Su concesión normal la controla Bootstrap; las APIs de administración no permiten asignarlo o retirarlo.
- **Administrator:** administración general, con permisos de plataforma `dashboard.view`, `settings.*`, acceso a Workspace y el modo desarrollador (`platform.developer.mode`, vista previa por rol; ver `docs/SECURITY.md`). No se le conceden automáticamente permisos exclusivos del Owner ni permisos de negocio.
- **Member:** rol base sugerido para acceso mínimo al panel; permisos efectivos se evalúan en el servidor. Las apps pueden tener sus propios roles de membresía cuando su contrato esté implementado.

Bootstrap usa `BOOTSTRAP_ADMIN_EMAIL` y `BOOTSTRAP_ADMIN_PASSWORD`; por diseño la cuenta inicial recibe Administrator y Owner/Superuser y exige cambiar la contraseña en el primer acceso. La contraseña de bootstrap se establece al crear la cuenta: reiniciar el servicio o cambiar la variable no sustituye la contraseña de una cuenta que ya existe. Las operaciones privilegiadas quedan registradas por separado de los logs técnicos.

## Autorregistro y recuperación local

El endpoint de autorregistro crea usuarios de rol **Member**, no administradores. En el perfil Compose de desarrollo local, el autorregistro está habilitado por defecto; puede desactivarse con `AUTH_LOCAL_SELF_REGISTRATION_ENABLED=false` en `.env`. La configuración general de la aplicación lo mantiene desactivado salvo que el entorno lo habilite explícitamente; no habilite el autorregistro público en un entorno compartido sin decidirlo expresamente.

La plantilla local activa `TESTING_SEED_ENABLED=true` y proporciona las cuentas sintéticas `test.owner@pastel.local`, `test.admin@pastel.local` y `test.member@pastel.local`, solo para Development/Testing. Si la contraseña del administrador de bootstrap dejó de coincidir, use una de estas cuentas de prueba local para recuperar el acceso y restablecerla desde Administración de usuarios. No borre el volumen de PostgreSQL para resolver un problema de credenciales.

## Sesión y proveedores

Login local opcional y Google OAuth/OIDC opcional (código + PKCE); Google requiere credenciales y redirect URI configurados. Pastel emite sus propias cookies `HttpOnly`, protege las escrituras con CSRF, rota refresh tokens y almacena solo su hash. El frontend consume `/api/auth/options` para mostrar opciones de acceso.

## Mi cuenta (autoservicio)

Cualquier persona con sesión cambia sus propios datos sin intermediarios, en `/cuenta`: **nombre para mostrar** y **zona horaria** (define su «hoy»; la usa el Asistente; vacía = `America/Costa_Rica`). Lo administrativo (roles, estado, permisos, bloqueo) no se edita aquí y un intento de enviarlo se rechaza. Cada cambio queda en la auditoría con los campos que cambiaron. El **correo** es sensible (identificador de ingreso y destino de la recuperación): se cambia pidiendo la contraseña actual y confirmando un enlace que llega a la dirección nueva, con la sesión de la misma cuenta; al confirmar se cierran todas las sesiones y la dirección anterior recibe un aviso. Solo existe si hay proveedor de correo. Las cuentas que ingresan solo con Google (su correo es el de Google), la del propietario y la de arranque no lo cambian aquí: lo pide a administración. No hay teléfono ni foto: la plataforma no los usa y no se piden datos sin uso. El tamaño del texto y el tema son preferencias del dispositivo (`core/preferences`), no de la cuenta.

## Agentes de IA

Una persona con acceso a una aplicación (hoy Huella) puede conectarle asistentes de IA mediante su servidor MCP: aprueba cada agente, elige qué puede hacer (leer, crear y editar, eliminar; este último apagado por defecto), ve su actividad y lo revoca cuando quiera. El agente actúa solo en nombre de quien lo autorizó y nunca con más permisos que ella. Pantallas `/agentes` y `/agentes/autorizar`; reglas en `docs/SECURITY.md`.

## Panel y Seguridad de Workspace

Quien administra ve en `/configuracion` un **Panel** con el estado real de la plataforma (personas, cuentas con privilegios, sesiones activas, intentos de ingreso fallidos, agentes de IA, postura de seguridad, eventos recientes y salud del sistema) y en **Seguridad** las herramientas para actuar: cerrar una sesión o todas las de una persona, bloquear y desbloquear cuentas, exigir el cambio de contraseña, revocar conexiones de agentes y revisar la postura (verificaciones calculadas con los datos reales, cada una con su gravedad y la acción recomendada). La **Auditoría** filtra por categoría y gravedad, oculta por defecto las renovaciones automáticas de sesión, muestra la retención y exporta a CSV (máximo 5.000 eventos, sin IP ni detalles). Permisos nuevos: `settings.overview.read`, `settings.security.read` y `settings.security.manage` (los reciben Administrator y Owner). No hay datos inventados: lo que la plataforma no registra (dispositivo de cada sesión, MFA, uso del Asistente) no se muestra. Detalle técnico: `src/Modules/Identity/MODULE.md`.

## Respaldos y almacenamiento

Solo el Owner/Superuser (permisos `platform.backups.*` y `platform.storage.read`) ve en Workspace dos pantallas: **Respaldos**, donde elige cada cuánto se respalda la base (6, 12, 24 horas o semanal), la hora preferida y cuántos días se conservan, pide un respaldo adicional (se hace en el siguiente ciclo del flujo, que corre cada 5 horas, con un retraso máximo declarado) y ve el historial y la salud; y **Almacenamiento**, de solo lectura, con el uso de la base frente a un límite configurable (0,5 GiB por defecto), el reparto por esquema y tabla, el crecimiento y una proyección con alertas al 80 % y 90 %. Pastel no guarda ningún token de GitHub; todo cambio y toda consulta quedan auditados.

## Fixtures de QA locales

Cuentas, contraseñas y protección: `docs/TESTING.md` §5 y `docs/SECURITY.md`, «Cuentas de prueba locales».

## Fuera de alcance o pendiente

No están implementadas la confirmación del correo al registrarse ni MFA. La recuperación de contraseña por correo existe solo cuando hay un proveedor de correo configurado (`docs/SECURITY.md`). La administración específica de membresías por aplicación, Cosecha y las funciones del perfil público de Huella siguen pendientes. La existencia de páginas o contratos de documentación no implica validación de seguridad/UX; Build/QA debe probar endpoints, permisos, migraciones y escenarios de seguridad.
