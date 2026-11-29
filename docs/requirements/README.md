# Requerimientos y prototipos · Cosecha

> Levantamiento hecho sobre `refactor/modular-foundation` en una rama propia (`research/requirements-and-prototypes`); **no se escribió en ninguna rama existente**. Se ignoraron a propósito las paletas y restricciones del repositorio (autorizado por el propietario). Los datos, personas y organizaciones de los prototipos son **ficticios**; las «entrevistas» son **simuladas** (cada documento trae su guía para hacerlas de verdad).

## Empiece por aquí
1. [`METODO-DE-TRABAJO.md`](METODO-DE-TRABAJO.md) — el mecanismo que se consulta en cada iteración (papeles, ciclo, entrevistas, lista anti-diseño-genérico, lista de cierre, lecciones).
2. [`DECISIONES-Y-HALLAZGOS.md`](DECISIONES-Y-HALLAZGOS.md) — decisiones (v1 y v2), funcionalidades nuevas, estado de lo pendiente y **limitaciones**.

## La carpeta de la app
| App | Requerimientos e investigación | Prototipo (abrir `index.html`) |
|---|---|---|
| **Cosecha** | [`REQUERIMIENTOS-COSECHA.md`](cosecha/REQUERIMIENTOS-COSECHA.md) · [`INVESTIGACION-COSECHA.md`](cosecha/INVESTIGACION-COSECHA.md) · [`MODELO-DE-PAGO.md`](cosecha/MODELO-DE-PAGO.md) · [`POLITICA-DE-RECLAMOS.md`](cosecha/POLITICA-DE-RECLAMOS.md) | [`cosecha/prototype/`](cosecha/prototype/index.html) — app única, 9 roles |
| **Guías de uso (Cosecha)** | [`cosecha/manuales/`](cosecha/manuales/README.md) — una por rol; `python3 build_manuals.py` genera el HTML con pantallas reales | `cosecha/manuales/html/index.html` |

Investigación y fuentes: [`research/`](research/FUENTES.md) (notas por app con confianza A/B/C y la decisión que provoca cada hallazgo).

## Cómo ver los prototipos
HTML/CSS/JS sin compilar: doble clic en `index.html`. **Arriba hay una barra amarilla «Solo desarrollo»**: elija el **rol** (la vista cambia: navegación, datos y acciones) y el **tema** (Auto/Claro/Oscuro). Parámetros de URL para capturas: `?role=acopio&view=recepcion&theme=dark&dev=0`. Las fuentes vienen de Google Fonts (con respaldo); en producción irían autoalojadas. **Pruébelos también en el teléfono.**

## Verificaciones ejecutables (opcionales; no son requisito de entrega)
`cd docs/requirements/prototype-tests && npm install && npm test`: interfaz y lógica de los prototipos por rol (jsdom), reparto
de Cosecha, contraste de paletas, reglas duras de diseño y guías de Cosecha. No cubren la
apariencia real en dispositivos y no se amplían sin decisión del propietario (`docs/TESTING.md`).

Huella, Ágora, Balance y Brisa ya son estables: su investigación y prototipos están en la rama `archive/modulos`.

## Qué NO está hecho (a propósito)
No se tocó el código de la aplicación ni la base de datos; no hay backend, IA real, envío de correos ni WhatsApp. Esto es la **especificación y la validación funcional/visual** previas a implementar.
