# Brisa — frontend

Código `brisa` · ruta `/brisa` · acceso `brisa.access` (escribir pide además `brisa.items.manage`). Backend: `src/Modules/Brisa/MODULE.md`. Producto: `docs/modules/BRISA.md`.

## Mapa
`manifest.ts` · `strings.ts` (todos los textos y la paleta de tarjetas) · `api/` (`schemas.ts` zod, `keys.ts`, `queries.ts`, `mutations.ts`) · `domain/` (puro: `dates.ts`, `calendar.ts`) · `state/` (hoy, día enfocado, arrastre, identidad, errores, contexto) · `components/` · `pages/` (una por ruta; solo componen `BrisaFrame` y su vista). Pruebas: `web/tests/components/brisa-dates.test.ts` y `brisa-settings.test.tsx`.

## Rutas
| Ruta | Vista |
|---|---|
| `/brisa` | `WeekView`: carrusel de `DayColumn` y `TaskCard` |
| `/brisa/mes` | `MonthView` |
| `/brisa/vencidas` · `fechas-limite` | `OverdueView` · `DeadlinesView` sobre `TaskList` |
| `/brisa/importar` | `ImportView`: archivo, arrastrado o pegado; vista previa, confirmar y revertir |
| `/brisa/configuracion` | `SettingsView`: zona vigente (solo lectura, con enlace a Mi cuenta), tema y tamaño de texto |

## Reglas
- Solo se importa de `@/core/*`; Tailwind en el JSX, sin CSS propio. El servidor autoriza.
- **Fechas:** `domain/dates.ts` es el espejo de `TaskRules`; con él la medianoche (`useToday`) reubica todo sin recargar. El editor muestra el día efectivo pero envía el `scheduledDate` guardado salvo que la persona lo cambie.
- **`BrisaFrame`** carga datos y estados, y aloja cabecera, editor, búsqueda, «Nueva tarea» (flotante bajo 768 px) y `UndoBar`; las vistas leen `useBrisa()`.
- **Densidad** (`components/styles.ts`): controles de 36 px con ratón y 44 px táctiles; los diálogos reciben `densityClass`.
- **Teléfono (`max-md:`):** la Semana dibuja su cabecera (`ownPhoneHeader`); tarjetas y filas se abren tocándolas (enlace estirado) y marcan con `DoneMark`; sin lápiz ni botones con texto.
- **Semana:** centrar el día enfocado mueve solo el carrusel. El contenedor es `relative`: sin eso los textos ocultos ensanchan la página.
- **Identidad:** `usePageIdentity` pone título («<sección> · Brisa», nunca el texto de una tarea), logo y `data-module="brisa"` en `body` para que la paleta (`module-themes.css`, zona compartida) llegue a los diálogos.
- **Zona:** la fija el servidor (`GET /api/brisa/settings`: la de Mi cuenta, o su respaldo) y Brisa no la edita; `SettingsView` la muestra con un enlace a `routes.account` de `@/core/routes`. `useSettings` se pide de nuevo al montar porque pudo cambiar en Mi cuenta.
- **Navegador:** solo se guarda el día enfocado (`localStorage`). El menú usa rutas relativas.
- **Errores:** los códigos `brisa.*` traen su mensaje en tuteo; red e inesperados usan `strings.errors`.
