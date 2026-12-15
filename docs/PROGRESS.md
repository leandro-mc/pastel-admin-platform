# Estado del proyecto (global)

Solo lo transversal. El estado de cada aplicación vive en `docs/progress/<APP>.md`; lo cerrado y archivado, en git y en la rama `archive/modulos`. Se edita únicamente cuando cambia algo que afecta a varias apps (`AGENTS.md` §9). Última actualización: 2026-12-14.

## 1. Etapa
**Etapa 1: las cinco aplicaciones ya son funcionales y estables en `dev`**; la Etapa 2 la declara el propietario. La Fase 0 (base modular, Identity, infraestructura y validación) está cerrada e integrada en `dev` desde el 2026-11-15; `main` recibe las versiones estables por promoción desde `dev` (`v1.2.0`, 2026-12-05). Cada cambio nuevo va en su rama `feat/<modulo>-<tema>` desde `dev`.

## 2. Aplicaciones
| App | Estado | Rama / PR | Progreso |
|---|---|---|---|
| Plataforma (Identity, shell, infraestructura) | Completa y validada en lo esencial | `dev` | `docs/progress/PLATAFORMA.md` |
| Huella | **Estable** (MVP de Etapa 1), en `dev` desde el 2026-11-28 | `dev` | `docs/progress/HUELLA.md` |
| Ágora | **Estable** (MVP de Etapa 1), en `dev` desde el 2026-11-29 | `dev` | `docs/progress/AGORA.md` |
| Brisa | **Estable** (MVP de Etapa 1), en `dev` desde el 2026-11-29 | `dev` | `docs/progress/BRISA.md` |
| Balance | **Estable** (MVP de Etapa 1), en `dev` desde el 2026-11-29 | `dev` | `docs/progress/BALANCE.md` |
| Cosecha | **Estable** (MVP de Etapa 1), en `dev` desde el 2026-11-30 | `dev` | `docs/progress/COSECHA.md` |
| Asistente | **En curso**: chat integrado con la IA de cada persona sobre las herramientas de las cinco apps | `feat/asistente` | `docs/progress/ASISTENTE.md` |

## 3. Pendientes transversales
- **Motor documental** (Typst, `Pastel.Documents`): lo usan Huella y Cosecha; quedan las fuentes autoalojadas de la interfaz y, en Ágora, la tarjeta para compartir.
- **Catálogo persistente de aplicaciones.**
- **Agentes de IA (MCP):** la base compartida (`Pastel.Agents`, aprobación en `/agentes`) está lista y las cinco apps se exponen (`/mcp/<app>`); exponer una nueva es sumar `AddAgentTools` en su módulo (`docs/SECURITY.md`). Pendientes de verificación: `docs/progress/PLATAFORMA.md`.
- **Workspace (administración):** pendientes en `docs/progress/PLATAFORMA.md`: pasar la revisión (commit) al API, persistir las claves de Data Protection, MFA, dispositivo por sesión, resumen de uso del Asistente, limitadores y caché compartidos con varias réplicas, volumen de `auth.refresh.succeeded` y meter el respaldo previo de `Deploy` en el grupo de concurrencia `backup`.
- Decisiones abiertas por app: en el progreso de cada una. Registro de la investigación: rama `archive/modulos`.

## 4. Cómo continuar
Lea `AGENTS.md` y, para su tarea, solo lo que indica su §2.

## 5. Backlog diferido — Etapa 2 (no se trabaja sin decisión del propietario)
Además de las secciones «Diferido a QA — Etapa 2» de cada ficha de `docs/modules/`:
- **Pruebas:** eventos de seguridad con antes/después, `/api/client-errors`, límite de errores de render, expiración de token por tiempo, pantalla de sesión vencida, esperas crecientes y aislamiento de Google en el limitador, recorridos en navegador (navegación, permisos, responsive y temas), regresión frente a `dev` y revisión visual y de contraste.
- **Técnicas:** `SetUserPermissionsHandler` y `CreateRole` en transacción serializable; reintento de EF Core ante conexiones caídas (tras reiniciar la base, la primera petición puede responder 503); nivel `Microsoft.AspNetCore` en Warning también en Development (hoy registraría la URL del callback con `code` y `state`); job de aislamiento por módulo en CI; bundle principal de ~555 kB; importación sin extensión en `vite.config.ts` que avisa Vite.
