# Registro de decisiones

Decisiones vigentes de arquitectura y del propietario, en una línea cada una. El detalle técnico está en los documentos de arquitectura, seguridad y diseño; este registro responde «¿por qué es así?».

## Arquitectura
| Decisión | Resumen y motivo |
|---|---|
| **Monolito modular** | Un host .NET y un módulo por aplicación (proyecto propio, esquema propio), con frontera verificada por pruebas de arquitectura. Permite escindir una app más adelante sin reescribir. |
| **Módulo = un proyecto .NET** | Carpetas internas (`Domain/`, `Features/`, `Persistence/`) en vez de un proyecto por capa: menos proyectos y saltos; un cambio toca una sola carpeta. |
| **Minimal APIs por módulo** | `/api/<modulo>/...` con una carpeta por caso de uso: menos código ceremonial que los controladores. |
| **Descubrimiento automático de módulos** | Atributo de ensamblado y globs de MSBuild: agregar o quitar un módulo no edita archivos compartidos. |
| **Descartado** | Microservicios (operación excesiva), Clean Architecture por módulo (ceremonial para módulos CRUD), Next.js/Remix (sin necesidad de SSR; `docs/ARCHITECTURE.md` §9.1) y capas horizontales (cada cambio tocaba cuatro proyectos). |
| **Esquemas y migraciones por módulo** | Un esquema PostgreSQL y un historial de migraciones por módulo; sin claves foráneas ni joins entre esquemas. Propietario de datos claro y extracción futura posible. |
| **Stack** | .NET 10 / ASP.NET Core, EF Core + Npgsql, React 19 + TypeScript + Vite, React Router 7 (rutas enlazables por módulo), TanStack Query, React Aria Components, React Hook Form + Zod, Tailwind 4; pruebas con Vitest y Playwright. Rutas enlazables en lugar de pantallas en estado local. |
| **Compilación por subconjunto de módulos** | `PASTEL_MODULES` decide qué apps se compilan (API y web); Identity siempre. Imágenes mínimas por despliegue. |
| **Tailwind 4 + CSS gobernado** | Tailwind para utilidades y tokens para el diseño, con CSS de componentes acotado. La migración anterior demostró que prohibir todo CSS empobrecía la interfaz; no es una limitación de Tailwind. |
| **Errores y logs** | Contrato `problem+json` con `code` y `traceId`, logs JSON (Serilog) con correlación y sin datos sensibles. |
| **Ingreso con Google (OIDC)** | Google autentica la identidad; Pastel conserva su propia sesión y autorización. Vincula por correo verificado a una cuenta existente o registra como Member; tokens de Google no se guardan. |
| **Refresh token con ventana de gracia** | La rotación de refresh tokens tolera peticiones concurrentes (varias pestañas) durante 10 s (`Auth:Refresh:ReuseGraceSeconds`) reemitiendo la misma sucesora; fuera de esa ventana un token reutilizado revoca todas las sesiones. |
| **Motor documental compartido (CCR-2)** | `Pastel.Documents` invoca Typst (binario fijado con suma de control) con plantilla fija y datos JSON; fuentes autoalojadas dentro de la imagen. Un solo binario, PDF etiquetado, sin TeX ni navegador sin cabeza. Aplicado el 2026-11-15 con autorización del propietario. |
| **Claves de IA cifradas con clave derivada** | Huella cifra las claves de IA con AES-GCM y una clave derivada de `Jwt:SigningKey` (el mismo patrón de la ventana de gracia de Identity) y no con Data Protection, que en el contenedor de solo lectura usa claves efímeras y perdería las claves en cada reinicio. Rotar el secreto obliga a ingresarlas de nuevo. |
| **Slices verticales** | Casos de uso en `Features/<Caso>/` con endpoints mínimos (sin controladores): cada slice agrupa petición, validación, handler y ruta. |

