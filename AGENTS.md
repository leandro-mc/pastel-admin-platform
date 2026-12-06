# AGENTS.md — Reglas operativas de Pastel

Pastel es un monolito modular (.NET 10 + React 19) con un módulo por aplicación. Lea este archivo completo y, del resto, **solo lo que indica §2**. Es la única guía para agentes: no cree `CLAUDE.md` (Claude Code dejaría de cargar este archivo).

## 0. Etapa actual
**Etapa 1: construir las cinco aplicaciones (Ágora, Brisa, Balance, Cosecha y Huella) funcionales.** Las cinco ya son estables. QA profundo y revisiones visuales son de la Etapa 2 (la declara el propietario) y no bloquean entregas. No se negocian: seguridad del backend, autorización real, aislamiento entre usuarios y módulos, integridad de datos, protección de secretos y las reglas duras de diseño (§7).

## 1. Cómo cargar contexto
- Lea solo la fila de su tarea en §2; nada «por si acaso» ni de otra aplicación.
- Cuando se indica `§N`, lea solo esa sección (`grep -n "^#" archivo` y el rango). Para un dato puntual, busque.
- El código es la fuente de verdad: si un documento discrepa, corrija esa línea.
- No relea lo ya cargado ni lo recién escrito. Commits y documentación, breves.
- No se leen salvo que la tarea los nombre: `docs/requirements/**`, `docs/product/**`, `docs/DECISIONS.md`, el progreso de otras apps y la rama `archive/modulos` (material archivado).

## 2. Qué leer según la tarea
`<M>` = módulo (`HUELLA`, `Huella`), `<m>` = en minúscula.

| Tarea | Leer | Solo si aplica |
|---|---|---|
| Módulo · backend | `src/Modules/<M>/MODULE.md` · `docs/progress/<M>.md` | Alcance, roles o reglas de producto: `docs/modules/<M>.md`. Slice, endpoint o migración nuevos: `docs/ARCHITECTURE.md` §4 §5 §7. Errores o logs: `docs/ERROR_HANDLING_AND_LOGGING.md` §2 |
| Módulo · frontend | `web/src/modules/<m>/MODULE.md` · `docs/progress/<M>.md` | Alcance o reglas de producto: `docs/modules/<M>.md`. Pantalla nueva: `docs/ARCHITECTURE.md` §9.4 y `docs/DESIGN_SYSTEM.md` §1 §4 §6 |
| Módulo · ambas capas | Unión de las dos filas anteriores | Unión de las dos filas anteriores |
| Seguridad, autenticación o permisos | `docs/PROGRESS.md` · `docs/SECURITY.md` · `docs/ARCHITECTURE.md §2` | Errores y eventos: `docs/ERROR_HANDLING_AND_LOGGING.md` §4 |
| Arquitectura o zona compartida de backend (`src/BuildingBlocks`, `src/Host`) | `docs/PROGRESS.md` · `docs/ARCHITECTURE.md §2 §3 §4 §6` | |
| Shell o `web/src/core` | `docs/PROGRESS.md` · `docs/DESIGN_SYSTEM.md §1 §9` · `docs/ARCHITECTURE.md §9.3` | |
| Infraestructura (Docker, nginx, CI, scripts) | `docs/PROGRESS.md` · `docs/OPERATIONS.md` · `docs/GIT_WORKFLOW.md §3` | |
| Investigación o prototipos | `docs/requirements/README.md` · `docs/requirements/METODO-DE-TRABAJO.md` | La carpeta de su app |
| Solo documentación | Los documentos que va a cambiar (§9) | |

En cualquier tarea, solo cuando haga falta: validar → `docs/TESTING.md` §3; escribir una prueba → `docs/TESTING.md` §1; duda de commits o PR que §3 no resuelva → `docs/GIT_WORKFLOW.md` §2.

## 3. Flujo, ramas y commits
- **Pocas ramas.** Los cambios pequeños y sueltos (mejoras, correcciones, ajustes de interfaz o documentación, de una app o de varias) van todos en la rama larga `feat/improvements`, no en una rama por cambio. Se sincroniza con `dev` (`git fetch` y `git merge --ff-only origin/dev`) antes de cada PR y no se borra. Rama propia (`feat/<modulo>-<tema>`, `fix/`, `docs/`, `chore/`, desde `dev`) solo para un trabajo grande o que deba poder revertirse aparte; un agente por rama; sincronice con `git pull --rebase`.
- Nombres de rama en inglés. No se borra ninguna rama sin que el propietario lo pida. Permanentes: `main`, `dev`, `archive/modulos`, `refactor/modular-foundation`, `feat/<modulo>-mvp`, `feat/improvements` y `feat/huella-improvements` (cambios de Huella, sincronizada con `dev` antes de cada PR).
- Un commit = una unidad completa y reversible (código + prueba + documentación). Prohibidos los commits de avance (`wip`, `checkpoint`). Sin validar por commit (§4): lo no verificado se declara en el cuerpo y en el progreso.
- Mensaje: `tipo(ámbito): resumen en imperativo` (≤ 72 caracteres, español) y cuerpo corto con qué, por qué y cómo se verificó. Tipos: `feat`, `fix`, `refactor`, `test`, `docs`, `chore`, `ci`, `style`.
- Entrega por PR hacia `dev`. **Nadie integra en `dev` ni `main`, ni abre o fusiona un PR, sin autorización expresa del propietario**; `main` solo por promoción. No reescriba historia compartida.

