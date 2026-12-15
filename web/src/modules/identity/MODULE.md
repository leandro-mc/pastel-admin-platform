# Identity — ficha técnica frontend

Estado: **implementación completa; validada en lo esencial** (Vitest, guardas y verificación manual de Google; ver `docs/progress/PLATAFORMA.md`). La validación completa en navegador es de la Etapa 2.

- Código de manifiesto: `identity`; archivo: `web/src/modules/identity/manifest.ts`.
- Dependencias permitidas: solo `@/core/*`. No importar otra subapp ni el shell desde sus páginas.
- Contratos HTTP y validación: `api/queries.ts`, `api/mutations.ts`, `api/schemas.ts`; errores traducidos en `errors.ts` y `strings.ts`.
- El frontend solo adapta navegación según permisos; nunca sustituye la autorización backend.

## Rutas actuales

- `/ingresar`: ingreso/registro según `GET /api/auth/options`, contraseña o Google si está configurado. Tiene su propio control de tamaño del texto (`TextSizeControl`) y una escala menor (`AUTH_TEXT_SCALE`: 80/90/100/110 %, «Normal» = 90 %, vía `useTextScale` de `core/preferences`) y botones en verde (`.auth-page` en `auth.css`); la preferencia es la misma, al salir vuelve la escala de la app. Está compacta para caber sin desplazar (llave junto al título, apps en una fila, `auth-reference.css` al final) y, si hay que desplazar, la historia de la izquierda y la barra superior (marca, tamaño del texto y tema) quedan fijas y solo se mueve el formulario (`position: sticky` en `.auth-story` y `.auth-topbar`, desde 681 px; por eso `.auth-page` usa `overflow: clip` y no `hidden`). El registro pide confirmar la contraseña (solo en el cliente).
- **Marco de acceso** (`components/AuthFrame.tsx`, `core/design/components/auth*.css`): la marca es el icono propio (`public/pastel-icono-128.png`). En teléfono (≤ 680 px) la historia deja de ser un bloque (`display: contents`) y el orden visual es titular (`auth-story-head`), formulario y, debajo, frase y tres datos (`auth-story-body`); el orden del DOM y del foco no cambia.
- `/olvide-contrasena` y `/restablecer-contrasena` (públicas, sin sesión): recuperación por correo. El ingreso muestra «¿Olvidó su contraseña?» solo si `options.passwordReset`. La primera pide el correo y responde siempre «si existe una cuenta…» (nunca revela si existe); la segunda toma el enlace del fragmento de la URL, lo quita de la barra al cargar y fija la contraseña nueva (confirmación solo en el cliente); un enlace ausente, vencido o usado muestra un único aviso con salida a pedir otro. No inicia sesión: al terminar vuelve a `/ingresar`. Comparten con `/ingresar` el marco `components/AuthFrame.tsx`. Reglas: `docs/SECURITY.md`.
- `/cuenta`: resumen (solo lectura: roles, estado, alta), formulario de «Datos personales» (nombre) y «Preferencias» (zona horaria; `components/ProfileForm.tsx`, `GET/PUT /api/auth/account*`) y, aparte por ser sensible, «Correo electrónico» (`components/EmailChangeForm.tsx`). Solo viajan `displayName` y `timeZoneId`: roles, estado y permisos no se editan aquí. Validación en vivo con las reglas del servidor (2–100 caracteres, sin control ni marcas bidi); error de campo del servidor bajo el campo; 409 recarga los datos vigentes; guardar llama a `auth.reload()` para que el shell muestre el nombre nuevo.
- Cambio de correo: pide correo nuevo y contraseña actual (`POST /api/auth/account/email`); responde igual exista o no la dirección («si puede usarse, le enviamos un enlace»). Si `emailChange.available` es falso muestra el motivo (`mail_unavailable`, `google`, `reserved`) y remite a administración. `/cuenta/correo#<enlace>` (`pages/ConfirmEmailPage.tsx`, con sesión): lee el enlace del fragmento, lo quita de la barra y exige pulsar «Confirmar»; el servidor cierra todas las sesiones y se vuelve a `/ingresar`; enlace ausente, vencido, usado o de otra cuenta muestra un único aviso.
- `/cuenta/contrasena`: cambio de contraseña. Al guardar se cierra la sesión y el ingreso nunca devuelve a esa pantalla (`isSafeReturnUrl`); el formulario lleva el correo como campo de usuario oculto para que el gestor de contraseñas ofrezca actualizarla.
- `/terminos` (pública, `bare`): términos de uso y tratamiento de datos, un solo documento (`terms.ts`; al cambiar lo que Pastel hace con los datos, actualice el texto y su fecha). El registro con contraseña exige una casilla que lo enlaza (solo en el cliente; no se guarda la aceptación) y el pie del ingreso lo enlaza también.
- `/agentes` y `/agentes/autorizar` (con sesión; carpeta `agents/`): conectar y administrar agentes de IA (dirección del servidor con botón de copiar, permisos, actividad, revocar) y la pantalla de aprobación que abre el asistente. El nombre del cliente se muestra como no verificado junto al sitio de retorno, «Eliminar» nunca viene marcado y `safeRedirect` es una segunda barrera antes de salir de Pastel; la autorización es del servidor (`docs/SECURITY.md`). El ingreso conserva la solicitud completa en `returnUrl` (`agentes` es primer segmento conocido, también en `ReturnUrl.cs`).
- `/configuracion`: resumen de Workspace; requiere `platform.workspace.access`.
- `/configuracion/usuarios`, `/configuracion/roles`, `/configuracion/modulos`, `/configuracion/auditoria`.
- `/configuracion/accesos/usuario/:userId` y `/configuracion/accesos/rol/:roleId`.

## Límites

- Workspace general administra solo alcance de plataforma; no gestiona membresías de aplicaciones ni concede permisos reservados a Owner.
- No existe aún la gestión propia de membresías de Cosecha; Huella no tiene editor/endpoint real del perfil público; Ágora no dispone todavía del feed de contenido real.
- Pruebas de frontend: Vitest, Testing Library y axe (cliente API, diálogos, login) y un smoke de Playwright; los recorridos completos en navegador están diferidos (`docs/PROGRESS.md`).

La validación completa en navegador con usuarios Owner, Administrator y Member, ambas apariencias, móvil y escritorio, queda diferida (`docs/PROGRESS.md`).
