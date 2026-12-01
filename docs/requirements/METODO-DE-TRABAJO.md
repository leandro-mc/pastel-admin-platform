# Método de investigación y prototipos

Se lee antes de investigar o prototipar. La versión completa, con registros y lecciones por app, está en `archive/modulos`.

## 1. Papeles que se asumen
Persona usuaria experta de cada actor (¿me sirve con prisa, sin señal o desconfiando?) · responsable de producto (qué no hacer y en qué orden) · diseño de interacción (¿se entiende en 3 segundos?) · revisión adversarial (¿cómo falla o se abusa?) · confianza y datos (qué sale, a quién, con qué base) · QA y accesibilidad.

## 2. Ciclo
1. Escribir lo pedido y los supuestos.
2. Mirar la evidencia real: capturas, código, documentos.
3. Investigar con fuentes; cada hallazgo lleva fuente, confianza (A/B/C) y **la decisión que provoca**. Lo no verificable dice «verificar».
4. Decidir con alternativas descartadas y riesgos.
5. Prototipar con datos ficticios, por rol, en claro y oscuro, en escritorio y teléfono, con estados vacío, error y sin permiso.
6. **Revisión visual del propietario**: las pruebas automáticas no ven el aspecto.

Las «entrevistas» sin personas reales son **hipótesis**; se acompañan de una guía para hacerlas de verdad.

## 3. Criterios de diseño
- Regla dura: sin morado ni iconografía de IA (`AGENTS.md` §7). Evitar lo genérico es criterio, no trámite.
- Un diseño real por dispositivo; no estirar el de teléfono en escritorio.
- Lo que no corresponde a un rol no se muestra; lo que no se puede editar lo dice.
- Teclado, foco visible, objetivos táctiles de 44 px, el estado nunca solo con color; español de Costa Rica.

## 4. Antes de entregar
Prototipo y documentos coherentes · lo no verificado marcado · sin secretos · antes de rediseñar, comparar función por función con el original.
