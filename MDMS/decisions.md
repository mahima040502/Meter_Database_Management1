# How the Phase 1 backend works

## Follow one customer

The solution filename spells out Meter Data Management System. Under `Backend`, the four project names follow the architecture used in the project brief. Within those projects, folder names describe what you are opening. For example, to trace a bill, open `Controllers/BillingAndProfileController.cs` in API, `MeterManagementContracts/MeterManagementDtos.cs` in Application, then `MeterManagementQueries/BillingProfileAndSettingsQueries.cs` in Infrastructure. These names help a teammate follow the request. Renaming source files has no effect on the SQL issued, indexes used or number of database calls.

Asha Kapoor has two meters in North Delhi. When her bills page opens, the MVC application calls `GET /api/bills?customerId=101`. The API controller passes the request to the Application query interface. The Infrastructure implementation asks PostgreSQL for her bills in month order. It returns the requested page as JSON. When she opens one bill, a second call to `GET /api/bills/{id}?customerId=101` returns that statement and its daily breakdown.

That division gives each teammate a place to work. Domain defines a bill and its relationships. Application defines the request and response types the team agrees on. Infrastructure contains the database queries, migrations and generator. API connects those implementations to HTTP routes, validates incoming requests and translates failures into predictable responses. MVC only needs the base URL and the JSON contract.

## Why the schema looks this way

Each meter points to exactly one customer. Its zone comes from that customer, so the meter and owner always agree on location. PostgreSQL checks the owner's role and requires every customer to have a zone. This costs a join for zone-level meter queries and removes a second zone value that could become inconsistent. A filtered unique index also limits each zone to one assigned zone administrator.

Bills store one statement per customer and issue month. For example, a December statement contains November's daily lines. The fixture stores the amount, consumption, status and payment date so printing, outstanding balances and payment history all use the same records. Asha's two meters contribute to one customer statement.

## Why lists and charts use different queries

| Decision | Effect on the application |
| --- | --- |
| Filter, sort and page in PostgreSQL | The API transfers at most 100 rows per list request. A separate count lets MVC render page controls. Deep offset pages cost more to scan, which is acceptable for the phase's dataset. |
| Project into response DTOs with tracking disabled | EF reads the columns needed by the page and avoids keeping editable copies of each returned entity in memory. |
| Index readings by meter, interval and time | Meter history can find a bounded time range. Another index on interval and time supports reports across meters. Both indexes add work during the initial data load. |
| Keep hourly and daily observations distinguishable | A day chart uses hourly samples. Longer charts sum daily samples. The same electricity contributes once to each chart. Missing samples appear as gaps. |
| Aggregate readings before returning a chart | PostgreSQL groups readings by time or zone. MVC receives chart points instead of thousands of raw records. |
| Run the seed separately from API startup | Normal requests only read. The seed writes one customer's history at a time to limit tracked objects. A transaction makes the snapshot atomic, and a transaction-scoped lock serializes simultaneous seed runs. |

## Security in this phase

The API exposes GET routes for synthetic business data. A preview scope controls which rows appear on screen and is freely selectable. Phase 2 must obtain the caller's identity from a verified session and enforce customer, zone and enterprise permissions on the server before this API serves real customer data.

The local PostgreSQL login owns the project database and uses a generated password stored in .NET User Secrets. The API validates IDs, page sizes, filter names and sort choices before querying. Unexpected failures produce a trace ID for diagnosis. Profile and settings expose seeded email preferences. Password and email actions are UI prototypes for this phase.

## A short walkthrough for the presentation

1. Open `/api/customers/101?scope=zone`. Follow the two meter numbers in Asha's record.
2. Open `/api/meters/1001/usage?scope=end-user&period=day` to compare two sets of hourly observations. Open `/api/dashboard/end-user?period=day` to see the customer's combined usage.
3. Open `/api/dashboard/zone?zoneId=1` and then `/api/dashboard/enterprise`. The first summarizes North Delhi. The second compares all four zones.
4. In Swagger, request `/api/meters` with `pageSize=101` to demonstrate a validation response. Request a North Delhi meter with the South Delhi preview to demonstrate scoped detail lookup.

The seeded snapshot ends on the day before its first installation. Charts default to the latest observation. Calendar-based dashboard cards refer to the current UTC month, so a snapshot kept into a later month can show an empty current bill or usage card.
