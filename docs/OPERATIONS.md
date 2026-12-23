# Operación local, módulos y Google

## 1. Docker Compose
`compose.yaml` es la base y `compose.override.yaml` añade el PostgreSQL de desarrollo (puerto publicado solo en `127.0.0.1`, volumen `postgres_data`). Compose carga ambos desde la raíz.
```powershell
docker compose ps
docker compose logs --tail 150 api web db
docker compose up -d --build          # reconstruir y levantar
docker compose exec db psql -U pastel -d pastel
docker compose down                   # detiene sin borrar la base
```
**`docker compose down -v` borra los datos locales**: no es el primer paso de un diagnóstico (revise `ps` y `logs` antes). pgAdmin: host `localhost`, puerto `POSTGRES_PORT`, base/usuario/contraseña del `.env`.

**PostgreSQL externo** (sin el servicio `db`): `docker compose -f compose.yaml up -d --build` con `POSTGRES_HOST`, `POSTGRES_PORT`, `POSTGRES_DB`, `POSTGRES_USER` y `POSTGRES_PASSWORD` apuntando a una base accesible. `POSTGRES_HOST=db` solo vale con el override activo.

**Variables de sesión de PowerShell**: tienen precedencia sobre `.env`; después de usar una (`$env:X = …`) restáurela o elimínela (`Remove-Item Env:X`).

## 2. Cuenta de arranque y cuentas QA
- La primera ejecución crea o restaura la cuenta de `BOOTSTRAP_ADMIN_EMAIL`/`BOOTSTRAP_ADMIN_PASSWORD` con los roles Administrator y Owner/Superuser; el primer ingreso exige cambiar la contraseña. En producción los secretos vienen del gestor de secretos de su entorno y el arranque rechaza credenciales de ejemplo.
- Cuentas QA locales (solo `Development`/`Testing`, `TESTING_SEED_ENABLED=true`): ver `docs/TESTING.md` §5. El arranque en `Production` con el sembrador activo falla a propósito.

## 3. Módulos por subconjunto (`PASTEL_MODULES`)
`*` incluye todos; una lista (`brisa,balance`) incluye solo esas apps; Identity siempre se compila. Es una decisión de **empaquetado**, no un control de autorización: los módulos incluidos aplican autorización backend con denegación por defecto.
```powershell
$env:PASTEL_MODULES = "brisa,balance"
docker compose build api web
docker compose up -d api web
$env:PASTEL_MODULES = "*"      # volver al valor habitual
```
- Excluir una app oculta sus endpoints y páginas, pero **no** elimina sus tablas ni migra datos.
- En el build del frontend se usan códigos en minúscula; el Dockerfile del backend los normaliza a PascalCase para la propiedad MSBuild (`-p:PastelModules=Brisa;Balance`). No pase una lista en minúscula directo a MSBuild.
- Valide el subconjunto antes de desplegarlo: `.\scripts\qa-phase0-stack.ps1 -ModuleIsolation` construye las imágenes de cada módulo.

## 4. Ingreso con Google (una vez, en la consola de Google)
**Estado en producción: desactivado** (sin `Authentication__Google__ClientId`/`ClientSecret` en Render el botón no aparece; decisión en `docs/DECISIONS.md`). Mientras la app de Google esté en estado «Prueba» solo ingresan los usuarios de prueba que agregue; para abrirla a cualquiera hay que publicarla, y eso exige página principal, política de privacidad y condiciones (`/terminos`) en un dominio propio verificado en Search Console (`*.workers.dev` es un sufijo público y no sirve). En «Prueba» no hace falta subir logotipo ni llenar esos enlaces.
1. **Pantalla de consentimiento** (tipo Externo, nombre «Pastel»): solo ámbitos `openid`, `email` y `profile`. En estado «En pruebas» solo entran las cuentas agregadas como usuarios de prueba.
2. **Credenciales → ID de cliente de OAuth → Aplicación web.** Sin orígenes de JavaScript. URI de redireccionamiento autorizados, idénticos carácter por carácter: `http://localhost:8080/api/auth/google/callback` (desarrollo), `http://localhost:18080/api/auth/google/callback` (stack de QA) y `https://SU-DOMINIO/api/auth/google/callback` (producción).
3. Guarde en `.env` (nunca en Git): `GOOGLE_CLIENT_ID`, `GOOGLE_CLIENT_SECRET` y `APP_PUBLIC_BASE_URL` (por ejemplo `http://localhost:8080`). Con `dotnet run`: `dotnet user-secrets set "Authentication:Google:ClientId" …` y lo mismo con `ClientSecret`.
4. Si Google muestra `redirect_uri_mismatch`, la URI no coincide (puerto, `http`/`https`, barra final); corrija en la consola o en `APP_PUBLIC_BASE_URL`.
5. Use un cliente distinto para producción. Si el secreto se expone, genere uno nuevo.
6. Para que su cuenta de Google sea administradora, use ese mismo correo en `BOOTSTRAP_ADMIN_EMAIL`: al ingresar con Google se vincula a la cuenta de arranque y su contraseña queda invalidada. Verificación manual: `docs/TESTING.md` §6.

