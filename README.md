# Pastel Admin Platform

**English** · [Español](README.es.md)

**Live:** [pastel.moras.workers.dev](https://pastel.moras.workers.dev)

A modular platform that hosts independent applications behind a single sign-in: shared shell, email and Google authentication, permission-based authorization, PostgreSQL and a responsive React interface with light and dark themes. One .NET host and one module per application.

The interface and the project documentation are in Spanish. Huella's public profile and Cosecha's public sales kit are also available in English.

> **Status:** `v1.2.0`, stable release. All five applications work end to end; the in-depth QA stage is still pending (see [`docs/PROGRESS.md`](docs/PROGRESS.md)). Before running it in production you need an independent security review, HTTPS, secret management, backups and observability.

## Screenshots

<p align="center">
  <img src="docs/images/ingreso.png" alt="Pastel sign-in screen" width="100%">
</p>

<table>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/agora.png" alt="Ágora feed with verified articles and linked news">
      <p><b>Ágora</b> · Every piece shows its sources and who verified it.</p>
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/brisa.png" alt="Brisa week view with to-do cards by day">
      <p><b>Brisa</b> · The week at a glance, with priorities and deadlines.</p>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/balance.png" alt="Balance group summary with suggested settlement and per-person breakdown">
      <p><b>Balance</b> · Who paid, who owes, the suggested transfers and a breakdown per person.</p>
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/cosecha.png" alt="Cosecha daily dashboard with open shipments">
      <p><b>Cosecha</b> · What needs attention today: shipments, receptions and payments.</p>
    </td>
  </tr>
</table>

<p align="center">
  <img src="docs/images/movil.png" alt="Brisa, Balance in dark theme and Cosecha on a phone" width="100%">
  <br>
  <sub>Responsive on phones, with light and dark themes. All screenshots use fictitious demo data.</sub>
</p>

## Applications

| Application | What it does |
|---|---|
| **Huella** | The owner's professional profile and job applications: a private career bank, résumés and cover letters tailored to each offer (optionally drafted with AI) and a web profile shared through a secret link. |
| **Ágora** | Humanities and current-affairs publishing, with sources, context and a visible verification status. Readable without an account. |
| **Brisa** | Everyday to-dos: week and month views, overdue items, deadlines and import. |
| **Balance** | Shared expenses: who paid, each person's share and who pays whom. |
| **Cosecha** | From farm to buyer for a growers' association: finding buyers, orders, shipments, allocation among growers, reception and payments. |
| **Asistente** | An integrated assistant: each person connects their own AI provider (Gemini, OpenAI or Anthropic) and, in plain language, looks up, records, edits and deletes what they can already do in the other applications. It acts with that person's own permissions and asks for confirmation before deleting. |

**Identity**, the platform module, manages accounts, roles, permissions and the audit log.

## Tech stack
.NET 10 and ASP.NET Core (minimal APIs, one slice per feature) · PostgreSQL 17 with EF Core and one schema per module · React 19, TypeScript, Vite, React Router, TanStack Query and Tailwind CSS 4 · Typst for PDF documents · remote MCP servers with OAuth 2.1 for AI agents and an integrated assistant that uses each person's own AI provider · Nginx and Docker Compose locally · Cloudflare Workers, Render and Neon in production · xUnit, Vitest and Playwright · GitHub Actions.

## Architecture
The backend is a modular monolith: modules do not share tables or join across schemas, and authorization is always enforced on the server, denying by default. The diagrams below show how the project is split and connected, from production down to the delivery pipeline. Their labels are in English, and GitHub shows the dark variants in dark mode. Repository layout and boundary rules: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

### 1 · Production architecture
Static React on Cloudflare, one .NET container on Render and PostgreSQL on Neon, all on free tiers, with the external services and the GitHub Actions pipeline that ships it.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/01-production-architecture-dark.png">
    <img src="docs/images/architecture/01-production-architecture.png" alt="Diagram: Production architecture" width="100%">
  </picture>
</p>

### 2 · Backend modular monolith
One .NET process with six modules. Each module owns its EF Core context, migrations and PostgreSQL schema; architecture tests forbid references between modules.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/02-backend-modular-monolith-dark.png">
    <img src="docs/images/architecture/02-backend-modular-monolith.png" alt="Diagram: Backend modular monolith" width="100%">
  </picture>
</p>

### 3 · Frontend architecture
A React 19 shell that loads each application as a lazy module through a generated manifest. Modules import only from `@/core/*`.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/03-frontend-architecture-dark.png">
    <img src="docs/images/architecture/03-frontend-architecture.png" alt="Diagram: Frontend architecture" width="100%">
  </picture>
</p>

### 4 · Anatomy of a request
Every layer from the browser to the database: edge sanitising, rate limits, cookie authentication, CSRF and server-side permissions that deny by default.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/04-request-and-security-dark.png">
    <img src="docs/images/architecture/04-request-and-security.png" alt="Diagram: Anatomy of a request" width="100%">
  </picture>
</p>

### 5 · AI agents with OAuth 2.1 and MCP
Five separate MCP servers (one per application) behind one OAuth 2.1 consent flow. Each call is checked against the token's audience and level and the owner's live permissions.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/05-ai-agents-mcp-dark.png">
    <img src="docs/images/architecture/05-ai-agents-mcp.png" alt="Diagram: AI agents with OAuth 2.1 and MCP" width="100%">
  </picture>
</p>

### 6 · Git workflow and CI gates
Few long-lived branches. CI runs on demand (a label or a PR approval), and nothing reaches `dev` or `main` without the owner.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/06-git-workflow-ci-dark.png">
    <img src="docs/images/architecture/06-git-workflow-ci.png" alt="Diagram: Git workflow and CI gates" width="100%">
  </picture>
</p>

### 7 · Deploy and backups
A push to `main` ships only what changed: the API image, the web build, or both. An encrypted backup runs before each migration and again every day.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/architecture/07-deploy-and-backups-dark.png">
    <img src="docs/images/architecture/07-deploy-and-backups.png" alt="Diagram: Deploy and backups" width="100%">
  </picture>
</p>

<sub>Diagrams made with [stack-diagram](https://github.com/caru-ini/stack-diagram). Technology logos belong to their owners (icons from gilbarbara/logos, devicon and Lucide); the application logos are the repository's own.</sub>

## Getting started (Docker Desktop, Windows PowerShell)
```powershell
Copy-Item .env.example .env        # local development values only; never commit real secrets
docker compose up -d --build
```
Open <http://localhost:8080> once the services are healthy. The first run creates the account defined by `BOOTSTRAP_ADMIN_EMAIL` and `BOOTSTRAP_ADMIN_PASSWORD`, which must change its password on first sign-in.

- The example file enables self-registration and test accounts with known passwords: use it only on your own machine.
- **Do not run `docker compose down -v`** unless you mean to delete your local data.
- External PostgreSQL, building a subset of modules, Google sign-in, reverse proxy and common commands: [`docs/OPERATIONS.md`](docs/OPERATIONS.md).

## Quality
Run `.\scripts\test-all.ps1` (backend, database and frontend) and, once per clone, `.\scripts\install-hooks.ps1`. Policy and commands: [`docs/TESTING.md`](docs/TESTING.md).

## Branches
`main` holds stable releases; `dev` is the integration branch. Workflow: [`docs/GIT_WORKFLOW.md`](docs/GIT_WORKFLOW.md).

## Documentation
Documents live in [`docs/`](docs/), one per topic, written in Spanish.

| Topic | Document |
|---|---|
| Project status | [`docs/PROGRESS.md`](docs/PROGRESS.md) and [`docs/progress/`](docs/progress/) |
| Product rules per application | [`docs/modules/`](docs/modules/) |
| Security | [`docs/SECURITY.md`](docs/SECURITY.md) |
| Design system | [`docs/DESIGN_SYSTEM.md`](docs/DESIGN_SYSTEM.md) |
| Guide for coding agents | [`AGENTS.md`](AGENTS.md) |

## License
Source-available under the [PolyForm Noncommercial License 1.0.0](LICENSE): you may read, run and modify the code for any noncommercial purpose. Commercial use needs the owner's written permission. Copyright (c) 2026 Leandro Mora.
