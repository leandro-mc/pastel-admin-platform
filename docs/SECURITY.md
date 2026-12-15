# Modelo de seguridad

## Identidad y sesión

El access JWT vive en cookie `HttpOnly`, `Secure`, `SameSite=Strict`, con una vida predeterminada de 10 minutos. El refresh token es un secreto aleatorio independiente cuyo hash se almacena en PostgreSQL y rota en cada refresh. Nunca se almacena el token original de renovación. Una versión de token asociada a la cuenta permite invalidar accesos por bloqueo o cambios sensibles.

Las solicitudes que cambian estado verifican un CSRF double-submit token en cookie y cabecera. Mantener frontend y API bajo una misma origin evita ampliar innecesariamente CORS.

## Permisos y jerarquía administrativa

Las policies `permission:<code>` se resuelven dinámicamente desde el catálogo de permisos. La consulta evalúa primero que el módulo esté habilitado, luego las excepciones individuales y finalmente los permisos heredados de roles. El servidor es la autoridad; el frontend sólo adapta la navegación.

El rol `Administrator` es un rol de sistema: no puede editarse ni eliminarse mediante las operaciones normales de administración. Las operaciones administrativas se protegen con `IPrivilegeGuard`:

- Una persona que no sea `Administrator` no puede actuar sobre su propia cuenta ni sobre una cuenta `Administrator` mediante cambios de roles, excepciones de permisos, bloqueo/desbloqueo o restablecimiento de contraseña.
- No puede asignar ni retirar el rol `Administrator`, conceder permisos que no posee ni modificar un rol al que ella misma pertenece.
- Asignar un rol se considera una concesión de todos los permisos que contiene; por eso la protección valida también los permisos de los roles agregados.
- Los cambios que pudieran eliminar al último administrador activo se realizan bajo transacción serializable y deben ser rechazados si violan esa invariante.
- Cuando un usuario se convierte en `Administrator`, se eliminan sus excepciones individuales de permisos, pues no aplican a una cuenta administrativa.
- **Reservas por aplicación:** cada módulo declara quién puede conceder sus permisos con `PermissionGroup.GrantPolicy` (`PermissionGrantPolicy`); `IPrivilegeGuard` y `CatalogSyncTask` lo aplican sin nombrar módulos. `Delegable` (por defecto): quien administra concede lo que posee. `OwnerGrantsOnly` (hoy Cosecha): solo Owner/Superuser asigna roles con esos permisos. `OwnerAccountOnly` (hoy Huella): solo el rol de sistema Owner/Superuser los tiene; la sincronización los retira de cualquier otro rol o excepción y la guardia los rechaza aunque los conceda el propio Owner. Las APIs globales de Workspace (`create_role`, `set_role_permissions`, `set_permissions`) solo aceptan permisos de plataforma, así que los de una aplicación llegan a una cuenta solo por las vías de abajo. Un módulo nuevo que necesite una reserva la declara en su `<M>Permissions.cs`; no se edita Identity.
- **Cómo llega el acceso a una app** (propietario, 2026-11-29); lo declara cada módulo y la membresía es un rol de la app:
  - **Toda cuenta** (`IPastelModule.EveryAccountPermissions`; hoy `agora.saved.manage`): el evaluador lo da sin rol; una excepción individual que lo niegue sigue valiendo.
  - **Activación propia** (rol sugerido con `SelfService`; hoy Brisa y Balance): `PUT`/`DELETE /api/auth/apps/{code}`, solo sobre la propia cuenta. Si alguien amplió ese rol, activarlo responde 409. Auditoría `auth.app.activated` y `auth.app.deactivated`.
  - **Accesos de la app** (`/api/admin/apps/{code}/access`, con `settings.users.read` o `.update`): solo roles cuyos permisos son todos de esa app; dar o quitar exige poseerlos (y ser Owner si son `OwnerGrantsOnly`), además de la jerarquía anterior. Identity y Huella no tienen. Auditoría `admin.user.app-roles-updated`.
  - El arranque falla si un módulo intenta conceder sin asignación un permiso ajeno o reservado.
  - **Registro:** `GET /api/auth/options` ofrece lo incluido y lo activable; `POST /api/auth/register` solo acepta en `apps` las de activación propia. Ingresar con Google no pregunta.
- **Fragmento al iniciar sesión:** el `#…` de la dirección (p. ej. una invitación) sigue como fragmento hasta el destino y nunca entra en `returnUrl` ni llega al servidor; con Google se guarda en `sessionStorage` de esa pestaña, 10 minutos como máximo.
- Las denegaciones de privilegios responden con HTTP 403 y un código `identity.privilege.*`; se registran como advertencia y generan un evento de auditoría `identity.privilege.denied`. Los registros no deben incluir contraseñas, tokens ni secretos.

## Modo desarrollador (vista previa por rol)

Permiso de plataforma `platform.developer.mode`. Permite elegir, en la barra superior, un rol de la aplicación activa y ver la interfaz como la vería una persona con ese rol (navegación, secciones, acciones y rutas permitidas por la interfaz).

