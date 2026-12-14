# Asistente — estado

**Etapa:** construcción en la rama `feat/asistente` (ramas de trabajo `feat/asistente-*`). Producto: `docs/modules/ASISTENTE.md`; contrato técnico: `src/Modules/Asistente/MODULE.md`.

| Paquete | Rama | Estado |
|---|---|---|
| Fundación: esqueleto del módulo, contratos en `Pastel.Agents`, fichas | `feat/asistente` | hecho |
| Proveedores (Gemini, OpenAI, Anthropic con herramientas y flujo) | `feat/asistente-providers` | pendiente |
| Puente de herramientas en proceso (`IAssistantToolCatalog`) | `feat/asistente-tool-bridge` | hecho; por integrar |
| Núcleo: datos, endpoints, bucle del agente, confirmaciones | `feat/asistente-core` | pendiente |
| Frontend: módulo web, ruta por app, chat | `feat/asistente-web` | hecho contra el contrato; por verificar con el backend real |
| Revisión de herramientas por app (Brisa, Balance, Ágora) | `feat/asistente-tools-a` | pendiente |
| Revisión de herramientas por app (Cosecha, Huella) | `feat/asistente-tools-b` | pendiente |

**Por verificar:** conexión real con cada proveedor (hace falta una clave); streaming a través de Cloudflare y Render; peso en tokens de las herramientas de Cosecha.
