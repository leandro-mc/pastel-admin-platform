# Pastel Admin Platform

[English](README.md) · **Español**

**En línea:** [pastel.moras.workers.dev](https://pastel.moras.workers.dev)

Plataforma modular que reúne aplicaciones independientes bajo un mismo ingreso: shell compartido, autenticación (correo y Google), autorización por permisos, PostgreSQL y una interfaz React responsive con temas claro y oscuro. Un solo host .NET y un módulo por aplicación.

La interfaz y la documentación del proyecto están en español. El perfil público de Huella y el kit comercial público de Cosecha también están disponibles en inglés.

> **Estado:** `v1.2.0`, versión estable. Las cinco aplicaciones funcionan de punta a punta; la etapa de QA profundo sigue pendiente (ver [`docs/PROGRESS.md`](docs/PROGRESS.md)). Antes de usarla en producción se requieren revisión de seguridad independiente, HTTPS, gestión de secretos, copias de seguridad y observabilidad.

## Capturas

<p align="center">
  <img src="docs/images/ingreso.png" alt="Pantalla de ingreso de Pastel" width="100%">
</p>

<table>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/agora.png" alt="Inicio de Ágora con piezas verificadas y actualidad enlazada">
      <p><b>Ágora</b> · Cada pieza muestra sus fuentes y quién la verificó.</p>
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/brisa.png" alt="Vista semanal de Brisa con tarjetas de tareas por día">
      <p><b>Brisa</b> · La semana de un vistazo, con prioridades y fechas límite.</p>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/balance.png" alt="Resumen de un grupo en Balance con liquidación sugerida y desglose por persona">
      <p><b>Balance</b> · Quién pagó, quién debe, las transferencias sugeridas y el desglose por persona.</p>
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/cosecha.png" alt="Panel del día de Cosecha con los envíos abiertos">
      <p><b>Cosecha</b> · Lo que requiere atención hoy: envíos, recepciones y pagos.</p>
    </td>
  </tr>
</table>

<p align="center">
  <img src="docs/images/movil.png" alt="Brisa, Balance en tema oscuro y Cosecha en un teléfono" width="100%">
  <br>
  <sub>Responsive en el teléfono, con temas claro y oscuro. Todas las capturas usan datos ficticios de demostración.</sub>
</p>

## Aplicaciones

| Aplicación | Qué hace |
|---|---|
| **Huella** | Perfil profesional y postulaciones del propietario: un banco privado de trayectoria, currículos y cartas a la medida de cada oferta (con redacción opcional por IA) y un perfil web que se comparte con un enlace secreto. |
| **Ágora** | Divulgación humanística y de actualidad, con fuentes, contexto y estado de verificación a la vista. Se lee sin cuenta. |
| **Brisa** | Pendientes del día a día: vistas de semana y mes, vencidas, fechas límite e importación. |
| **Balance** | Gastos compartidos: quién pagó, cuánto le toca a cada quien y quién paga a quién. |
| **Cosecha** | De la finca al comprador para una asociación de productores: búsqueda de compradores, pedidos, envíos, reparto entre productores, recepción y pagos. |
| **Asistente** | Asistente integrado: cada persona conecta su propio proveedor de IA (Gemini, OpenAI o Anthropic) y, con lenguaje natural, consulta, registra, modifica y elimina lo que ya puede hacer en las demás aplicaciones. Actúa con los permisos de esa persona y pide confirmación antes de eliminar. |

**Identity**, el módulo de plataforma, administra cuentas, roles, permisos y auditoría.

## Tecnologías
.NET 10 y ASP.NET Core (endpoints mínimos por *slice*) · PostgreSQL 17 con EF Core y un esquema por módulo · React 19, TypeScript, Vite, React Router, TanStack Query y Tailwind CSS 4 · Typst para los documentos PDF · servidores MCP remotos con OAuth 2.1 para agentes de IA y un asistente integrado que usa el proveedor de IA de cada persona · Nginx y Docker Compose en local · Cloudflare Workers, Render y Neon en producción · xUnit, Vitest y Playwright · GitHub Actions.

## Arquitectura
El backend es un monolito modular: los módulos no comparten tablas ni cruzan esquemas, y la autorización se aplica siempre en el servidor, denegando por defecto. Los diagramas siguientes muestran cómo está separado y conectado el proyecto, desde producción hasta el pipeline de entrega. Sus etiquetas están en inglés y GitHub muestra las variantes oscuras en modo oscuro. Estructura del repositorio y reglas de frontera: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

### 1 · Arquitectura en producción
React estático en Cloudflare, un contenedor .NET en Render y PostgreSQL en Neon, todo en planes gratuitos, con los servicios externos y el pipeline de GitHub Actions que lo despliega.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/01-production-architecture-dark.png">
    <img src="docs/images/architecture/01-production-architecture.png" alt="Diagrama: Arquitectura en producción" width="100%">
  </picture>
</p>

### 2 · Backend: monolito modular
Un proceso .NET con seis módulos. Cada módulo tiene su propio contexto de EF Core, sus migraciones y su esquema de PostgreSQL; las pruebas de arquitectura prohíben las referencias entre módulos.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/02-backend-modular-monolith-dark.png">
    <img src="docs/images/architecture/02-backend-modular-monolith.png" alt="Diagrama: Backend: monolito modular" width="100%">
  </picture>
</p>

### 3 · Arquitectura del frontend
Un shell React 19 que carga cada aplicación como módulo diferido mediante un manifiesto generado. Los módulos solo importan de `@/core/*`.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/03-frontend-architecture-dark.png">
    <img src="docs/images/architecture/03-frontend-architecture.png" alt="Diagrama: Arquitectura del frontend" width="100%">
  </picture>
</p>

### 4 · Anatomía de una petición
Cada capa, del navegador a la base de datos: saneamiento en el borde, límites de tasa, autenticación por cookie, CSRF y permisos en el servidor que deniegan por defecto.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/04-request-and-security-dark.png">
    <img src="docs/images/architecture/04-request-and-security.png" alt="Diagrama: Anatomía de una petición" width="100%">
  </picture>
</p>

### 5 · Agentes de IA con OAuth 2.1 y MCP
Cinco servidores MCP separados (uno por aplicación) tras un único flujo de consentimiento OAuth 2.1. Cada llamada se valida contra la audiencia y el nivel del token y los permisos vigentes del propietario.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/05-ai-agents-mcp-dark.png">
    <img src="docs/images/architecture/05-ai-agents-mcp.png" alt="Diagrama: Agentes de IA con OAuth 2.1 y MCP" width="100%">
  </picture>
</p>

### 6 · Flujo de Git y puertas de CI
Pocas ramas largas. El CI corre a demanda (una etiqueta o la aprobación de un PR) y nada llega a `dev` ni a `main` sin el propietario.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/06-git-workflow-ci-dark.png">
    <img src="docs/images/architecture/06-git-workflow-ci.png" alt="Diagrama: Flujo de Git y puertas de CI" width="100%">
  </picture>
</p>

### 7 · Despliegue y respaldos
Un push a `main` despliega solo lo que cambió: la imagen de la API, la web o ambas. Un respaldo cifrado se hace antes de cada migración y también cada día.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/07-deploy-and-backups-dark.png">
    <img src="docs/images/architecture/07-deploy-and-backups.png" alt="Diagrama: Despliegue y respaldos" width="100%">
  </picture>
</p>

<sub>Diagramas hechos con [stack-diagram](https://github.com/caru-ini/stack-diagram). Los logotipos de las tecnologías pertenecen a sus propietarios (iconos de gilbarbara/logos, devicon y Lucide); los logotipos de las aplicaciones son del propio repositorio.</sub>

## Arranque local (Docker Desktop, Windows PowerShell)
```powershell
Copy-Item .env.example .env        # valores solo para desarrollo local; nunca secretos reales en Git
docker compose up -d --build
```
Abra <http://localhost:8080> cuando los servicios estén saludables. La primera ejecución crea la cuenta definida en `BOOTSTRAP_ADMIN_EMAIL` y `BOOTSTRAP_ADMIN_PASSWORD`, que debe cambiar la contraseña al entrar por primera vez.

- El archivo de ejemplo activa el autorregistro y cuentas de prueba con contraseñas conocidas: úselo solo en su equipo.
- **No ejecute `docker compose down -v`** salvo que quiera borrar los datos locales.
- PostgreSQL externo, módulos por subconjunto, ingreso con Google, proxy inverso y comandos frecuentes: [`docs/OPERATIONS.md`](docs/OPERATIONS.md).

## Calidad
Ejecute `.\scripts\test-all.ps1` (backend, base de datos y frontend) y, una vez por clon, `.\scripts\install-hooks.ps1`. Política y comandos: [`docs/TESTING.md`](docs/TESTING.md).

## Ramas
`main` contiene las versiones estables; `dev` es la rama de integración. Flujo de trabajo: [`docs/GIT_WORKFLOW.md`](docs/GIT_WORKFLOW.md).

## Documentación
Los documentos viven en [`docs/`](docs/), uno por tema.

| Tema | Documento |
|---|---|
| Estado del proyecto | [`docs/PROGRESS.md`](docs/PROGRESS.md) y [`docs/progress/`](docs/progress/) |
| Reglas de producto de cada aplicación | [`docs/modules/`](docs/modules/) |
| Seguridad | [`docs/SECURITY.md`](docs/SECURITY.md) |
| Sistema de diseño | [`docs/DESIGN_SYSTEM.md`](docs/DESIGN_SYSTEM.md) |
| Guía para agentes de código | [`AGENTS.md`](AGENTS.md) |
