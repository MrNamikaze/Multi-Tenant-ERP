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

## Sales

Open **Companies → select company → Sales**. Create an order with the customer's name, delivery address, dispatch warehouse and one or more product lines. Prices are stored in IDR with up to two decimal places. Customer details, product labels, base units and prices are captured on the order. Orders are issued immediately and stock availability is checked when a delivery posts.

Submit a delivery per order line, including partial quantities. Each delivery has a company-unique number. The company's Stock Out approval workflow applies when configured. Pending deliveries count against the remaining order quantity and await approval before stock is deducted. Rejected deliveries free that quantity for a new delivery number. A successful delivery and its stock movement commit atomically.

Issue an operational invoice from a posted delivery on the order page. Each delivery can have one invoice, calculated from its delivered quantity and the order's unit price. Duplicate submissions return the existing matching document. The invoice page shows the customer, address, order, delivery, line amount and total. These invoices use synthetic portfolio data.

Roles may grant `sales.read`, `sales.create`, `sales.deliver` and `invoice.issue`. Each write permission includes sales read access. Orders support multiple products, while each delivery and invoice covers one order line. Stock reservation, cancellation, returns, payments and tax calculations remain future work.

## Reporting & audit

Select a company, then open **Company dashboard**, **Reports**, or **Activity log** from the sidebar. Owners have access automatically; other roles need `reports.read` or `audit.read` respectively.

The dashboard summarizes sales orders, purchase orders, invoice amounts and stock movement counts for the selected UTC date range (last 30 days by default). Pending approvals show the current outstanding count regardless of that range. Amounts are operational document values in IDR, not recognized revenue, payments or accounting balances.

Reports cover sales orders, purchase orders, invoices and inventory movements, with date filters and 25 rows per page. Monetary totals cover all matching documents, not just the current page. Inventory rows show movement quantities individually because products can use different units.

Activity history starts when the `ActivityAudit` migration is deployed; older changes are not backfilled. Tenant-owned changes saved through EF Core, company records and memberships generate events in the same database transaction. Events record UTC time, actor ID, resource, record key, operation and changed field names, without storing field values. The application rejects updates and deletions of these events. Activity history supports date, resource, actor and operation filters and pagination, with tenant isolation. Global login/logout and Identity changes, direct SQL writes and database administrator actions are outside this log's scope.

## Redis, performance & monitoring

Docker Compose also starts Redis, an OpenTelemetry Collector and Prometheus. Open [Prometheus](http://localhost:9090) to inspect metrics and alert rules. Redis and OTLP ports remain inside the Docker network; Prometheus binds to localhost. Metrics are retained for seven days in the `metrics` volume. These monitoring services are intended for local development; configure authentication and restricted network access before exposing them elsewhere.

Dashboard aggregates use a 15-second absolute Redis cache keyed by company ID and date range. A bounded set of in-process locks coalesces simultaneous cache loads. Cache entries are disposable, with Redis limited to 128 MB and LRU eviction. Authorization is evaluated before accessing the cache. Reports, audit queries and transactional writes always read PostgreSQL directly. Redis failures fall back to PostgreSQL; cache errors are counted and logged without connection details. Without `ConnectionStrings:Redis`, SDK development uses an in-process cache. Dashboard data can lag changes by 15 seconds; there is no immediate invalidation or distributed lock across web replicas.

Report count and monetary sum execute in one aggregate query. The `ReportingIndexes` migration adds tenant/date indexes for sales, invoices, purchasing and inventory, and a tenant/status index for pending approvals. Index creation uses ordinary EF migrations; plan a maintenance window for a large production database. No workload latency improvement is claimed without representative load testing.

Health endpoints:

- `/health/live`: host process.
- `/health/ready`: PostgreSQL connectivity and migrations; Redis downtime does not remove a functioning app from service.
- `/health/dependencies`: PostgreSQL and cache; returns `Degraded` when the optional cache is unavailable.

The app exports metrics to `OTEL_EXPORTER_OTLP_ENDPOINT` when configured (Compose uses the local collector). HTTP duration, request counts, runtime metrics, dashboard load duration, cache outcomes and dependency health are available. Dependency health is sampled every 15 seconds. JSON request logs contain route templates, status, duration and trace ID, without query strings, bodies or actor/tenant labels. Metrics export does not include traces or business records.

Useful PromQL queries:

```promql
erp_dependency_up
sum by (result) (rate(erp_cache_requests_total[5m]))
histogram_quantile(0.95, sum by (le) (rate(http_server_request_duration_seconds_bucket[5m])))
```

Prometheus includes starter alert rules for collector downtime, dependency failure, HTTP errors above 5%, and p95 duration above two seconds. Tune thresholds for your workload. Alerts are visible in Prometheus; external notifications require an Alertmanager integration. Run `docker compose exec prometheus promtool check config /etc/prometheus/prometheus.yml` to validate the rules. The integration suite exercises real Redis for tenant separation, concurrent cache loads, expiry, corrupt payload recovery and database fallback after Redis stops.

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
