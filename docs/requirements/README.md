# Requerimientos y prototipos · Ágora · Cosecha · Brisa · Balance (v3)

> Levantamiento hecho sobre `refactor/modular-foundation` en una rama propia (`research/requirements-and-prototypes`); **no se escribió en ninguna rama existente**. Se ignoraron a propósito las paletas y restricciones del repositorio (autorizado por el propietario). Los datos, personas y organizaciones de los prototipos son **ficticios**; las «entrevistas» son **simuladas** (cada documento trae su guía para hacerlas de verdad).

> **v3 (2026-11-09):** se suman **Brisa** y **Balance**, migradas desde las ramas `docs/brisa-inventory` y `docs/balance-inventory` al mismo formato. Brisa **conserva el prototipo que el propietario aprobó**; Balance tiene un **rediseño nuevo** con investigación propia. Cómo se fusiona todo a `dev`: `PLAN-DE-FUSION-A-DEV.md` (archivado) (preparado, **no ejecutado**).

## Empiece por aquí
1. [`METODO-DE-TRABAJO.md`](METODO-DE-TRABAJO.md) — el mecanismo que se consulta en cada iteración (papeles, ciclo, entrevistas, lista anti-diseño-genérico, lista de cierre, lecciones).
2. [`DECISIONES-Y-HALLAZGOS.md`](DECISIONES-Y-HALLAZGOS.md) — decisiones (v1 y v2), funcionalidades nuevas, estado de lo pendiente y **limitaciones**.

## Una carpeta por app
| App | Requerimientos e investigación | Prototipo (abrir `index.html`) |
|---|---|---|
| **Ágora** | [`REQUERIMIENTOS-AGORA.md`](agora/REQUERIMIENTOS-AGORA.md) · [`INVESTIGACION-AGORA.md`](agora/INVESTIGACION-AGORA.md) · [`ROLES-Y-PERMISOS.md`](agora/ROLES-Y-PERMISOS.md) | [`agora/prototype/`](agora/prototype/index.html) — 8 roles, escucha ciudadana, revisión, curaduría, bandeja, administración |
| **Cosecha** | [`REQUERIMIENTOS-COSECHA.md`](cosecha/REQUERIMIENTOS-COSECHA.md) · [`INVESTIGACION-COSECHA.md`](cosecha/INVESTIGACION-COSECHA.md) · [`MODELO-DE-PAGO.md`](cosecha/MODELO-DE-PAGO.md) · [`POLITICA-DE-RECLAMOS.md`](cosecha/POLITICA-DE-RECLAMOS.md) | [`cosecha/prototype/`](cosecha/prototype/index.html) — app única, 9 roles |
| **Brisa** | [`REQUERIMIENTOS-BRISA.md`](brisa/REQUERIMIENTOS-BRISA.md) · [`INVESTIGACION-BRISA.md`](brisa/INVESTIGACION-BRISA.md) · [`INVENTARIO-BRISA.md`](brisa/INVENTARIO-BRISA.md) (app Android actual + decisiones del propietario, §13 prevalece) | [`brisa/prototype/`](brisa/prototype/index.html) — el carrusel aprobado + 5 situaciones, reloj simulado y tema Auto/Claro/Oscuro |
| **Balance** | [`REQUERIMIENTOS-BALANCE.md`](balance/REQUERIMIENTOS-BALANCE.md) · [`INVESTIGACION-BALANCE.md`](balance/INVESTIGACION-BALANCE.md) · [`ROLES-Y-PERMISOS.md`](balance/ROLES-Y-PERMISOS.md) · [`INVENTARIO-BALANCE.md`](balance/INVENTARIO-BALANCE.md) (SaldApp + decisiones D1–D9) | [`balance/prototype/`](balance/prototype/index.html) — diseño nuevo, 6 roles, motor de dinero probado con los casos dorados |
| **Guías de uso (Cosecha)** | [`cosecha/manuales/`](cosecha/manuales/README.md) — una por rol; `python3 build_manuals.py` genera el HTML con pantallas reales | `cosecha/manuales/html/index.html` |

Investigación y fuentes: [`research/`](research/FUENTES.md) (notas por app con confianza A/B/C y la decisión que provoca cada hallazgo).

## Cómo ver los prototipos
HTML/CSS/JS sin compilar: doble clic en `index.html`. **Arriba hay una barra amarilla «Solo desarrollo»**: elija el **rol** (la vista cambia: navegación, datos y acciones) y el **tema** (Auto/Claro/Oscuro). Parámetros de URL para capturas: `?role=acopio&view=recepcion&theme=dark&dev=0`. Las fuentes vienen de Google Fonts (con respaldo); en producción irían autoalojadas. **Pruébelos también en el teléfono.**

## Verificaciones ejecutables (opcionales; no son requisito de entrega)
`cd docs/requirements/prototype-tests && npm install && npm test`: interfaz y lógica de los prototipos por rol (jsdom), reparto
de Cosecha, dinero de Balance, fechas de Brisa, contraste de paletas, reglas duras de diseño y guías de Cosecha. No cubren la
apariencia real en dispositivos y no se amplían sin decisión del propietario (`docs/TESTING.md`).

Huella ya es estable: su investigación y prototipos están en la rama `archive/modulos`.

## Qué NO está hecho (a propósito)
No se tocó el código de la aplicación ni la base de datos; no hay backend, IA real, envío de correos ni WhatsApp. Esto es la **especificación y la validación funcional/visual** previas a implementar.
