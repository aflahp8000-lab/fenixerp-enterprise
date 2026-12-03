# FenixERP
Tenant CRUD portfolio demo. One Docker service serves React and ASP.NET Core.
## Render
Docker runtime, root directory empty, Dockerfile ./Dockerfile, build context ., free instance, health path /health. Set DATABASE_PROVIDER=SQLite and generate ADMIN_KEY (at least 32 characters). Set auto deploy to After CI Checks Pass. Do not commit secrets.
SQLite defaults to /tmp/fenixerp.db and is ephemeral on free Render. For SQL Server omit DATABASE_PROVIDER and set SQL_CONNECTION. Demo uses EnsureCreated and admin-key authentication; replace with migrations and OIDC/RBAC before production. CI builds and tests backend, frontend and Docker CRUD smoke tests.
