# Inventra ERP API

The API is implemented with ASP.NET Core Minimal APIs returning `IResult`, MediatR CQRS handlers, FluentValidation pipeline validation, EF Core/Npgsql persistence, and claim-based permissions. The Angular UI integrates with the API through the documented route areas.

## Required configuration

Configure these values outside source control before starting the API:

- `ConnectionStrings__PostgreSQLConnection`: PostgreSQL connection string in Npgsql `key=value;...` format. `ConnectionStrings__Default` is also accepted as a compatibility alias. Render's PostgreSQL `DATABASE_URL` (`postgres://` or `postgresql://`) is used as a fallback when neither is set.
- `Jwt__SigningKey`: random signing key of at least 32 bytes. Keep it stable and secret; changing it invalidates issued access tokens.
- Optional `Jwt__Issuer` and `Jwt__Audience` (defaults are `Inventra.Api` and `Inventra.Ui`).
- `Cors__AllowedOrigins`: comma-separated web UI origin(s), without path components (for example, `https://your-frontend.example.com`). `https://localhost` and `capacitor://localhost` are always allowed for packaged Capacitor apps, including when this setting is overridden. `appsettings.json` defaults to the current Render UI origin; override it for other deployments. Development also adds `http://localhost:4200` and `https://localhost:4200`. If unset outside Development, only packaged Capacitor app origins are allowed.
- Optional `ProductImages__Path` for product image files. The default is `App_Data/product-images` beneath the API content root; use a Render persistent disk and set this to its mount path (for example, `/var/data/product-images`) if uploaded images must survive restarts or redeploys.

## Docker and Render

The repository root contains a multi-stage Dockerfile for the .NET 10 API. Build from the repository root with `docker build -t inventra-erp-api .`; the container listens on `0.0.0.0:10000` and runs as the non-root user provided by the .NET runtime image.

For a Render Web Service, select Docker and deploy from the repository root. Link a Render PostgreSQL database so `DATABASE_URL` is available, or set `ConnectionStrings__PostgreSQLConnection` in Npgsql format. Also set `Jwt__SigningKey` (at least 32 bytes). The checked-in CORS default allows `https://inventra-erp-ui.onrender.com`; override `Cors__AllowedOrigins` in Render if the frontend origin differs. Keep credentials and signing keys out of source control. The Docker image sets `ASPNETCORE_ENVIRONMENT=Production`; Render's `PORT` is not used because the service is explicitly configured for port 10000.

Scalar UI is available at `/swagger` and the OpenAPI document at `/openapi/v1.json` in all environments. These docs are public in Production; API operations remain protected by the existing authentication and authorization policies. For a new PostgreSQL database, run the consolidated `database/postgresql/fresh-install.sql` from the UI repository (the API bundles a synchronized copy for backup/restore); it includes schema, initial accounts, and sample catalog data. It requires a newly created, empty database. For an existing database, apply only the release-specific versioned migrations after a verified backup. Change all initial passwords before exposing the application to a network. The Angular production environment currently uses the relative API URL `/api`; if the frontend is hosted on a separate Render service, configure a same-origin `/api` proxy or point its production API URL at this API service. CORS must list the actual frontend origin.

## Database backups

The Administration page exposes two database downloads to Super Admins:

- **Download backup** downloads the existing plain SQL dump containing database schema, indexes, constraints, sequences, and data.
- **Download restore script** combines the bundled PostgreSQL `fresh-install.sql` schema with data-only INSERT statements exported from the current public application tables. During restore, the script initializes the schema, clears the fresh-install seed rows, and loads the captured table data.

The full dump runs `pg_dump` from the runtime image, which includes PostgreSQL client 18; connection details are passed through process environment variables rather than command-line arguments. For `verify-ca` or `verify-full` SSL modes, it uses a configured root certificate or the runtime system CA bundle. The restore script reads the live tables through Npgsql and does not require `pg_dump` on the API host. Temporary backup files are deleted after the response completes. The API's bundled `ERP.Api/Database/postgresql/fresh-install.sql` is sourced from the UI's `database/postgresql/fresh-install.sql`; keep the two copies synchronized when changing the base schema.