## 4. Validación: solo a pedido del propietario
- **Prohibido por defecto:** Prettier, ESLint, build, Vitest, `dotnet format`, `dotnet build`/`test` de la solución, `check-design`, `check-module-boundaries`, `test-*.ps1`, `format-*.ps1`, `docker compose build`/`up` y pruebas de integración. Cuando el propietario lo pida, ejecute solo el alcance mínimo pedido.
- **Permitido sin pedirlo:** compilar el proyecto que está editando (`dotnet build <proyecto>`, `tsc --noEmit`) y probar a mano una función concreta.
- Pruebas (Etapa 1): solo las de seguridad, autorización, aislamiento, integridad, reglas de negocio críticas y secretos; pocas. Se escriben pero no se ejecutan; las existentes se conservan. Lo no ejecutado se marca «por verificar».

## 5. CI y despliegue
CI: nunca por commit, push ni PR abierto; solo al aprobar un PR hacia `dev` (o etiqueta `ci:basico`/`ci:completo`) y a mano. **Un PR hacia `dev` se fusiona solo con el CI básico en verde** (el agente pone `ci:basico` y espera el resultado): así `dev` siempre pasa y `Deploy` no falla en `main`. Despliegue (`Deploy`) y respaldo (`Backup`): los autoriza el propietario; `Deploy` corre al actualizarse `main` y `Backup` a diario. Detalle: `docs/GIT_WORKFLOW.md` §3 y `docs/OPERATIONS.md` §8.

## 6. Roles
**Dev** implementa en su módulo y compila; **Build/QA** compila, corrige, escribe las pruebas esenciales y reporta con evidencia (si no puede ejecutar algo, el propietario corre el comando y devuelve la salida); **Investigación** produce documentos o prototipos sin tocar código de producto.

## 7. Diseño
Reglas duras: **sin morado ni sus derivados** y **sin lo típico del diseño generado por IA** (destellos, robots, varitas, emojis como adorno); las verifica `scripts/check-design.mjs`. **El prototipo aprobado de la app (`docs/requirements/<app>/prototype`) es la referencia visual obligatoria** de su cuerpo (paleta, jerarquía y composición) y prevalece sobre lo ya implementado: léalo al hacer su frontend. En una app estable está archivado y manda lo implementado (identidad en su ficha). Sin prototipo, no invente paletas. Las reglas de diseño de un módulo prevalecen sobre las generales, sin relajar las duras ni el shell (`docs/DESIGN_SYSTEM.md` §9).

## 8. Arquitectura, seguridad y zonas compartidas
- Módulo = un proyecto .NET con su esquema y migraciones; sin claves foráneas ni joins entre esquemas; `web/src/modules/<m>` solo importa de `@/core/*` (`docs/ARCHITECTURE.md` §2).
- Autorización siempre en el backend, denegar por defecto. Jamás secretos, tokens ni `.env` en el repositorio, logs o commits. El modo desarrollador es solo visual: los módulos no importan `@/core/devmode`.
- **Zonas compartidas** (requieren autorización expresa en la tarea; si no, propóngalo en el PR): `src/BuildingBlocks/**`, `src/Host/**`, `src/Modules/Identity/**`, `web/src/core/**`, `web/src/app/**`, `compose*.yaml`, `deploy/**`, `.github/**`, `.claude/**`, `Directory.*.props`, `global.json`, dependencias y lockfiles, `AGENTS.md`, `docs/PROGRESS.md`, `docs/ARCHITECTURE.md`, `docs/SECURITY.md`, `docs/DESIGN_SYSTEM.md`.

## 9. Documentación: una fuente por tipo de información
| Información | Única fuente |
|---|---|
| Reglas de proceso y qué leer | `AGENTS.md` |
| Estado general y pendientes transversales | `docs/PROGRESS.md` |
| Estado de una app | `docs/progress/<M>.md` (`PLATAFORMA.md`: Identity, shell, infraestructura) |
| Producto, roles y criterios de aceptación | `docs/modules/<M>.md` |
| Cómo está implementado (mapa, invariantes, errores) | `src/Modules/<M>/MODULE.md` y `web/src/modules/<m>/MODULE.md` |
| Arquitectura, seguridad, errores, diseño, operación, pruebas, Git y CI | Su documento en `docs/` |
| El porqué de las decisiones | `docs/DECISIONS.md` |

- Cambie **solo** lo que su unidad vuelve falso o incompleto, en el mismo commit. No copie reglas de otro documento: enlácelas.
- `MODULE.md` no repite el código: nada de listas de migraciones, narración de cambios ni detalles que se leen en la clase; una línea por endpoint o regla. Orientativo: ficha y `MODULE.md` ≤ 120 líneas.
- El progreso es el **estado actual**, no un diario (≤ 40 líneas); la historia está en git.
- **Al estabilizar un módulo:** guarde investigación, prototipos y copias previas en la rama `archive/modulos` (su `README.md` dice cómo), condense sus documentos y quite lo archivado.
- Si cambia §2, mida con `node scripts/context-budget.mjs`.

## 10. Entrega
Informe qué hizo, qué ejecutó y su resultado real, qué queda sin verificar y qué decisión necesita. Comandos: `docs/TESTING.md` §3.
