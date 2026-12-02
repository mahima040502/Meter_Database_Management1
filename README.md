# MDMS Phase 1 backend

The MVC team can use this API to build the customer, zone and enterprise screens against the same PostgreSQL snapshot. Open [Swagger](http://localhost:5046/swagger/index.html) in Development to try all 23 endpoints and inspect their response types.

## Where to find each kind of file

Open [MeterDataManagementSystem.sln](MeterDataManagementSystem.sln) for this capstone. The active API is [Backend/MDMS.API](Backend/MDMS.API). The sibling `Mdms.Api` directory contains a weather forecast starter, and `MeterManagement` contains the earlier MVC assignment.

| If you need to find… | Open this folder or file |
| --- | --- |
| An HTTP endpoint | [API controllers](Backend/MDMS.API/Controllers). For example, `BillingAndProfileController.cs` handles bills, profiles and settings. |
| Startup, service registration or error handling | [Program.cs](Backend/MDMS.API/Program.cs) and [RequestHandling](Backend/MDMS.API/RequestHandling) |
| The fields returned to the frontend | [MeterManagementContracts](Backend/MDMS.Application/MeterManagementContracts) for directory, billing and activity data, or [UsageAnalyticsContracts](Backend/MDMS.Application/UsageAnalyticsContracts) for dashboards and charts |
| Shared paging and preview scope parameters | [QueryParameters](Backend/MDMS.Application/QueryParameters) |
| What a meter, customer account or bill stores | [Domain entities](Backend/MDMS.Domain/Entities). Start with `Meter.cs`, `User.cs` or `Bill.cs`. |
| The EF query behind a route | [MeterManagementQueries](Backend/MDMS.Infrastructure/MeterManagementQueries) for records, or [UsageAnalyticsQueries](Backend/MDMS.Infrastructure/UsageAnalyticsQueries) for readings and reports |
| The database schema, migration or sample data | [PostgreSql](Backend/MDMS.Infrastructure/PostgreSql). Open `ApplicationDbContext.cs` for relationships, `Migrations/` for schema history and `DemoData/` for the seed generator. |
| The live API integration tests | [test_mdms_read_api.py](Tests/test_mdms_read_api.py) |

## Run locally

Use the .NET 10 SDK, PostgreSQL and EF Core CLI 10. The commands below run from the directory containing `MeterDataManagementSystem.sln`. The solution contains the four MDMS backend projects.

1. Create an empty PostgreSQL database named `mdms_db` owned by a local development login. On this workstation it already exists on port 55432 and the API already has its connection in .NET User Secrets.
2. On a teammate's machine, set `ConnectionStrings__DefaultConnection` in the API process environment or save `ConnectionStrings:DefaultConnection` in the API project's .NET User Secrets. Use the following shape with the local server's actual values.

   ```text
   Host=localhost;Port=5432;Database=mdms_db;Username=YOUR_LOCAL_USER;Password=YOUR_LOCAL_PASSWORD
   ```

3. Install the EF tool if needed, then restore, build, migrate, seed and start the API.

   ```powershell
   dotnet tool install --global dotnet-ef --version 10.0.0
   $env:ASPNETCORE_ENVIRONMENT = 'Development'
   dotnet restore MeterDataManagementSystem.sln
   dotnet build MeterDataManagementSystem.sln --no-restore
   dotnet ef database update --project Backend/MDMS.Infrastructure --startup-project Backend/MDMS.API --no-build
   dotnet run --project Backend/MDMS.API --no-build -- --seed
   dotnet run --project Backend/MDMS.API --no-build --launch-profile http
   ```

The HTTP profile listens at `http://localhost:5046/`. The HTTPS profile uses `https://localhost:7053/` with the local ASP.NET development certificate. The seed command runs once and exits. Calling it again on an established dataset skips insertion.

## MVC integration contract

Configure the MVC typed HttpClient's `ApiSettings:BaseUrl` with the API profile you started. Read the JSON response into page DTOs. List responses contain `items`, `page`, `pageSize`, `totalCount` and `totalPages`. Page numbers start at 1, default size is 20 and maximum size is 100. Empty searches return HTTP 200 with an empty array. Detail requests for absent records in the selected preview return 404. Invalid parameters return 400 with Problem Details.

| Screen | Example GET request |
| --- | --- |
| Customer dashboard and profile | `/api/dashboard/end-user?period=day`, `/api/profile?scope=end-user` |
| Bills and statement details | `/api/bills?status=Paid`, then `/api/bills/{id}` using the returned ID |
| Meter data and comparison | `/api/meters?scope=end-user`, `/api/meters/1001/readings?scope=end-user&interval=hourly`, `/api/meters/1001/usage?scope=end-user&period=week` |
| Customer notifications | `/api/notifications?isRead=false` |
| Zone dashboard and settings | `/api/dashboard/zone?zoneId=1&period=month`, `/api/settings/zone?zoneId=1` |
| Zone customers and devices | `/api/customers?scope=zone`, `/api/customers/101?scope=zone`, `/api/meters?scope=zone&status=Active`, `/api/meters/1001?scope=zone` |
| Zone analytics and alerts | `/api/reports/zone?zoneId=1&meterId=1001`, `/api/alerts?scope=zone&severity=Critical` |
| Enterprise dashboard and zones | `/api/dashboard/enterprise`, `/api/zones`, `/api/zones/1` |
| Enterprise meters and users | `/api/meters?zoneId=2`, `/api/users?role=Admin`, `/api/reports/user-status` |
| Enterprise comparisons, alerts and audits | `/api/reports/enterprise`, `/api/alerts?status=Pending`, `/api/audit-logs?status=Success` |
| Enterprise settings and administrator profiles | `/api/settings/enterprise`, `/api/profile?scope=enterprise`, `/api/profile?scope=zone&zoneId=1` |

Customer **101** is Asha Kapoor, and zone **1** is North Delhi. Role-specific routes default to the appropriate preview. Shared management routes such as `/api/meters` default to enterprise, so send the same explicit scope and selected ID for list and detail calls. The role switcher and query parameters select fictional records. Identity login, session handling, enforced permissions, email delivery and password resets belong to Phase 2. Use this build with local development data.

Readings use UTC. Date filters accept inclusive ISO dates (`YYYY-MM-DD`). A chart point with `consumptionKwh: null` indicates missing observations. User-status years group accounts by the year they joined. Swagger's machine-readable document is at `/swagger/v1/swagger.json`.

## Verify the handoff

With the development API running, execute `python Tests/test_mdms_read_api.py` using Python 3. The suite checks every declared GET route, reconciles statement totals and usage across chart resolutions, verifies preview filtering and exercises error responses. Set `MDMS_API_URL` to test another local API base URL.

See [decisions.md](decisions.md) for the request flow, data model, performance trade-offs and a demonstration using one customer.