Treat downloaded backups as sensitive: they include business records and account data. Restore with `psql` into a newly created, empty PostgreSQL database, and stop on the first SQL error:

```powershell
psql --host <host> --username <user> --dbname <empty-database> --set ON_ERROR_STOP=1 --file inventra-erp-backup.sql
```

The dump omits database ownership and grants, so the restore user owns the restored objects. It does not include cluster-level roles or permissions. Use a PostgreSQL server version compatible with the source database.

The restore script also requires a newly created, empty PostgreSQL database because the bundled fresh-install schema refuses to run over existing Inventra tables. Restore it with:

```powershell
psql --host <host> --username <user> --dbname <empty-database> --set ON_ERROR_STOP=1 --file inventra-erp-restore-script.sql
```

## Database updates

For an existing PostgreSQL database, review the release-specific migration files in the repository-level `Database` directory and apply only the required migrations, in date order, after taking and verifying a backup. Current migrations include `20261227_sales_invoice_free_text_items.sql`, `20261228_brand_category_mapping.sql`, `20261229_force_password_change.sql`, `20261230_api_list_performance_indexes.sql`, `20261230_employee_attendance.sql`, and `20261230_remove_attendance.sql`. The attendance removal migration permanently deletes attendance records and permissions and drops attendance tables. New databases receive the current schema through the consolidated fresh-install script; do not apply the migrations to a fresh database.

## Project and package versions

- `ERP.Api`: `net10.0`; references `ERP.Application` and `ERP.Infrastructure`; packages `Microsoft.AspNetCore.OpenApi` 10.0.16, `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.0, and `Scalar.AspNetCore` 3.6.0.
- `ERP.Application`: `net10.0`; references `ERP.Domain`; packages FluentValidation.DependencyInjectionExtensions 11.11.0, MediatR 12.4.1, and Microsoft.EntityFrameworkCore 10.0.0; framework reference `Microsoft.AspNetCore.App`.
- `ERP.Infrastructure`: `net10.0`; references `ERP.Application` and `ERP.Domain`; packages Microsoft.EntityFrameworkCore 10.0.0 and Npgsql.EntityFrameworkCore.PostgreSQL 10.0.0.
- `ERP.Domain`: `net10.0`; no package or project references.

For fresh databases, `ERP.Api/Database/postgresql/fresh-install.sql` is the API's bundled copy of the consolidated UI script. The initial account seed data is for first-run setup only; change the credentials immediately and never expose the default accounts.

## Implemented route areas

All routes below are under `/api`. Except for health, login, and refresh, requests require a valid bearer access token and the route-specific permission claim.

- `auth`: login, refresh-cookie rotation, logout, current profile, profile update, and password change.
- Master data: categories, subcategories, brands, units, suppliers, customers, tax rates, and products (including image upload/read and barcode lookup).
- Administration: users, roles and permission assignments, permissions, settings, company profile, and selectable lookup lists.
- Workforce: employee records, self-service and manual attendance, configurable working days/timezone, leave requests, and permission-time requests with review actions.
- Super Admin-only `GET /api/administration/database-backup`: downloads a restorable plain SQL PostgreSQL dump.
- Super Admin-only `GET /api/administration/database-backup/restore-script`: downloads the fresh-install schema combined with live table data.
- Inventory: current stock/alerts, movement history, stock adjustments, and location transfers.
- Commerce: sales and purchase invoice create/list/detail, returns, customer payments, and supplier payments. Invoice/stock/payment writes run transactionally.
- Dashboard and reports: the report keys configured by the Angular UI, including sales/purchase, product/category/brand sales, stock, GST, profit/loss, and outstanding balances.

User creation generates a one-time temporary password when one is not provided. It is returned only in the create response; the current UI does not display that response value, so provision credentials through a secure administrative workflow and do not share browser/network logs.