## 5. Proxy inverso y hosts
`NGINX_TRUSTED_PROXY_CIDR` vale por defecto `192.0.2.0/24` (rango de documentación) para no confiar en un `X-Forwarded-For` suministrado por un cliente. Con un proxy inverso real, configure su CIDR junto con `REVERSE_PROXY_TRUSTED_NETWORKS` y `ALLOWED_HOSTS` (en producción gratuita no hay red de proxy estable: ver §8), y mantenga HTTPS: las cookies de sesión usan el prefijo `__Host-` y necesitan HTTPS (salvo `localhost`).

nginx limita por IP las rutas de sesión (`deploy/nginx/default.conf.template`): `authlimit` en ingreso y registro (10 por minuto, ráfaga de 4), `refreshlimit` en el refresco (30 por minuto, ráfaga de 10) y `googlelimit` en el ingreso con Google (20 por minuto, ráfaga de 6). Responde 429 (`limit_req_status 429`) con cuerpo `problem+json` y `Retry-After`. En producción gratuita no pasa por nginx: solo aplica el limitador de la API (`platform.rate_limited`).

## 6. Motor documental y salida a proveedores de IA
- La imagen de la API incluye Typst (`/usr/local/bin/typst`, `Documents__TypstPath`) y las fuentes Source Sans 3 (CV) y Liberation Serif y Liberation Sans (OFL; equivalentes libres, con las mismas medidas, de Times New Roman y Arial para la carta) en `/app/Fonts`. Arial y Times New Roman son propietarias y no se distribuyen: el PDF usa las Liberation y el Word nombra Times New Roman o Arial, que Word, Google Docs y LibreOffice ya tienen. Para subir de versión, cambie `TYPST_VERSION` y las dos sumas en `src/Host/Pastel.Host/Dockerfile` **y** en `scripts/test-backend.ps1`. Sin Typst la API arranca igual y el PDF responde `503 huella.cv.renderer_unavailable`.
- Opcionales: `Documents__TimeoutSeconds` (20), `Documents__MemoryLimitMb` (512) y `Documents__MaxOutputBytes`.
- La IA automática de Huella necesita salida HTTPS desde el contenedor `api` hacia `generativelanguage.googleapis.com`, `api.openai.com` y `api.anthropic.com`. Nginx da 150 s a las rutas `/api/huella/…/ai-run`; el cliente HTTP de la API corta a los 120 s.

## 7. Desarrollo sin Docker
Requiere PostgreSQL y las variables `ConnectionStrings__Default`, `Jwt__SigningKey`, `Bootstrap__AdminEmail` y `Bootstrap__AdminPassword`.
```powershell
dotnet restore Pastel.slnx; dotnet build Pastel.slnx -c Release; dotnet test Pastel.slnx -c Release
Push-Location web; npm ci; npm run format:check; npm run lint; npm run build; Pop-Location
```
`npm run dev` inicia Vite (proxy según `web/vite.config.ts`). Para el PDF y sus pruebas, instale Typst 0.15.1 y defina `Documents__TypstPath` (o agréguelo al `PATH`).

## 8. Producción gratuita (Cloudflare + Render + Neon)
Decisión y alternativas descartadas: `docs/DECISIONS.md`. Todo en planes sin tarjeta; al llegar a un tope los proveedores suspenden, no cobran.