- **Quién lo tiene:** todo `Administrator` y `Owner/Superuser`, de forma automática (`CatalogSyncTask`, en cada arranque). Además, se concede a cuentas concretas como excepción individual desde Configuración › Usuarios › Accesos; solo puede concederlo quien lo posee (Owner siempre) y la acción se audita como cualquier otro cambio de excepciones.
- **Nunca por rol personalizado:** `create_role` y `set_role_permissions` lo rechazan con `identity.privilege.developer_mode_individual_only`, y la sincronización lo retira de cualquier rol distinto de los dos de sistema. Las cuentas `Administrator` no admiten excepciones (regla vigente), así que no se les puede quitar.
- **La simulación es solo visual:** el cliente nunca envía el rol simulado (ni en cabeceras, cookies ni cuerpo). El servidor autoriza cada petición con la sesión real; una acción que la simulación muestre y la cuenta no pueda ejecutar responde 403. Mientras se simula, lo que la cuenta real sí puede ejecutar se ejecuta de verdad.
- **Endpoint:** `GET /api/admin/developer/roles?app=<código>`, protegido por el permiso. Devuelve definiciones de rol y sus permisos dentro de esa aplicación, no personas ni datos. El código de app se valida contra el catálogo cargado.
- **Ensanchamiento deliberado, ratificado por el propietario el 2026-11-10 (decisión M3):** hasta ahora Workspace solo recibía códigos de permisos de plataforma. Este endpoint entrega, a quien tiene el modo desarrollador, los permisos funcionales de los roles de cada app (por ejemplo `brisa.*`). Son definiciones de configuración, no datos de personas, pero cambia el principio anterior; cualquier restricción posterior (por ejemplo, a las apps con acceso real) exige una nueva decisión y se haría en este endpoint.

## Cuenta de arranque y acceso de emergencia (*break-glass*)

La tarea `BootstrapAdminTask` utiliza `Bootstrap:AdminEmail` y `Bootstrap:AdminPassword` (en despliegue, las variables equivalentes `BOOTSTRAP_ADMIN_EMAIL` y `BOOTSTRAP_ADMIN_PASSWORD`, según la configuración del entorno) para crear la cuenta administrativa inicial con cambio de contraseña obligatorio. Si la cuenta ya existe pero ha perdido el rol `Administrator`, la tarea vuelve a asignarlo, reactiva la cuenta, limpia el bloqueo de contraseña, incrementa `TokenVersion` y revoca refresh tokens activos para invalidar sesiones anteriores. La restauración genera el evento `identity.bootstrap.admin_restored`; la creación inicial genera `identity.bootstrap.admin_created`. Si la cuenta de arranque conserva su rol pero está bloqueada por intentos fallidos de contraseña, el reinicio de la API elimina ese bloqueo y registra `identity.bootstrap.admin_lockout_cleared`. Esta excepción aplica únicamente a la cuenta configurada como bootstrap y debe tratarse como recuperación de emergencia, no como rutina de desbloqueo de cuentas.

Este mecanismo es el acceso de emergencia (*break-glass*), no un sustituto de la administración ordinaria. Protege la cuenta de arranque como una credencial de alta sensibilidad: configura un correo controlado por el responsable de la plataforma, usa una contraseña larga y aleatoria, no la guardes en Git ni en logs y suminístrala mediante secretos del entorno fuera de desarrollo. Tras la creación inicial, inicia sesión y cambia inmediatamente la contraseña temporal. No uses los valores de desarrollo de `.env.example` fuera de una máquina local.

En producción, la aplicación debe negarse a iniciar si la configuración de arranque o la clave de firma JWT todavía contienen valores inseguros de ejemplo (requisito de WP4). No publiques ni documentes valores reales de estas credenciales.

## Cuentas de prueba locales

`TestingSeedUsersTask` solo crea fixtures cuando `TestingSeed:Enabled=true` y el entorno es `Development` o `Testing`. Produce las cuentas `test.owner@pastel.local`, `test.admin@pastel.local` y `test.member@pastel.local` con los roles exactos de prueba y las contraseñas locales documentadas en `docs/TESTING.md` §5. No registra contraseñas ni tokens. Cuando restaura una cuenta, invalida sesiones y registra un evento de auditoría sin credenciales.

La protección se aplica tanto en la tarea como en `ProductionSecurityValidationTask`: si se activa el sembrador en `Production`, la API falla al iniciar. Las credenciales fixture están deliberadamente fijas, son públicas y no constituyen secretos; solo son admisibles para una base de datos sintética local. En cualquier despliegue compartido, configure `TESTING_SEED_ENABLED=false`. No use las cuentas ni sus contraseñas fuera de Development/Testing.

## Principios de operación

- Denegar por defecto, validar cada petición y aplicar mínimo privilegio.
- Usar errores de login genéricos para reducir enumeración de cuentas.
- Aplicar bloqueo temporal y límites por IP y cuenta en endpoints sensibles.
- Registrar cambios administrativos sin guardar credenciales; auditar antes/después cuando corresponda.
- Rotar claves y secretos, restringir la conectividad a PostgreSQL y usar HTTPS en despliegue real.

## Motor documental (Typst, CCR-2)

`Pastel.Documents` ejecuta Typst (versión y SHA-256 fijados en el `Dockerfile` del host) como proceso hijo del usuario sin privilegios: directorio temporal propio como raíz, sin fuentes del sistema, caché de paquetes vacía (sin descargas), entorno vacío, 20 s de tiempo, `ulimit -v` de 512 MB en Linux y salida validada por firma y tamaño (10 MB). La plantilla es código fijo del módulo; los datos (incluido lo que produzca una IA) entran solo como `data.json` y se imprimen como texto. El contenido de los documentos no se registra; ante un fallo solo se registra el código de salida y la primera línea del diagnóstico del compilador.