## Producto y proceso (propietario)
| Fecha | Decisión |
|---|---|
| 2026-10 | **Modelo multiaplicación**: Ágora es la app pública y obligatoria (solo el Owner/Superuser puede decidir no incluirla); Brisa y Balance las activa la persona; Cosecha solo para quienes el Owner/Superuser registre o autorice; Huella es exclusiva del Owner/Superuser. Detalle en `docs/product/PASTEL-PRODUCT-AND-UX.md`. |
| 2026-10 | **Owner/Superuser** es un rol distinto de Administrator: Administrator no hereda privilegios exclusivos del propietario ni puede escalarlos. |
| 2026-11-09 | **Pruebas por etapas**: la Etapa 1 (construir las cinco apps funcionales) exige solo pruebas de seguridad, autorización, aislamiento, integridad de datos, reglas de negocio críticas y secretos, además de compilar y las reglas duras de diseño; E2E, visuales, accesibilidad sistemática, matrices, aislamiento por módulo y QA profundo pasan a la Etapa 2, que empieza con la primera versión funcional. El formato deja de bloquear el pre-commit (solo secretos y rutas prohibidas lo detienen). Se conservan todas las pruebas existentes. |
| 2026-10-24 | **Pruebas esenciales**: solo lo fundamental; lo demás se difiere y se documenta. Los 20 requisitos obligatorios restantes de la Fase 0 pasaron a diferidos. |
| 2026-10-24 | **Voseo permitido** cuando el propietario lo pida; sin prueba ni revisión obligatoria. |
| 2026-10-25 | **Un solo tipo de agente**: commits lógicos por unidad de trabajo (se elimina la cadencia por checkpoints). Reglas en `docs/GIT_WORKFLOW.md`. |
| 2026-10-25 | **CI de GitHub**: nunca por commit; solo al aprobar un PR hacia `dev` y solo lo básico, salvo indicación expresa. |
| 2026-10-25 | **Diseño**: se eliminan las restricciones de paleta e identidad por subapp (en investigación); se mantienen las reglas duras (sin morado ni lo habitual del diseño de IA). |
| 2026-10-25 | **Historia de `refactor/modular-foundation`**: unificada en unidades lógicas con el mismo contenido final; el estado previo queda en la rama de respaldo. |
| 2026-10-25 | **`check-design` solo con reglas duras**: se retiran la exigencia de colores solo mediante tokens y la restricción de `@apply`; sigue verificando morado e iconos o emojis de IA. La identidad visual de cada app se define con la investigación. |
| 2026-11-16 | **Huella · IA desde el banco en crudo**: el banco es material sin pulir y la IA redacta cada CV y el perfil; nada se copia tal cual. Un CV se pide en **una sola solicitud** (oferta + banco completo; la IA elige y redacta dentro del presupuesto de la página) porque ve todo junto, reparte mejor el espacio, falla menos y con una IA externa son un prompt de ida y una respuesta de vuelta; elegir primero y redactar después queda solo para bancos que no quepan en el contexto. El **idioma se elige en cada generación** (es, en o ambos), no hay idioma global. El perfil público tiene contenido propio en español (editable) e inglés (reescrito por IA al editar), con máximo por sección. |
| 2026-11-16 | **Huella · CV, carta e historial**: la unidad de trabajo es la **oferta** (con su estado, seguimiento y documentos), no la lista de versiones. Crear CV pasa a pestañas con barra de contexto y la carta de presentación se genera en la misma pantalla con su propio prompt (no se mezcla con el CV); «Postulaciones» pasa a **Historial** con estados, día de seguimiento y qué documentos se enviaron. Marcar un documento como enviado actualiza la oferta (postulada, seguimiento a 7 días). Las listas del estudio se buscan, filtran y paginan de 5 en 5. |
| 2026-11-28 | **Al estabilizar un módulo se archiva y condensa su documentación**: investigación, prototipos y copias previas van a la rama huérfana `archive/modulos`; la guía de trabajo queda corta para no gastar contexto en cada cambio. Se desactivan en el proyecto los conectores de claude.ai y la lectura de generados y `.env` (`.claude/settings.json`). |
| 2026-11-28 | **El prototipo aprobado manda en lo visual** (paleta, jerarquía y composición del cuerpo de cada app); en una app estable manda lo implementado. Ágora se implementó con componentes genéricos porque las reglas decían que la identidad no estaba definida y que no se leyeran los prototipos. Ágora admite además reproducir YouTube sin cookies (`frame-src` en nginx). |

## Shell compartido y modo desarrollador
Propuestas del rediseño del shell (2026-11-10; investigación en la rama `archive/modulos`). **El propietario ratificó íntegramente, sin modificaciones ni aclaraciones, S1–S6 y M1–M4 el 2026-11-10**; son definitivas y los agentes no deben pedir confirmación de nuevo. **S7 no estaba incluida en esa ratificación: sigue como propuesta sin ratificar** (el código la implementa y se puede revertir por separado). Cualquier cambio posterior a una decisión ratificada exige una nueva decisión del propietario.

