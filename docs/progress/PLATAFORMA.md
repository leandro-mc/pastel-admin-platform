# Progreso — Plataforma (Identity, shell e infraestructura)

Estado actual (no es un diario: se reemplaza lo obsoleto). Última actualización: 2026-11-29.

## Estado
- **Identity:** completo — correo y contraseña, Google, sesión con refresh rotado y ventana de gracia, limitación de intentos, roles y permisos con jerarquía de privilegios, bloqueo y restablecimiento, auditoría, catálogo de módulos, cuenta de arranque, sembrador de QA y validación de configuración en producción. Detalle: `src/Modules/Identity/MODULE.md`.
- **Shell y frontend base:** router por módulo, cliente API (un solo refresco ante varios 401), páginas de cuenta y Configuración, sistema de componentes, modo desarrollador («Ver como») y guardas de diseño.
- **Paleta base «Acero y limón seco»** (2026-12-05, `feat/identity-improvements`; rellenos en petróleo `#2b6b82` con tonos suaves; texto e íconos en el verde original (`--accent-strong`)): `core/design/tokens.css` (claro y oscuro) para Workspace, ingreso y registro; cada módulo la redefine en `module-themes.css`. El ingreso/registro tiene control de tamaño del texto y su «Normal» es el 90 %. Compila y se vio en navegador (claro/oscuro, escritorio/móvil); sin ESLint, Prettier ni guardas.
- **Barra de ubicación y «volver»** (2026-12-05, `feat/shell-breadcrumbs`): migas clicables derivadas de la URL (`crumb` de cada ruta; `useCrumbLabel` para nombres reales), comunes a las cinco apps. Franja delgada al inicio del contenido, no fija; en el teléfono la flecha va en la barra superior. «Volver» no sale de la app ni regresa a otra sección: el recorrido se reinicia al cambiar de app y con los clics del menú; subir por las migas reemplaza la entrada; las pestañas usan `replace`. Se quitaron los «Volver a…» de las páginas. Compila y se probó en navegador (claro/oscuro, escritorio, tableta y teléfono: recorrido, cambio de app, cuenta, sin rebotes); pruebas del shell escritas y sin ejecutar; sin ESLint, Prettier ni guardas.
- **Iconos de las apps** (2026-12-05, `feat/app-icons`): un icono propio por app (Ágora, Brisa, Balance, Cosecha y Huella). El glifo de 24 px es el `icon` del manifiesto (`components/<App>Icon.ts`) y `assets/<app>-logo.svg` es la pestaña del navegador y el encabezado público de Cosecha. Quedan fuera los PNG, las variantes oscura, maskable y sin esquinas, y el generador del paquete (sin PWA ni `public/` que los use). Compila y se vio en navegador; sin ESLint, Prettier ni guardas.
- **Producción gratuita** (2026-12-06, `chore/deploy-prep`; por estrenar): Cloudflare (web y borde con `/api` en el mismo dominio) + Render Free (API en imagen de GHCR) + Neon Free, `Deploy` al actualizar `main` y `Backup` diario cifrado (`docs/OPERATIONS.md` §8). La API acepta `/api` solo con el secreto del borde (`EdgeProxy.cs`) y la limpieza de gracia de Identity ya no consulta cada 30 s, para que Neon duerma. Compila; se probó a mano el borde con la API real y el Worker (`node --test`). **Por verificar:** primer despliegue real, restauración de un respaldo, arranque en frío, `_headers` en Cloudflare, tiempo de `ai-run` (150 s), pruebas nuevas de C# sin ejecutar, ESLint y Prettier.
- **Infraestructura:** Docker Compose, nginx con cabeceras de seguridad sin duplicados, compilación por subconjunto (`PASTEL_MODULES`), CI por aprobación o etiqueta, scripts de validación en Docker y hook de pre-commit.
- **Accesos por aplicación** (2026-11-29): permisos de toda cuenta, activación propia (también al registrarse) y «Accesos» de cada app; el fragmento de una invitación sobrevive al ingreso. Compila y se probó a mano.

## Última validación
- 2026-11-29, `feat/accesos-por-app`: HTTP con PostgreSQL (`test-database`) 73/73; unitarias de Identity, Ágora, Huella y documentos, y arquitectura, en verde. Frontend: Vitest 82/82 y `tsc`; sin ESLint, Prettier ni guardas.
- 2026-11-15, sobre `feat/huella-mvp` (contiene `dev` sin cambios en Identity): `test-backend.ps1` completo (Identity 51/51, arquitectura 6/6), `test-database.ps1` 58/58 (incluye `DeveloperModeTests` y la regresión de `CatalogSyncTask`), `test-frontend.ps1` completo y `docker compose up --build` sano sobre una base ya existente. Esto cierra lo que había quedado «sin validar» del rediseño del shell y de la revisión de identificadores.
- Google real se verificó a mano en la Fase 0.

## Por verificar o pendiente
- **Decisión S7** (`alsoActiveOn` y `group` en el manifiesto): sin ratificar.
- **Accesibilidad de `core/ui`:** foco visible bajo 3:1 en tema claro (1,55:1 y 2,4:1) y `--muted` como texto a 4,44:1.
- `CatalogSyncTask` conserva la limpieza del rol heredado «Huella — Propietario»; puede borrarse cuando se confirme que ninguna base lo tiene.
- Sin lector de pantalla real, dispositivos físicos ni otros navegadores (Etapa 2).