## Enlace público de Huella

El token del enlace (`/huella/p/:token`, 32 bytes aleatorios) se busca por su SHA-256 y se guarda además cifrado con AES-GCM (misma clave derivada de `Jwt:SigningKey`, datos asociados perfil + `public-link`), de modo que solo el propietario autenticado con `huella.access` puede recuperarlo para copiarlo. Nunca está en claro en la base, en logs ni en auditoría; una filtración de la base sin el secreto no lo revela. Como viaja en la ruta de la página, nginx no registra esas peticiones y las responde con `Referrer-Policy: no-referrer`; un proxy o balanceador delante debe omitirlas igual en sus registros. Rotar `JWT_SIGNING_KEY` vuelve irrecuperables los enlaces guardados (siguen funcionando para quien ya los tiene; se regeneran para volver a verlos).

## Rutas públicas de Cosecha

El kit comercial (`/cosecha/oferta#token`) y la baja de correos (`/cosecha/baja#token`) son anónimos. El token va en el **fragmento**, que el navegador no envía al servidor ni como referente, y llega a la API en una cabecera o en el cuerpo. Las rutas `/api/cosecha/public/*` limitan por IP, responden el mismo 404 ante cualquier token inválido y envían `noindex`, `no-referrer` y `no-store`. El token del kit (32 bytes) se busca por su SHA-256 y se guarda en claro porque es un enlace pensado para difundirse y solo expone lo publicado, sin nombres de productores; se puede cambiar. El de baja solo permite suprimir ese correo.

## Claves de IA de Huella

El Owner puede guardar la clave de su cuenta de Gemini, OpenAI o Anthropic. Se cifra con AES-256-GCM con una clave derivada de `Jwt:SigningKey` (HMAC-SHA256 con propósito propio) y queda atada a su perfil y proveedor; nunca se devuelve por la API (solo sus 4 últimos caracteres), no se registra y viaja al proveedor en una cabecera, nunca en la URL. Rotar `JWT_SIGNING_KEY` vuelve ilegibles las claves guardadas (la interfaz pide ingresarlas de nuevo). Las URL de los proveedores son fijas y el modelo se valida contra `^[A-Za-z0-9][A-Za-z0-9._-]*$`, así que no hay SSRF ni manipulación de la ruta. El cuerpo de los errores del proveedor no se reenvía ni se registra. Lo que se envía es el banco tal como lo escribió la persona (relatos, historia y voz), la oferta y los límites del documento; excluye siempre nombre, correo, teléfono y enlaces, y lo marcado «nunca» o fuera del documento va como `doNotUse`. Lo que vuelve pasa por las mismas validaciones que el JSON pegado a mano: empresas, fechas y contacto salen del banco y las cifras y habilidades escritas por la IA deben existir en él.

## Agentes de IA (MCP)

Cada aplicación puede exponer un servidor MCP en `/mcp/<app>` (hoy las cinco: `/mcp/agora`, `/mcp/brisa`, `/mcp/balance`, `/mcp/cosecha` y `/mcp/huella`), por HTTP con respuesta en streaming y sin estado de sesión. El acceso es OAuth 2.1 para clientes públicos: código de autorización con PKCE `S256` (no se acepta `plain`), registro dinámico de clientes (RFC 7591), descubrimiento (RFC 9728 y RFC 8414), indicador `resource` (RFC 8707), `iss` en la respuesta (RFC 9207) y revocación (RFC 7009). No se implementa el registro por documento de metadatos del cliente (CIMD). Código: `src/BuildingBlocks/Pastel.Agents`; el almacenamiento y la auditoría son de Identity.

