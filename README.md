# Multi-Tenant SaaS ERP

ASP.NET Core MVC modular monolith for a shared-schema PostgreSQL ERP. The application includes browser authentication, a Razor status page, health checks and the platform tenant registry.

## Accounts

After registration or login, the application opens the [dashboard](http://localhost:5080/dashboard). It shows the signed-in user's active companies, ownership and custom role assignments. Open a company to see its profile and permitted company navigation. On smaller screens, use the menu button in the navbar to open the sidebar. The public status page remains available at `/`.

Open `/account/register` to create a global account with an email address and password. Registration starts a browser session. Returning users can sign in at `/account/login` and use **Log out** in the header to end the session.

ASP.NET Core Identity hashes passwords and temporarily locks an account after five failed attempts. Forms require antiforgery tokens. The authentication cookie is session-only, Secure and HttpOnly. Use localhost for the local Compose demo and HTTPS for other hosts. The Compose migration service applies `AddGlobalIdentity` when rebuilding the stack.

## Companies and tenant isolation

Register the intended accounts first. A platform operator with access to the local Compose stack can create a company and assign its owner atomically, then grant read access to other registered users. Substitute actual account emails in these examples.

```sh
docker compose run --rm --no-deps web company-create north "North Company" owner@example.test
docker compose run --rm --no-deps web company-add-member north member@example.test
```

After signing in, open **Companies** (`/companies`) and select a company. Each `/t/{tenantSlug}` request resolves an active membership and active company from PostgreSQL. Separate tabs can use separate companies. Owners can edit the company description and members can read it. An inaccessible company returns HTTP 404.

The company directory uses the platform tenant registry and membership tables. Company profile reads use a request-scoped EF query filter. The profile primary key is also the foreign key to its tenant. Writes use the validated context, and both synchronous and asynchronous tracked saves check ownership. With no company context, profile queries return no rows and profile writes are rejected. The `CompanyTenancy` migration adds both tables without assigning existing accounts to companies.

## Company authorization

Sign in as a company owner and open **Companies → select a company → Users and roles**. Add a registered account by email, create a named role, select its permissions and assign it to an active member. Select **Member** to remove the custom role. Each membership can have one custom role in addition to its basic profile read access.

| Permission | Who can use it |
| --- | --- |
| `company.profile.read` | Every active member |
| `company.profile.edit` | Owner or a role granted profile editing |
| `company.users.read` | Owner or a role granted access to the company user directory |
| `company.users.manage` | Owner can add members and assign roles |
| `company.roles.manage` | Owner can create roles and change their permissions |

ASP.NET Core enforces these policies on the server. The current membership and role are resolved per request, including for existing sessions. Existing owners and ordinary members retain their access after the `CompanyAuthorization` migration. A composite foreign key binds each assigned role to its own company.

## Projects

| Project | Responsibility |
| --- | --- |
| Erp.Web | HTTP host, MVC views, health endpoints and migration command |
| Erp.Infrastructure | EF Core context, PostgreSQL mappings and migrations |
| Erp.Application | Boundary for future use cases |
| Erp.Domain | Tenant entity and slug rules |
| Erp.UnitTests / Erp.IntegrationTests | Domain checks and HTTP/database smoke test |

Project references flow from Web to Infrastructure to Application to Domain. The platform registry has no public CRUD endpoint.

## Start locally

Install Docker with Linux containers and Compose. Copy `.env.example` to `.env` and set a random local `POSTGRES_PASSWORD`. Run from the repository root.

```sh
docker compose up -d --build
docker compose ps -a
```

Open [the status page](http://localhost:5080). Change `WEB_PORT` in `.env` if needed. PostgreSQL stores its data in a named volume and is reachable inside the Compose network. The one-shot `migrate` service applies pending migrations before the web host starts. A successful exit code of 0 is expected for that service. Use `docker compose logs migrate` to diagnose startup and `docker compose down` to stop the stack and retain data.

## Migrations and checks

For SDK development, install .NET SDK 10.0.302 and configure `ConnectionStrings__Erp` for a dedicated reachable PostgreSQL development database. Supply the password via `PGPASSWORD` or the connection string in your local environment. The Compose database is private to its network.

```sh
dotnet tool restore
dotnet restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet ef migrations list --project src/Erp.Infrastructure --startup-project src/Erp.Web
dotnet ef database update --project src/Erp.Infrastructure --startup-project src/Erp.Web
dotnet run --project src/Erp.Web
```

Integration tests create a disposable PostgreSQL container and require Docker. Run `dotnet test tests/Erp.UnitTests` for domain checks alone. The initial migration creates `tenants` and its unique slug index. To generate a subsequent migration, use `dotnet ef migrations add <Name> --project src/Erp.Infrastructure --startup-project src/Erp.Web --output-dir Persistence/Migrations` and review the diff before applying.

`/health/live` checks the host. `/health/ready` requires database connectivity and all known migrations applied. See the [project specification](MULTI_TENANT_SAAS_ERP.md) for the roadmap.
