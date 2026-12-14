# Asistente — estado

**Etapa:** implementado y integrado en la rama `feat/asistente`; sin PR hacia `dev` (lo autoriza el propietario). Producto: `docs/modules/ASISTENTE.md`; contrato técnico: `src/Modules/Asistente/MODULE.md`; web: `web/src/modules/asistente/MODULE.md`.

| Parte | Estado |
|---|---|
| Módulo, datos (esquema `asistente`, migración inicial), claves cifradas por persona, ajustes, conversaciones | hecho |
| Motor del chat: bucle de herramientas, flujo SSE, `assistant_load_app`, recorte, límites, consumo, auditoría sin contenido | hecho |
| Confirmaciones impuestas por el servidor (eliminar y alto impacto), deshacer | hecho |
| Catálogo en proceso de las herramientas de MCP (`IAssistantToolCatalog` en `Pastel.Agents`) | hecho; 243 herramientas visibles y 14 ocultas |
| Proveedores: Gemini, OpenAI y Anthropic con herramientas y flujo | hecho contra respuestas grabadas |
| Revisión de las cinco apps: alto impacto, ocultas, deshacer (Brisa) y guía en español | hecho |
| Web: chat global y por app (primer ítem del menú), ajustes, confirmación, deshacer | hecho |
| Borde: nginx sin búfer para el SSE y Worker transparente | hecho; probado con servidores falsos |

**Verificado:** compilación sin advertencias; pruebas del módulo (169), de `Pastel.Agents` (88), de arquitectura (9), de integración del Asistente y de agentes (102, incluida una prueba de humo con el catálogo real de Brisa y un proveedor guionizado) y de frontend (276); chequeos de diseño y fronteras de módulos.

**Por verificar:** conexión real con cada proveedor (hace falta una clave; los formatos de Gemini, OpenAI y Anthropic se escribieron sin acceso a sus APIs); streaming a través de Cloudflare y Render desplegado; herramientas de Balance, Ágora, Cosecha y Huella ejecutadas una a una por el chat (solo Brisa se probó de punta a punta); lectores de pantalla; peso real en tokens de Cosecha (≈ 17 000 con 106 herramientas, se carga por app).

**Pendiente de decisión:** abrir el PR `feat/asistente` → `dev`; clave de IA por persona (hoy) o compartida; marcar como alto impacto los `save_*` que reemplazan listas completas (Huella y ajustes de Cosecha).