| Pieza | Servicio | Qué hace |
|---|---|---|
| Web y borde | Cloudflare Workers (`deploy/cloudflare`) | Sirve `web/dist` con las cabeceras de `_headers` y reenvía `/api/*` a la API desde el mismo dominio (las cookies `__Host-` lo exigen). En `/huella/p/<clave>` solo personaliza el título y la descripción que leen WhatsApp y redes (nombre y titular del perfil; sin imagen); a las personas les sirve la página sin cambios y ante cualquier fallo queda el título genérico «Pastel». Un cron cada 10 min consulta `/health/live` para que Render no duerma la API |
| API | Render Free, imagen `ghcr.io/<dueño>/pastel-api` | 0,1 CPU y 512 MB; disco efímero (Pastel no guarda archivos); aplica las migraciones al iniciar |
| Base | Neon Free (PostgreSQL 17, conexión **directa**, no `-pooler`) | 0,5 GB por proyecto y 100 h de cómputo al mes (cifras del plan gratuito a diciembre de 2026; no se pudieron confirmar en línea desde el entorno de desarrollo: verifíquelas en neon.com y ajuste `Identity__Storage__LimitBytes` si su plan da más); duerme a los 5 min sin consultas |
| Respaldo | `scripts/backup-gate.sh` + `scripts/backup-db.sh` → releases de un repositorio privado | `pg_dump` cifrado con `age`; el flujo despierta cada 5 horas (00:17, 05:17, 10:17, 15:17 y 20:17 UTC), una compuerta lee de la base la frecuencia, la hora y la retención que elige el Owner en Workspace › Respaldos (por defecto, diario) y decide si toca respaldar; y antes de un despliegue que trae migraciones; por defecto 30 días y el último de cada mes. En el plan gratuito se recomienda frecuencia **semanal** (Workspace › Respaldos): cada respaldo despierta Neon y gasta cómputo |

**Flujos** (`.github/workflows`, autorizados por el propietario): `Deploy` corre en cada push a `main` y a mano; compara los archivos cambiados y despliega solo lo afectado (`src/**` → API; `web/**` o `deploy/cloudflare/**` → web y borde). La API pasa las comprobaciones del backend, publica la imagen, respalda la base (solo si el despliegue trae migraciones, `src/**/Migrations/`, o se lanzó a mano), avisa a Render (deploy hook con `imgURL`) y espera `/health/ready`; la web pasa las del frontend, se compila y se despliega con `wrangler`, y se comprueba `/` y `/api/auth/csrf`. `Backup` corre cada 5 horas (cron `17 */5 * * *`) y solo respalda cuando la compuerta lo decide: un ciclo de frecuencia se atiende en el primer ciclo del flujo después de su hora, y un respaldo pedido a mano en Workspace en el siguiente ciclo (retraso máximo: unas 5 horas) y, si la base no responde o aún no tiene la migración, la compuerta cae a un respaldo diario a las 07:00 UTC. El flujo no guarda ningún token de GitHub en la aplicación ni escribe rutas privadas en sus registros (el repositorio es público). Costo: 5 despertadas de Neon al día (del orden de 3 CU-h al mes); para cambiar la cadencia se edita el cron y `BackupSchedule.GateHoursUtc`, que `BackupGateTests` exige iguales. GitHub desactiva los flujos programados tras 60 días sin actividad en el repositorio (la pantalla avisa si el último éxito está desactualizado). El respaldo previo al despliegue es un trabajo propio de `Deploy` (`backup`), que solo corre si hay migraciones o el despliegue es manual, en el mismo grupo de concurrencia que `Backup` —nunca corren a la vez—; la API no avisa a Render hasta que termina bien y, si no hay migraciones, se despliega sin él. Un respaldo previo al despliegue protege las migraciones destructivas: una migración que borra datos debe hacerse en dos despliegues.

