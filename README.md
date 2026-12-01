# Archivo de módulos de Pastel

Rama huérfana: **no se fusiona** con ninguna otra. Guarda la investigación, los prototipos y la documentación inicial de lo ya
estable, con sus rutas originales. Los agentes no la leen salvo pedido expreso del propietario.

Consultar un archivo sin cambiar de rama: `git show archive/modulos:docs/HISTORY.md`.
Recuperarlo en una rama de trabajo: `git checkout archive/modulos -- <ruta>`.

| Bloque | Archivado | Origen | Contenido |
|---|---|---|---|
| Huella | 2026-11-28 | `9dd9db4` | Investigación, requisitos, `cv-spec` y prototipos; ficha, progreso y `MODULE.md` extensos previos a condensarlos |
| Plataforma | 2026-11-28 | `9dd9db4` | Historia (`HISTORY.md`), rediseño del shell (`docs/design`), CCR-1 y CCR-2, plan de fusión a `dev`, revisión de la v1 y el registro de investigación completo |
| Ágora | 2026-11-29 | `00c72e2` | Investigación, requisitos, roles y prototipo; ficha, progreso y `MODULE.md` previos a condensarlos; copia de las notas compartidas con Cosecha |
| Balance | 2026-11-29 | `fa277b1` | Investigación, requisitos, roles, inventario de SaldApp (D1–D9 y casos dorados), prototipos y pruebas; ficha, progreso y `MODULE.md` previos a condensarlos; notas compartidas con Brisa y `contrast.py` completos |
| Brisa | 2026-11-29 | `7ce9c1e` | Investigación, requisitos (BR-01–BR-19), inventario de la app Android (reglas, importación, casos de paridad y §13), prototipo aprobado, su lógica de fechas y pruebas; ficha, progreso y `MODULE.md` previos a condensarlos |
| Cosecha | 2026-11-30 | `65ee68e` | Investigación, requisitos (CO-*), modelo de pago, política de reclamos, manuales por rol y prototipo (base de la próxima iteración); ficha, progreso y `MODULE.md` previos a condensarlos; estado final de las notas y pruebas compartidas en `docs/requirements/_cierre-cosecha/` |

## Archivar otro módulo (cuando sea estable)
Agregue a esta rama un commit con `docs/requirements/<app>`, sus notas y pruebas de prototipo y una copia de su ficha, progreso
y `MODULE.md` antes de condensarlos; sume su fila en la tabla y después quítelos de la rama de trabajo.