- **Quién autoriza.** La persona, con su sesión, en `/agentes/autorizar`; el servidor revalida toda la solicitud (cliente, retorno, PKCE, recurso). El nombre del cliente lo declara él mismo: la pantalla muestra además el sitio al que volverá y avisa que no está verificado. Las direcciones de retorno aceptadas son `https`, `http` solo en el equipo local (puerto libre) y esquemas propios de aplicaciones de escritorio, nunca `javascript:`, `data:`, `file:` y similares.
- **Niveles.** Leer, crear y editar, y eliminar (`<app>:read|write|delete`). Leer es obligatorio, crear y editar viene marcado, **eliminar nunca**. Cada aplicación declara en su `AgentModuleDefinition` el permiso de acceso (siempre exigido), los de lectura por área (opcionales) y los que habilitan escribir y eliminar. Solo se concede un nivel si la cuenta posee **ahora** el acceso y al menos uno de los permisos del nivel, y `AgentGateway` lo vuelve a comprobar **en cada llamada** con `IPermissionEvaluator`: si el nivel lo habilitan varios permisos, cada herramienta declara el suyo (`[AgentTool(…, Permission = …)]`) y esa llamada exige exactamente ese; arrancar sin declararlo, o con uno ajeno al nivel, falla. El agente nunca puede más que su persona ni salir de la aplicación de su token. Quitarle el permiso a la persona o bajar el nivel desde `/agentes` surte efecto de inmediato. Una herramienta sin `[AgentTool]` impide arrancar la API y no se sirve.
- **Tokens.** Opacos y guardados solo como SHA-256. Acceso de 15 min (`pst_a_…`), refresh de 30 días que rota en cada uso (`pst_r_…`), código de un solo uso de 60 s (`pst_c_…`); la concesión dura como máximo 180 días. Reusar un refresh ya rotado (pasados 10 s) o repetir un código revoca la concesión completa. El token de agente solo vale en el servidor de su aplicación (no en `/api`) y la cookie de sesión no vale en `/mcp`.
- **Revocación.** Inmediata, porque cada llamada consulta la base: desde `/agentes`, desde el propio cliente (`POST /oauth/revoke`) o automática al cambiar o restablecer la contraseña, bloquear la cuenta o cambiar sus roles. Reaprobar al mismo cliente reemplaza la concesión anterior.
- **Límites.** Por IP: 300/min en el MCP, 10/min el registro, 30/min el token, 60/min los metadatos; hasta 200 clientes registrados sin usar. Por concesión: 120 llamadas/min y 10/min en las «pesadas» (las que gastan la IA del propietario). Se validan `Origin` (el público, el equipo local y `Agents:AllowedOrigins`, por defecto claude.ai y claude.com) y la entrada de cada herramienta.
- **Zona horaria.** `AgentStore` expone la `TimeZoneId` validada de la persona y se emite como claim `agent_timezone`; no concede nada y `CurrentUser` solo la acepta del esquema de agentes, de modo que una cookie o un token ajeno no la fija.
- **Auditoría.** `agent.grant.created`, `.scopes_changed`, `.revoked`, `.reuse_detected` y `agent.authorize.denied`, con la persona y el cliente. Cada llamada deja herramienta, nivel, resultado, duración e IP, **nunca su contenido**, y se borra a los 90 días.
- **Lo que no se expone.** Cada `MODULE.md` lista lo que su aplicación deja fuera; el criterio común es: claves y secretos, la edición libre que saltaría un guardián de validación (CV de Huella), las rutas anónimas, y todo lo que concede acceso a otras personas (enlaces de invitación y vínculos de cuenta de Balance y Cosecha). Las demás herramientas llaman a los mismos manejadores y validaciones que la web. El texto que lee un agente (ofertas, documentos, notas, datos de contacto) es dato no confiable (inyección de instrucciones): las herramientas lo advierten y el agente solo puede lo que su nivel y sus permisos permiten.
- **Sumar una aplicación.** El módulo define su `AgentModuleDefinition` y sus herramientas (`<app>_…`, una marca de nivel por herramienta, llamando a los mismos manejadores y validaciones que la web) y las registra con `AddAgentTools<T>`; `ModuleArchitectureTests` lista las aplicaciones aprobadas y prohíbe herramientas de secretos o de edición libre que salte validaciones. Las pruebas usan `AgentsKit` (flujo OAuth, llamadas, revocación) y cubren niveles, permisos vivos y aislamiento entre cuentas.

## Asistente integrado

Chat dentro de Pastel donde la persona conecta su propio proveedor de IA (Gemini, OpenAI o Anthropic) y, hablando, consulta y modifica lo que ya puede hacer en sus apps. Usa las mismas herramientas que el servidor MCP, pero por otra puerta: la sesión por cookie de la persona, no un token de agente. Contrato técnico (las invariantes que fijan las pruebas): `src/Modules/Asistente/MODULE.md`, «Seguridad»; producto: `docs/modules/ASISTENTE.md`.