**Secretos y variables del repositorio:** secretos `RENDER_DEPLOY_HOOK`, `EDGE_SECRET`, `CLOUDFLARE_API_TOKEN`, `CLOUDFLARE_ACCOUNT_ID`, `NEON_DIRECT_URL` (URI `postgresql://…`), `BACKUP_REPO_TOKEN`; variables `API_ORIGIN` (URL de Render), `PUBLIC_URL`, `BACKUP_REPO`, `BACKUP_AGE_RECIPIENT` y, si Render construye desde Git en vez de usar la imagen, `RENDER_DEPLOY_FROM_GIT=true`. El paso a paso de la primera vez lo conserva el propietario fuera del repositorio.

**Variables opcionales de Workspace:** `Identity__Storage__LimitBytes` (límite que mide el panel de Almacenamiento; por defecto 0,5 GiB, el límite del plan gratuito de Neon), `Identity__Operations__ReadPerMinute` y `Identity__Operations__WritePerMinute` (límites de las pantallas de Respaldos y Almacenamiento), `App__Revision` (revisión que muestra el Panel; el despliegue aún no la pasa) e `Identity__Retention__AuditLogRetentionDays` (30 a 3650, por defecto 365). La migración `AddSecurityIndexes` crea índices sin `CONCURRENTLY` y bloquea brevemente las escrituras de `refresh_tokens` al aplicarse.

**Variables de la API en Render** (no se leen ni se guardan en el repositorio): `PORT=8080`, `ASPNETCORE_ENVIRONMENT=Production`, `ConnectionStrings__Default` (formato Npgsql con `SSL Mode=VerifyFull;Connection Idle Lifetime=30;Maximum Pool Size=10`: el pool cierra las conexiones ociosas antes de que Neon duerma la base), `Jwt__SigningKey`, `Bootstrap__AdminEmail` y `Bootstrap__AdminPassword` (reales: `ProductionSecurityValidationTask` impide arrancar con los de ejemplo), `TestingSeed__Enabled=false`, `ReverseProxy__EdgeSecret`, `App__PublicBaseUrl` (la URL pública), `AllowedHosts=*` (el sondeo de Render puede usar otro host; el origen ya exige el secreto del borde), y las de Google si se usa. Health check de Render: **`/health/live`**, no `/health/ready`: `ready` consulta la base (migraciones pendientes) y Render lo llama a intervalos cortos, así que mantendría Neon despierto todo el día y gastaría las 100 h de cómputo (la espera posterior a un despliegue sí usa `/health/ready`, una vez).

**Correo de recuperación de contraseña** (Brevo, plan gratuito con tope diario de envíos; sin dominio propio basta verificar el remitente): cree la cuenta en Brevo, verifique la dirección remitente (llega un código de 6 dígitos), genere una clave API en los ajustes de la cuenta y **no active el bloqueo de IP no autorizadas** de las claves API (Brevo lo trae apagado; Render no tiene IP de salida fija y, activado, Brevo rechazaría el envío con 401). En Render defina `Email__Provider=Brevo`, `Email__FromAddress` (la dirección verificada), `Email__FromName` (opcional, `Pastel`) y `Email__Brevo__ApiKey` (secreto). Sin proveedor la función queda apagada: el ingreso no muestra «¿Olvidó su contraseña?» y los endpoints responden 403. Un remitente de Gmail sirve para probar, pero Brevo avisa que esas direcciones pueden ir a no deseado o ser rechazadas; lo estable es un dominio propio autenticado (SPF, DKIM y DMARC). En local, `EMAIL_PROVIDER` vacío usa `Log`: el correo con el enlace sale en `docker compose -p pastel-admin logs api` (`.env.example`).

**Límites que se aceptan:** el arranque en frío de la API (~1 min) solo ocurre si se quita el cron; Render puede reiniciar un servicio gratuito en cualquier momento; 100 000 peticiones al día en el Worker; sin SMTP saliente (Render bloquea los puertos 25, 465 y 587; el correo sale por la API HTTPS de Brevo); Neon suspende el cómputo si se pasa de 100 h al mes (con el cron, `/health/live` no despierta la base).

