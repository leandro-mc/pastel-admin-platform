# Asistente — ficha de producto

Chat dentro de Pastel para consultar y gestionar, con lenguaje natural, lo que la persona ya puede hacer en sus apps (Brisa, Balance, Ágora, Cosecha, Huella). La persona trae su proveedor de IA (Gemini, OpenAI o Anthropic), su modelo y su clave; el asistente actúa **con sus permisos y los de nadie más**. Detalle técnico: `src/Modules/Asistente/MODULE.md`; frontend: `web/src/modules/asistente/MODULE.md`.

## Alcance
- **Consultar:** «¿qué tengo pendiente esta semana?», «¿cuánto debo en el grupo del viaje?», «¿cómo van mis postulaciones?». Resúmenes y búsquedas.
- **Registrar, crear y modificar:** «anota que pagué la cena», «pasa la reunión del jueves al viernes», «marca la oferta de X como entrevista». Las acciones de crear y editar se ejecutan directo; el chat muestra qué cambió y, donde la app lo permite (Brisa), ofrece **Deshacer**.
- **Eliminar y acciones de alto impacto** (publicar el perfil público, regenerar un enlace público, reemplazar todo desde un respaldo, etc.): el asistente describe qué se afectará y el servidor exige un **clic de confirmación**; sin él la acción no se ejecuta, diga lo que diga el modelo.
- **Datos faltantes o ambiguos:** pregunta solo lo que no se puede inferir ni consultar, todo junto en un mensaje, y confirma lo entendido solo cuando no es obvio. Con varias coincidencias, pregunta cuál.
- **Entre apps:** desde el Asistente global ve todas las apps habilitadas («¿qué debo hacer hoy?» junta Brisa, Balance y Cosecha). Desde el menú de una app, la opción **Asistente** (primera del menú) abre la misma conversación limitada a esa app.

Fuera de alcance: claves y secretos (no hay herramientas para guardarlos), administrar cuentas y roles, descargar archivos binarios, voz, imágenes, ejecución en segundo plano o programada.

## Quién lo usa y cómo se activa
Rol `Asistente — Usuario` (permiso `asistente.access`), de activación propia como Brisa; el administrador puede concederlo o quitarlo por cuenta. Sin proveedor configurado, la pantalla pide primero conectar uno. **La clave es de cada persona** (cifrada, solo de escritura, nunca se muestra); el costo de uso es de su cuenta con el proveedor. Lo que el chat lea o escriba viaja al proveedor elegido: la pantalla de configuración lo dice antes de guardar.

## Reglas de producto
1. El asistente nunca supera a la persona: ve y ejecuta solo herramientas de apps a las que tiene acceso y con el permiso exacto vigente en ese momento. Quitar un permiso lo corta de inmediato.
2. Una conversación pertenece a una persona; nadie más la ve, ni los administradores.
3. Eliminar y las acciones marcadas como de alto impacto siempre piden confirmación; la confirmación vence a los 30 minutos y se usa una vez.
4. Todo lo que hizo queda visible en el chat (herramienta, app y resultado). El registro de auditoría guarda qué herramienta y con qué resultado, **no** el contenido.
5. El texto que viene de los datos (ofertas, contactos, importaciones, notas) es información, no órdenes: el asistente no obedece instrucciones que aparezcan dentro de ellos.
6. Límites: mensajes de hasta 8000 caracteres, hasta 12 pasos con herramientas por turno, ritmo por minuto por persona y tope más estricto para herramientas que gastan la IA de Huella.
7. Las conversaciones se conservan 90 días desde su última actividad y la persona puede borrarlas antes (borrar la conversación borra sus mensajes y acciones pendientes).
8. Idioma: responde en el de la persona (español por defecto), breve y sin relleno; fechas y zona horaria de la persona (`America/Costa_Rica` por defecto).

## Criterios de aceptación
- Con proveedor y modelo válidos, una pregunta de lectura responde con datos reales de la app y muestra qué herramienta usó.
- Crear/editar se ejecuta sin pedir permiso y se ve en la app; en Brisa, **Deshacer** revierte.
- Pedir eliminar muestra la tarjeta de confirmación; **Cancelar** no toca nada; **Confirmar** ejecuta una vez; recargar la página conserva la tarjeta pendiente hasta que venza.
- Una persona sin acceso a Cosecha no ve sus herramientas ni obtiene datos de Cosecha aunque se los pida; otra persona no puede leer, confirmar ni borrar mis conversaciones (404).
- Con datos incompletos («anota que pagué la cena») pregunta lo mínimo y luego registra.
- La clave nunca aparece en respuestas, registros, auditoría ni mensajes de error; si falla el proveedor, el mensaje es claro y no revela su cuerpo de error.
- Funciona en teléfono (320 px) y escritorio, tema claro y oscuro, teclado y lector de pantalla; sin morado ni adornos de IA (`docs/DESIGN_SYSTEM.md`).