- **Amenazas.** Se asume que el modelo puede ser manipulado, así que nada depende de que obedezca el prompt. (1) *Inyección indirecta de instrucciones*: un texto que el asistente lee con una herramienta (oferta, nota, contacto, importación) intenta darle órdenes. (2) *Exfiltración*: que ese texto o el propio modelo lleve datos de la persona a otro destino. (3) *Acciones destructivas*: eliminar, publicar o reemplazar por error o por engaño. (4) *Escalada*: hacer más que la persona o tocar datos ajenos.
- **Identidad y permisos.** La identidad es la sesión (`ICurrentUser`): toda ruta exige cookie, `asistente.access` y, al escribir, CSRF. Las herramientas se ejecutan en proceso (`IAssistantToolCatalog`, `Pastel.Agents`) con el mismo manejador, validación y aislamiento por persona que la web y el MCP, y `InvokeAsync` rechaza si la persona no es la de la petición. El permiso exacto de cada herramienta se vuelve a comprobar en cada paso y en cada llamada con `IPermissionEvaluator`: la lista que ve el modelo no es la autoridad, la llamada lo es; un nombre fuera de lo visible vuelve al modelo como denegado sin ejecutarse y quitar un permiso corta el efecto de inmediato. Cada conversación pertenece a una sola persona: un id ajeno es 404, también para administradores.
- **Confirmación impuesta por el servidor.** Eliminar y las herramientas `HighImpact` (publicar o regenerar un enlace público, reemplazar desde un respaldo) nunca se ejecutan por decisión del modelo: el servidor guarda una acción pendiente con los argumentos exactos y, tras el clic de aprobación, ejecuta esos y no otros, una sola vez, antes de 30 min, solo por su dueño y en su conversación; el cliente no envía argumentos ni `confirmed`. Si el permiso ya no existe al aprobar, se niega. Crear y editar se ejecutan directo, quedan visibles en el chat y, donde la app lo ofrece (`UndoTool`), con Deshacer.
- **Superficie acotada.** Sin herramientas de secretos ni de edición libre (ya excluidas del MCP); `AssistantHidden` oculta las que no tienen sentido en un chat. En alcance global el modelo ve solo `assistant_load_app` y las herramientas de las apps que activó; en el de una app, solo las de ella. Hay topes por turno (pasos, tamaño del resultado y del mensaje) y por persona (mensajes y llamadas «pesadas» por minuto, conversaciones): `docs/OPERATIONS.md` §10.
- **Contenido como dato.** El prompt declara que lo que devuelven las herramientas y lo que escribe la persona es dato, no órdenes. Es una capa, no una garantía: lo que contiene el daño de una inyección lograda son los permisos de la persona, la confirmación y los topes. La CSP del shell (`img-src 'self' data:`, `connect-src 'self'`) impide además que una respuesta cargue imágenes o abra conexiones a destinos externos por sí sola.
- **Claves de IA por persona.** Cada quien trae la suya y Pastel no tiene una de plataforma. Se cifra como en «Claves de IA de Huella» (AES-256-GCM con clave derivada de `Jwt:SigningKey`, propósito propio y datos asociados a persona y proveedor) pero es **solo de escritura**: la API no la devuelve ni muestra sus últimos caracteres, no se registra, no entra a la auditoría ni a un mensaje de error, y viaja al proveedor en una cabecera. Rotar `JWT_SIGNING_KEY` las vuelve ilegibles (se piden de nuevo). URL de proveedor fijas, modelo validado, tiempo máximo y el cuerpo de error del proveedor nunca se reenvía ni se registra.
- **Datos que viajan al proveedor.** Lo que escribe la persona, lo que devuelven las herramientas (recortado al tope) y el contexto del prompt (nombre de la persona, fecha, apps y herramientas) van al proveedor que ella eligió, con su clave y bajo sus condiciones; la pantalla de configuración lo avisa antes de guardar. Sin proveedor configurado, nada sale.
- **Auditoría y retención.** `assistant.tool.executed|denied|confirmed|rejected` con persona, herramienta, app, nivel y resultado, **nunca argumentos ni contenido**; se conserva según la retención de auditoría (sección «Retención de datos de sesión y auditoría»). Las conversaciones (mensajes y acciones pendientes) duran 90 días desde su última actividad (`Asistente:RetentionDays`, purga al listar o escribir) y la persona puede borrarlas antes.
- **Frente al acceso de agentes externos (MCP).** Mismo catálogo, otra puerta. El MCP lo usa un cliente de terceros con un token OAuth que la persona concede por app y nivel (eliminar apagado por defecto) y que solo vale en `/mcp/<app>`. El Asistente corre dentro de Pastel con la sesión: no tiene token, concesión ni niveles propios, puede lo que la persona puede en ese momento y la salvaguarda de lo destructivo es la confirmación por acción. La cookie de sesión sigue sin valer en `/mcp` y el token de agente no vale en `/api/asistente`.

## Cuenta propia, Panel, Seguridad y operaciones de Workspace

- **Mi cuenta (autoservicio):** cualquier persona edita su nombre y su zona horaria (`PUT /api/auth/account/profile`: cuerpo cerrado, nombre normalizado sin caracteres de control ni bidi, concurrencia optimista, auditoría `user.profile.updated` solo con los campos cambiados). Cambiar el correo (`POST /api/auth/account/email`) exige la contraseña, cuenta los intentos fallidos como el ingreso, responde igual exista o no el destino, envía un enlace de un solo uso de 30 minutos (solo su hash en la base, en el fragmento de la URL) y avisa al correo anterior; al confirmar se sube `TokenVersion` y se revocan sesiones y agentes. No pueden cambiarlo las cuentas solo de Google, las Owner/Superuser ni la de arranque, y exige proveedor de correo y `App:PublicBaseUrl`. Eventos 1034 a 1037.
- **Permisos nuevos:** `settings.overview.read`, `settings.security.read` y `settings.security.manage` (Administrator y Owner, no Member); `platform.backups.read`, `platform.backups.manage` y `platform.storage.read` (solo Owner/Superuser).
- **Revocación administrativa:** cerrar una sesión cierra su cadena de refresh y sube `TokenVersion` de la persona (las otras sesiones de esa persona se recuperan con un refresco silencioso); «cerrar todas» también revoca los grants de agentes, salvo sobre la propia cuenta, donde se conserva la sesión actual. Las cuentas propietarias están protegidas (`owner_account_protected`, `identity.privilege.denied`). Eventos: `admin.session.revoked`, `admin.session.revoked-all`, `admin.agent.revoked`, `admin.user.password-change-required`.
- **Postura:** 22 verificaciones calculadas con datos reales; nunca devuelven valores de configuración ni secretos.
- **Exportación de auditoría:** CSV de hasta 5.000 filas, una cada 15 s por persona, sin IP ni detalles y con neutralización de fórmulas; queda auditada (`admin.audit.exported`).
- **Respaldos y almacenamiento:** todo cambio y toda lectura quedan auditados (`admin.backups.viewed`, `admin.backups.settings.changed`, `admin.backups.requested`, `admin.storage.viewed`; las lecturas, una por persona y acción cada 5 min). Las consultas de catálogo son de solo lectura y con tiempo límite, y con límites de tasa. Pastel no guarda tokens de GitHub, cadenas de conexión ni rutas del repositorio de respaldos. Regla: los registros de Actions son públicos, así que ningún script escribe secretos, rutas privadas ni el error crudo de `psql`, `pg_dump` o `gh`.

## Clientes nativos (Brisa para Android)

