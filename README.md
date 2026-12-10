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

## Master data

Select a company and open **Master data** in the sidebar. Owners have full access. Grant a company role `masterdata.read` for lists and details, or `masterdata.manage` to also create, edit, deactivate and reactivate records across that company.

| Directory | Fields and references |
| --- | --- |
| Branches | Company-unique code, name and optional address |
| Warehouses | Branch, code unique within that branch, and name |
| Products | Company-unique SKU, name and base unit |
| Suppliers | Company-unique code, name and optional contact email |

Create an active branch before adding a warehouse. Existing warehouses retain their branch when it is deactivated. Lists support search by code or name, status filters, sorting and pages of 25. Codes and SKUs are stored in uppercase. Inactive records retain their identifiers and can be found using the status filter.

## Inventory

Select a company and open **Inventory** to see on-hand balances by SKU and warehouse, and the movement history. Owners have full access. A role with `inventory.read` can view inventory across the company. Grant `inventory.adjust` to also post movements.

| Movement | Warehouse selection | Effect |
| --- | --- | --- |
| Stock In | Destination | Adds units to the destination |
| Stock Out | Source | Removes units when enough stock is available |
| Stock Transfer | Two distinct warehouses in the same company | Debits the source and credits the destination atomically |

Use an active product, active warehouses in active branches, a positive whole number of base units and a reference or reason. Posting records the actor and UTC time. Each form has a request ID so retrying the same submission posts it once. A PostgreSQL product row lock serializes balance changes for that company and SKU. Balances and history commit in the same transaction. The product base unit becomes fixed after its first movement.

## Dynamic approval workflows

Open **Companies → select a company → Approvals**. An owner can publish a workflow independently for Stock In, Stock Out and Stock Transfer. Enable approval, set the inclusive minimum quantity in product base units, and enter one approver email per line in review order. Eligible approvers are active company owners or members granted `approval.decide`. Use a separate requester account from the configured reviewers.

Each publication creates a new version. New matching submissions stay pending under that version until all steps pass. Movements below the threshold and movement types without an enabled workflow post immediately. Disable a workflow by clearing **Require approval** and publishing. Earlier requests keep their original steps.

The requester, assigned reviewers and company owner can inspect a request. Only the current assigned reviewer with active company access and decision permission can approve or reject the current step. Rejection requires a reason and closes the request. The history records the reviewer, outcome, UTC timestamp and comment.

Pending requests do not reserve stock. Final approval rechecks product, base unit, warehouses and available balance. Inventory posting and the final decision commit together. If posting fails, the step stays pending for retry or rejection. Concurrent submissions and decisions are protected by database transaction locks.

## Purchasing

Select a company and open **Purchasing**. Submit a purchase request with a document number, purpose and one or more product quantities. Open the request to issue one PO for the requested lines. Select the supplier and receiving warehouse and enter a unit price in IDR for each product. The order retains the ordered quantities, base units and prices.

Open the PO to record a goods receipt for an order line. Each receipt has its own company-unique number. Submit another receipt for a partial delivery or another product. A PO is **Issued** until stock posts, **Partially received** while only some ordered units have posted, and **Closed** once all ordered units have posted.

Goods receipts use the company's Stock In workflow. A pending receipt counts against the quantity available to receive. Approval posts its stock once. Rejection releases its quantity for a replacement receipt with a new number. Repeating an identical receipt with the same number and actor returns the existing receipt. Concurrent deliveries cannot exceed the ordered quantity.

Owners have all purchasing permissions. Company roles can receive `purchase.read`, `purchase.request`, `purchase.order` and `purchase.receive`. Each write permission includes read access. A receiver can post goods against a PO without permission to adjust inventory directly.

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