**Restaurar** (probar al menos una vez en una rama de Neon; la clave es poscuántica `age1pq1…`, así que exige `age` ≥ 1.3 —el flujo fija la 1.4.0—, no la de `apt`): en dos pasos, porque en Windows PowerShell 5.1 una tubería entre programas nativos corrompe el binario: `age -d -i clave.txt -o restore.dump pastel-….dump.age` y `docker run --rm -v "${PWD}:/b:ro" postgres:17-alpine pg_restore --no-owner --clean --if-exists --dbname "<URI de la rama, nunca la de producción>" /b/restore.dump`. La rama se crea solo con el esquema (así lo que aparezca viene del respaldo) y `restore.dump`, que está sin cifrar, se borra al terminar.

## 9. Agentes de IA (servidor MCP)
Reglas de seguridad: `docs/SECURITY.md`. Una dirección por aplicación: `https://<PUBLIC_URL>/mcp/<app>` con `<app>` = `agora`, `brisa`, `balance`, `cosecha` o `huella` (en producción, `https://pastel.moras.workers.dev/mcp/huella`; en Docker, `http://localhost:8080/mcp/huella`). Se conecta cada una por separado y cada una pide su propia aprobación.
- **Requisito:** `App__PublicBaseUrl` con la URL pública (los documentos de descubrimiento y el retorno se construyen con ella, nunca con el `Host`; en Production, sin ella el servidor no publica su dirección).
- **Conectar (Claude):** Ajustes → Conectores → *Agregar conector personalizado* → pegar la dirección → *Conectar*. Claude abre `/agentes/autorizar` en Pastel: inicie sesión con la cuenta Owner, elija los permisos (eliminar viene apagado) y autorice. Otros clientes MCP con OAuth y PKCE hacen lo mismo con solo la dirección.
- **Ver y revocar:** menú de la cuenta → *Agentes de IA* (`/agentes`): dirección con botón de copiar, agentes conectados, último uso, actividad, cambio de permisos y *Revocar acceso* (corta el acceso al instante). Para cortar todos a la vez, cambie la contraseña de la cuenta (revoca todas las concesiones).
- **Opcional** (`Agents__*`): `AccessTokenMinutes` (15), `RefreshTokenDays` (30), `GrantMaxDays` (180), `CodeSeconds` (60), `RequestsPerMinute` (120), `HeavyCallsPerMinute` (10) y `AllowedOrigins__0…` (claude.ai, claude.com).
- **Error 1010 de Cloudflare:** en `*.workers.dev` el borde de Cloudflare bloquea, antes de llegar al Worker, a clientes con ciertas firmas (medido en producción: `Python-urllib` recibe 403 «error code: 1010» en todo el host; sin `User-Agent`, `python-requests`, Go, `node`, `undici` y `Claude-User` pasan). No se corrige desde el código ni con una regla WAF, porque `workers.dev` es un sufijo de Cloudflare y las reglas solo existen en una zona propia. Si algún cliente MCP lo sufre: cambiar su `User-Agent` o, de forma definitiva, usar un dominio propio en Cloudflare con el Worker enrutado a él (`routes` o dominio personalizado) y una regla de configuración que desactive *Browser Integrity Check* en `/mcp/*`, `/oauth/*` y `/.well-known/oauth-*`. El mismo dominio hace falta para publicar el ingreso con Google (§4).
- **Borde:** el Worker (`run_worker_first`) y nginx reenvían `/mcp/*`, `/oauth/*`, `/.well-known/oauth-authorization-server` y `/.well-known/oauth-protected-resource/*` a la API; nginx no almacena la respuesta (flujo SSE) y da 150 s, como a `ai-run`. La migración `AddAgentAccess` solo agrega tablas (`identity.agent_*`).

## 10. Asistente integrado (chat con IA propia)
Producto: `docs/modules/ASISTENTE.md`; contrato (endpoints, flujo SSE y errores): `src/Modules/Asistente/MODULE.md`; seguridad: `docs/SECURITY.md`. Acceso con el rol `Asistente — Usuario` (activación propia). No lleva claves de IA en la configuración de la plataforma: cada persona guarda la suya en la app, cifrada con una clave derivada de `Jwt__SigningKey` (rotarla obliga a ingresarlas de nuevo: `asistente.settings.key_unreadable`). La API necesita la misma salida HTTPS a los proveedores que Huella (§6).

