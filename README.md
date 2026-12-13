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

**Identity**, the platform module, manages accounts, roles, permissions and the audit log.

## Tech stack
.NET 10 and ASP.NET Core (minimal APIs, one slice per feature) · PostgreSQL 17 with EF Core and one schema per module · React 19, TypeScript, Vite, React Router, TanStack Query and Tailwind CSS 4 · Typst for PDF documents · Nginx · Docker Compose · xUnit, Vitest and Playwright · GitHub Actions.

## Architecture
```text
web (React / Vite / Tailwind) -> Nginx -> /api -> Pastel.Host -> Identity, Agora, Brisa, Balance, Cosecha, Huella
                                                              -> PostgreSQL (one schema per module)
```
The backend is a modular monolith: modules do not share tables or join across schemas, and authorization is always enforced on the server, denying by default. Repository layout and boundary rules: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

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
