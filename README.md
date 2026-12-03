# FenixERP — Tenant Workspace Demo

ASP.NET Core 10 Clean Architecture + React/TypeScript + EF Core + SQLite (or SQL Server).
Single Docker image builds both backend and frontend. CI builds, tests and runs signup/login/tenant-isolation CRUD smoke tests.

## Features
- Public sign-up and login using ASP.NET Core Identity PBKDF2 password hashing
- Signed JWT access tokens, bearer authentication and a rate limit on login/registration
- Authenticated users manage **only their own** tenants (create/list/detail/edit/delete)
- Validation, per-account unique tenant codes, conflict responses and pagination
- Responsive React login, signup, dashboard, search and tenant management
- Upgrades existing SQLite demo schema without deleting old tenants; legacy tenant records without an owner are deliberately not exposed

## Render (single free Docker web service)
- Root directory: **empty**
- Language: **Docker**; Dockerfile path: `./Dockerfile`; build context: `.`
- Health check: `/health`; free plan; auto deploy: **After CI Checks Pass**
- Environment variables:
  - `DATABASE_PROVIDER=SQLite`
  - `SQLITE_CONNECTION=Data Source=/tmp/fenixerp.db` (optional; this is the default)
  - `ASPNETCORE_ENVIRONMENT=Production`
  - `ASPNETCORE_HTTP_PORTS=8080`
  - `JWT_KEY`: recommended private, random value of at least 32 **bytes** for stable sessions. Without it, the demo generates a fresh ephemeral signing key each time the server starts, and login sessions are reset on restart. The old `ADMIN_KEY` is not used for authentication; rotate any previously exposed value.
- No email/passwords or API tokens belong in GitHub source control.

## API
- `POST /api/auth/register` — JSON: `{ "fullName": "Demo Person", "email": "demo@example.com", "password": "a-long-unique-password" }`
- `POST /api/auth/login` — JSON: `{ "email": "...", "password": "..." }`
- `GET /api/auth/me` — bearer token
- `GET /api/tenants`, `GET /api/tenants/{id}`, `POST /api/tenants`, `PUT /api/tenants/{id}`, `DELETE /api/tenants/{id}` — bearer token
- `GET /health` — health check, no login

Sign-up makes a standard account and returns a four-hour token. No global admin is created by signing up. Each account sees and edits only tenants it owns.

## Demo limitations
This is a portfolio demo, **not** a production-ready multi-tenant SaaS. It does not yet offer email verification, forgotten-password recovery, refresh tokens, MFA, auditing, migration-based schema management, or a persistent managed database. Tokens are stored in browser sessionStorage. SQLite files on Render free instances are **ephemeral** and may reset at any time. Never store genuine customer data in this demo. SQL Server support remains for fresh databases, but the SQLite legacy-upgrade helper is not a substitute for EF Core migrations.