**Opciones** `Asistente__*` (validadas al arrancar; la fuente es la sección «Opciones» del `MODULE.md`):
| Opción | Defecto | Qué acota |
|---|---|---|
| `MaxUserMessageChars` | 8000 | Largo del mensaje de la persona |
| `MaxToolStepsPerTurn` | 12 | Pasos con herramientas por turno |
| `MaxToolResultChars` | 24000 | Resultado de una herramienta que ve el modelo |
| `HistoryTokenBudget` | 60000 | Historial que se reenvía al proveedor |
| `MaxOutputTokens` | 4096 | Respuesta del modelo por llamada |
| `MessagesPerMinute` · `HeavyCallsPerMinute` | 20 · 10 | Mensajes por persona; llamadas «pesadas» (gastan la IA de Huella) |
| `MaxConversations` | 200 | Conversaciones por persona |
| `PendingActionMinutes` | 30 | Vigencia de una confirmación pendiente |
| `RetentionDays` | 90 | Conservación de conversaciones desde su última actividad |
| `ProviderTimeoutSeconds` | 120 | Tiempo máximo de cada llamada al proveedor |

**Requisitos de streaming.** Cada turno es un flujo SSE (`POST /api/asistente/conversations/{id}/messages` y `…/actions/{id}/decision`) con `: ping` cada 15 s, `Cache-Control: no-store` y `X-Accel-Buffering: no`. Ningún salto puede almacenarlo en búfer, comprimirlo ni cortarlo mientras espera al proveedor (hasta 120 s por llamada, varias por turno).
- **API:** no comprime respuestas.
- **nginx (Docker):** `location ^~ /api/asistente/` de `deploy/nginx/default.conf.template`: sin búfer ni caché, HTTP/1.1 y 300 s de lectura y envío; el resto de `/api` sigue en 30 s. `gzip_types` no debe incluir `text/event-stream`.
- **Cloudflare:** `/api/*` ya corre primero en el Worker, que devuelve la respuesta de la API sin leerla ni cambiarla; `deploy/cloudflare/worker.test.mjs` fija que el flujo llega en trozos con sus cabeceras y que cerrar la conexión cancela el turno. Cada mensaje y cada decisión cuenta para el tope diario de peticiones (§8). Los topes de CPU y de duración del plan gratuito para un flujo largo no se han verificado: contrástelos con la documentación vigente de Cloudflare.
- **Render y Neon (§8):** un reinicio de Render corta el turno en curso (lo ya completo queda guardado y las confirmaciones pendientes sobreviven); tras una pausa de la API o de la base, la primera petición tarda.
- El flujo de punta a punta (Cloudflare + Render + Neon) solo se prueba desplegado: estado en `docs/progress/ASISTENTE.md`.

**«El chat se queda cargando».** En el navegador abra Red, la petición `messages` y la pestaña *EventStream*: separa «no llega nada» de «llega todo junto al final».
| Qué se ve | Causa probable | Qué hacer |
|---|---|---|
| Los eventos llegan juntos al terminar el turno | Un salto almacena en búfer | Docker: `docker compose exec web nginx -T` debe mostrar `proxy_buffering off` en `/api/asistente/`. Producción: que `/api` siga pasando por el Worker y que nadie lea el cuerpo antes de devolverlo (`worker.test.mjs`) |
| Se corta a los ~30 s con 504 (Docker) | La imagen `web` no trae el `location` del Asistente | Reconstruir `web` (§1) |
| Se corta tras un tiempo fijo solo en producción, sin error del proveedor | El borde o Render cierran un flujo inactivo | Comprobar que llegan `turn_start` al abrir y un `: ping` cada 15 s; comparar con Docker local, donde solo interviene nginx |
| Sin eventos y luego `asistente.provider.timeout` o `unreachable` | El proveedor tarda o la API no tiene salida | §6 (salida HTTPS) y `ProviderTimeoutSeconds` |
| Primera petición muy lenta tras un rato sin uso | API o base dormidas | Esperar (§8: el cron mantiene la API; Neon duerme a los 5 min) |
| El turno termina y pide una decisión | No está cargando: hay una confirmación pendiente (`done` con `pending_confirmation`) | Aprobar o rechazar la tarjeta; vence a los 30 min |