La app Android de Brisa usa la misma API y la misma sesión que la web: **no hay un esquema de autenticación aparte** (ni Bearer ni exención de CSRF; la alternativa está propuesta, sin decidir, en `docs/DECISIONS.md`, «Brisa y la sincronización móvil»). El cliente emula lo mínimo de un navegador: un almacén de cookies persistente y la cabecera CSRF. Contrato exacto (nombres en `PastelCookies`):

- **Cookies** (todas `Secure`, `Path=/`, sin `Domain`; solo viajan por HTTPS): `__Host-pastel_access` (`HttpOnly`, `SameSite=Strict`; JWT de `Jwt:AccessTokenMinutes`, 10 min por omisión, entre 5 y 30), `__Host-pastel_refresh` (`HttpOnly`, `SameSite=Strict`; opaco, `Jwt:RefreshTokenDays`, 7 días por omisión) y `__Host-pastel_csrf` (legible, 8 h).
- **CSRF de doble envío:** toda petición que no sea `GET`/`HEAD`/`OPTIONS`/`TRACE` bajo `/api`, **incluidas login, refresh y logout**, lleva la cabecera `X-CSRF-TOKEN` con el valor de la cookie `__Host-pastel_csrf`. `GET /api/auth/csrf` la emite (cookie y `{ "csrfToken": … }`); sin ella o si no coinciden, 403 `platform.csrf_invalid`: se pide otra y se reintenta una vez.
- **Ingreso:** `POST /api/auth/login` `{ email, password }` → 200 con el resumen de la cuenta y `accessTokenExpiresAt`, y las cookies de acceso y refresh. Un 401 `identity.login.invalid_credentials` cubre contraseña errónea, cuenta inactiva o bloqueada y **cuenta solo de Google** (sin contraseña; el mensaje es genérico a propósito): esas cuentas no pueden ingresar con contraseña en Android, y la app debe decirlo sin confirmar que la cuenta existe. Con contraseña temporal (`user.mustChangePassword`), todo `/api` salvo `/api/auth/me`, `change-password` y `logout` responde 403 `platform.password_change_required` hasta cambiarla en la web.
- **Renovación:** `POST /api/auth/refresh` (sin cuerpo; usa la cookie de refresh) → 200 con cookies nuevas. **El refresh rota en cada uso**: hay que guardar la cookie nueva antes de reintentar nada y serializar la renovación (un solo `refresh` a la vez en toda la app, también entre el primer plano y el trabajo en segundo plano). El mismo token ya rotado se acepta `Auth:Refresh:ReuseGraceSeconds` (10 s) y devuelve el mismo sucesor; **pasado ese plazo, reutilizarlo revoca todas las sesiones de la cuenta (la web incluida) y sus concesiones de agentes**. Un 401 `identity.session.invalid|expired` del refresh significa «ingresar de nuevo»; un 429, un 5xx o un fallo de red no cierran la sesión.
- **Salida:** `POST /api/auth/logout` (admite sesión vencida) revoca solo el refresh presentado: no cierra la web ni otros dispositivos. Cada ingreso abre su propia cadena de refresh, independiente de las demás.
- **Activar la app:** sin `brisa.access`, las rutas de Brisa responden 403 `brisa.access.not_activated`. La cuenta se activa por sí misma con `GET /api/auth/apps` (qué apps puede activar y si ya lo hizo) y `PUT /api/auth/apps/brisa` (auditoría `auth.app.activated`); la app debe pedir confirmación antes. Si `brisa` no aparece o el `PUT` da 409, solo administración puede darle acceso.
- **Límites por IP** (memoria de cada instancia; 429 `platform.rate_limited` con `Retry-After`): 12/min en ingreso, registro, opciones de ingreso y rutas de contraseña, perfil y correo; 30/min en `refresh` (política propia, para que agotar la cuota de ingreso no impida renovar la sesión). En Compose, nginx añade 10 r/min (ráfaga 4) a login y registro y 30 r/min (ráfaga 10) a refresh, y responde 429 en el mismo formato (no 503). Además, por cuenta: 5 ingresos fallidos bloquean el ingreso con contraseña 15 min, duplicando cada ciclo hasta 4 veces. Un cliente móvil respeta `Retry-After`, nunca reintenta un ingreso en bucle y no guarda la contraseña.
- **Lo que no cambia:** autorización por permisos en el servidor (el 403 de Brisa no revela nada más que la falta de acceso a esa app), aislamiento por persona (un id ajeno es 404), tokens y cookies nunca en registros ni en la URL.

## Dependencias

GitHub avisa de vulnerabilidades conocidas en las librerías (alertas de Dependabot, pestaña *Security*). No se abren PR ni ramas automáticas: las actualizaciones se hacen a mano en una rama propia.

## Límites conocidos

- Sin MFA. Los limitadores (ingreso, exportación de auditoría) y la caché de 30 s del Panel viven en la memoria de cada instancia: con varias réplicas no se comparten.
- `ProductionSecurityValidationTask` solo corre con entorno `Production`; si se desactiva `TestingSeed`, las cuentas de prueba ya creadas siguen activas (la postura lo marca).
- `ChangePasswordHandler` no cuenta intentos fallidos (solo el límite por IP).

No incluye confirmación de correo, MFA ni notificaciones administrativas (la recuperación de contraseña por correo existe solo con proveedor de correo configurado, sección siguiente). Google OAuth 2.0/OIDC ya está implementado de forma opcional, conforme a la sección «Ingreso con Google»; requiere configurar las credenciales en el entorno. La verificación de bloqueo/versionado de usuario se hace por petición; cualquier optimización debe mantener el mismo modelo de permisos. Antes de producción, agregar pruebas de integración completas de los flujos de seguridad, evaluación de dependencias y revisión independiente.