| ID | Decisión | Motivo y alcance | Estado |
|---|---|---|---|
| S1 | **Un solo control de app** en la sidebar (en móvil, en la barra superior) sustituye al selector con icono de actualizar y a la tarjeta de la app activa. Conserva ubicación, nombre, identidad y descripción; en Workspace dice «Pastel Workspace» | Eran dos controles para un concepto y el icono sugería «recargar». Modifica el punto 6 de `PASTEL-PRODUCT-AND-UX.md` §3 | **Ratificada** 2026-11-10 |
| S2 | **Pie conservado**, reducido a una línea y sin el enlace decorativo «Hecho para crecer» | El propietario pidió no retirar el pie; el enlace duplicaba la marca | **Ratificada** 2026-11-10 |
| S3 | **Tema y tamaño de texto** pasan al menú de cuenta (menú «Preferencias» sin sesión); **Ayuda** sigue visible | Se fijan una vez; para visitas sin sesión (Ágora) el control no se pierde | **Ratificada** 2026-11-10 |
| S4 | **«Mi cuenta» sale de la navegación de la app**; sigue en el menú de cuenta | Duplicaba el menú y mezclaba navegación global con la de la app | **Ratificada** 2026-11-10 |
| S5 | **Móvil**: control de app en la barra superior y **barra inferior visible con etiqueta** (≤ 5 destinos; con más, 4 y «Más»; sin barra con menos de 2) | La navegación oculta empeora la tarea (NN/g) y la barra anterior ocultaba 3 de 4 destinos a 390 px | **Ratificada** 2026-11-10 |
| S6 | **Se retiran** la tarjeta «Su espacio, protegido», el pie «Fase 0» con indicador, los subtítulos fijos de los ítems y la frase «Su espacio de trabajo» | No respondían una pregunta de la persona o mostraban un dato no consultado | **Ratificada** 2026-11-10 |
| S7 | **Contrato del manifiesto**: `alsoActiveOn` y `group` (opcionales) | El shell dejó de comparar rutas de Identity; las pantallas de detalle se declaran en el manifiesto | Propuesta, sin ratificar |
| M1 | **Modo desarrollador = permiso de plataforma** `platform.developer.mode`: automático para `Administrator` y `Owner/Superuser`, asignable a cuentas concretas, **nunca por rol personalizado** | Reutiliza la fuente única de permisos, la auditoría y el esquema (sin migración). Detalle en `SECURITY.md` | **Ratificada** 2026-11-10 |
| M2 | **La vista previa es solo visual**: sin intersección con los permisos reales (anularía el propósito) y sin bloquear escrituras; el cliente no envía el rol y el servidor autoriza con la sesión real | Los datos de la API siguen siendo los de la cuenta real. Bloquear escrituras queda como opción futura | **Ratificada** 2026-11-10 |
| M3 | **Ensanchamiento deliberado**: `GET /api/admin/developer/roles` entrega a quien tiene el modo los permisos funcionales de los roles de cada app (definiciones, no datos) | Cambia el principio «Workspace solo recibe permisos de plataforma». Si el propietario lo prefiere, se restringe en ese endpoint | **Ratificada** 2026-11-10 |
| M4 | Ningún módulo importa `@/core/devmode` (regla en `check-module-boundaries`) | Transversal, sin dependencias entre módulos | **Ratificada** 2026-11-10 |
| S8 | **El botón de plegar la sidebar va arriba**, junto a la marca (plegada, justo debajo de ella), no abajo | Indicación del propietario tras usar el shell. Sustituye la ubicación inferior de la propuesta inicial | **Vigente** 2026-11-10 (indicada por el propietario) |
| S9 | **Tema y tamaño de texto como controles de icono**: botón único luna/sol y fila de cuatro «A» con la elegida marcada y nombre emergente; sin listas de texto. Siguen en el panel de cuenta (S3) | Indicación del propietario; coherente con el interruptor del inicio de sesión | **Vigente** 2026-11-10 (indicada por el propietario) |
| S10 | **Cierre de sesión destacado**: último elemento del panel de cuenta, separado y de ancho completo, con icono y texto | Indicación del propietario, siguiendo las convenciones de interfaz | **Vigente** 2026-11-10 (indicada por el propietario) |

Hallazgos que se entregan sin decisión tomada: foco visible de `core/ui` bajo 3:1 (1,55:1 y 2,4:1 en tema claro) y `--muted` como texto a 4,44:1.