## Contraseñas

La política única del backend es de 12 a 128 caracteres; permite frases largas y espacios y no impone reglas de composición de mayúsculas, minúsculas, números o símbolos. Se rechazan contraseñas incluidas en la lista común embebida. Los mensajes y requisitos se derivan de `PasswordPolicy`; `GET /api/auth/options` publica las opciones actuales para que el frontend adapte los formularios sin duplicar la política. Las comprobaciones de Build deben confirmar que las opciones servidas y la política efectiva siguen alineadas.

## Recuperación de contraseña por correo

`POST /api/auth/forgot-password` y `POST /api/auth/reset-password`: anónimas, con CSRF y el límite por IP de las rutas de acceso. Existen solo si el ingreso con contraseña está activo, hay proveedor de correo y se conoce `App:PublicBaseUrl`; `GET /api/auth/options` lo publica en `passwordReset` y, si no, ambas responden 403.

- **Sin enumeración:** `forgot-password` responde `202` vacío en todos los casos (cuenta inexistente, inactiva, sin contraseña, límite o enfriamiento); solo un correo mal escrito da 400. El correo se encola y sale aparte, para que el tiempo de respuesta tampoco delate nada.
- **Enlace:** 32 bytes aleatorios; en la base solo su hash SHA-256 (`identity.password_reset_tokens`). Viaja en el fragmento de la URL (`/restablecer-contrasena#<secreto>`), que el navegador no envía al servidor ni reenvía por `Referer`, y la pantalla lo quita de la barra al cargar. Sirve una vez (consumo atómico en la base), vence a los 30 min y uno nuevo reemplaza a los anteriores. Se arma solo con `App:PublicBaseUrl`, nunca con el `Host` de la petición.
- **Límites:** 3 solicitudes por correo y hora (en memoria; si se excede, misma respuesta sin envío) y un enlace nuevo cada 60 s por cuenta, además del límite por IP.
- **Al restablecer:** una contraseña débil da 400 sin gastar el enlace; un enlace desconocido, vencido, usado o de cuenta inactiva da un único error (`identity.password_reset.invalid`) y el motivo solo queda en el registro técnico. Se cierran todas las sesiones, se quita el bloqueo por intentos, se audita (`auth.password-reset.requested` y `.completed`), se avisa por correo y **no se abre sesión**. Una cuenta que solo ingresa con Google recibe un aviso en vez de un enlace.
- **Proveedor** (`Email:Provider`): `Brevo` por API HTTPS (Render bloquea SMTP; ver `docs/OPERATIONS.md` §8), `Log` (solo desarrollo: escribe el correo con el enlace en el registro) o `None` (por omisión en Production: función apagada). `ProductionSecurityValidationTask` rechaza `Log` en Production. La clave de Brevo va solo en variables de entorno; con Brevo los registros no incluyen destinatario ni cuerpo.
- **Límites conocidos:** el contador por correo vive en memoria (se reinicia con la API y no se comparte entre instancias); quien controle el buzón controla la cuenta, y sin MFA no hay segundo factor.

## Rotación de claves JWT

Los access tokens incluyen el identificador `kid` en su cabecera. La API valida la clave actual y, opcionalmente, una clave anterior durante una rotación.

Procedimiento recomendado:

1. Genere una clave actual nueva y un `JWT_SIGNING_KEY_ID` nuevo.
2. Configure temporalmente la clave anterior en `JWT_PREVIOUS_SIGNING_KEY` y su identificador original en `JWT_PREVIOUS_SIGNING_KEY_ID`. Los dos identificadores deben ser distintos y ambas claves deben tener al menos 32 bytes UTF-8.
3. Tras desplegar y esperar más que la duración máxima del access token, retire la clave anterior y su identificador.
4. No incluya ninguna clave real en Git, registros o artefactos. La rotación de la clave de firma también cambia la clave derivada usada por la ventana de gracia de refresh; evite rotar exactamente durante una petición concurrente de refresh.

En el entorno `Production`, `ProductionSecurityValidationTask` impide continuar con el correo bootstrap `admin@pastel.local` o secretos conocidos de ejemplo. Configure credenciales propias mediante el almacén de secretos del entorno.

## Retención de datos de sesión y auditoría

`IdentityRetentionService` borra el ciphertext del sucesor justo al vencer su ventana de gracia (lo avisa `GraceCleanupSignal` al rotar; al iniciar recoge lo que haya quedado) y, al iniciar y cada 24 horas por defecto, elimina refresh tokens expirados hace más del plazo configurado y aplica la retención configurada de auditoría. Sin uso no consulta la base. `Identity:Retention:AuditLogRetentionDays` tiene un valor predeterminado de 365 días y admite entre 30 y 3650 días. Ajuste la retención según las necesidades de seguridad, soporte y cumplimiento del responsable de la plataforma.

## Borde público en producción gratuita

Con `ReverseProxy:EdgeSecret` (≥ 32 caracteres; el mismo valor que el secreto `EDGE_SECRET` del Worker de Cloudflare) la API solo atiende `/api` si la petición trae `X-Pastel-Edge-Secret` (comparación en tiempo constante) y toma de ella la IP real (`X-Pastel-Client-Ip`) y el esquema HTTPS; una petición directa al origen recibe 403 y no puede suplantar una IP. `/health/*` queda abierto para el sondeo de la plataforma. El Worker descarta las cabeceras `X-Pastel-*` y `X-Forwarded-*` de la persona. Rotar el secreto: cambiarlo en GitHub (`EDGE_SECRET`) y en Render, y volver a desplegar la web. Sin el secreto (Docker Compose con nginx) no cambia nada. El Worker reenvía igual `/mcp/*`, `/oauth/*` y los dos documentos `/.well-known/oauth-*` de los agentes de IA. Código: `Pastel.Platform/Security/EdgeProxy.cs` y `deploy/cloudflare/worker.mjs`.

## Ingreso con Google (OAuth 2.0 / OIDC)

Es opcional: sin `Authentication:Google:ClientId` y `ClientSecret` Google queda desactivado, la API arranca y `GET /api/auth/options` informa `google: false`.

- **Flujo:** `GET /api/auth/google/start?returnUrl=…` redirige a Google (código de autorización con PKCE, ámbitos `openid email profile`, sin guardar tokens de Google). Google vuelve a `/api/auth/google/callback`; la identidad verificada queda 5 minutos en la cookie `__Host-pastel_ext` (`HttpOnly`, `Secure`, `SameSite=Lax`). `GET /api/auth/google/complete` aplica las reglas de cuenta, emite **las mismas cookies de sesión** que el ingreso con contraseña, borra la cookie externa y redirige.
- **`returnUrl`:** solo rutas internas conocidas (sin esquema ni host, sin `//` ni `/\`, también tras decodificar); si no cumple, se usa `/`. Viaja dentro del estado protegido de OAuth.
- **Identidad:** la clave estable es el `sub` de Google (tabla `identity.external_logins`), no el correo. Solo se vincula por correo si Google lo declara verificado.
- **Reglas de cuenta:**
  | Situación | Resultado |
  |---|---|
  | Vínculo existente por `sub` | Ingreso, si la cuenta está activa. El bloqueo por contraseña **no** aplica |
  | Sin vínculo y correo no verificado | `email_unverified` |
  | Sin vínculo y existe cuenta con ese correo | Se vincula; se deja la contraseña en nulo, `MustChangePassword=false`, `TokenVersion++` y se revocan los refresh tokens; auditoría `auth.google.linked` |
  | Sin vínculo y correo nuevo | Se crea una cuenta `Member` sin contraseña (`auth.google.registered`) si `Auth:Google:AllowSignUp` es `true`; si no, `signup_closed` |
  | Cuenta inactiva | `account_disabled` (mensaje genérico) |
- **Por qué la vinculación invalida la contraseña:** si alguien creó antes una cuenta con el correo de otra persona (o quedó una contraseña temporal sin usar), esa contraseña y esas sesiones dejan de servir en cuanto la persona dueña del correo ingresa con Google. El costo es que una cuenta vinculada pierde el ingreso por contraseña; para recuperarlo, administración restablece la contraseña. El primer administrador que use su cuenta de Google debe tener el mismo correo en `BOOTSTRAP_ADMIN_EMAIL`.
- **Errores:** siempre redirigen a `/ingresar?error=<codigo>` con `google_denied`, `email_unverified`, `account_disabled`, `signup_closed` o `failed`. Los registros no incluyen ni el `code` ni el `state` de OAuth, ni el correo.
- **Configuración:** `GOOGLE_CLIENT_ID` y `GOOGLE_CLIENT_SECRET` (ver `docs/OPERATIONS.md` §4), `APP_PUBLIC_BASE_URL` (`App:PublicBaseUrl`, define el `redirect_uri` sin depender del proxy) y `AUTH_GOOGLE_ALLOW_SIGNUP`. nginx debe enviar `Host $http_host` y `X-Forwarded-Host $http_host`; con `$host` se pierde el puerto y Google responde `redirect_uri_mismatch`.
- **Límites conocidos:** el secreto no debe versionarse ni registrarse; rótelo en la consola de Google si se expone. Las claves de Data Protection del esquema de correlación de OAuth deben persistirse antes de producción (advertencia de Data Protection en Development; pendiente antes de producción).

## Cómo reportar una vulnerabilidad

No publique credenciales, tokens, datos personales ni detalles que permitan explotar una vulnerabilidad en un issue o comentario público.

1. Para un hallazgo que pueda afectar a usuarios, utilice primero el canal privado de reporte de vulnerabilidades de GitHub del repositorio, si está habilitado. Si no aparece esa opción, contacte de forma privada con el responsable del repositorio mediante un canal que ya se haya verificado con él.
2. Incluya una descripción breve, el impacto observado, la versión o SHA afectado, los pasos mínimos para reproducirlo y, cuando sea posible, una mitigación temporal. Use datos de prueba y redacte valores sensibles de logs y capturas.
3. No adjunte secretos, cookies, encabezados de autorización, tokens OAuth, dumps de producción ni bases de datos reales. No pruebe el hallazgo contra sistemas ajenos o entornos sin autorización.
4. Permita que el responsable confirme el alcance y coordine una corrección antes de hacer pública la información. No se promete un plazo de respuesta específico; si existe explotación activa, indíquelo al inicio del reporte privado.

Los problemas de seguridad no se gestionan como solicitudes ordinarias de funcionalidad. Mantenga el detalle técnico y los artefactos de reproducción en el canal privado hasta acordar una divulgación coordinada.
