# MDMS – Member 3: Analytics & Dashboard

Standalone ASP.NET Core MVC frontend module for the Analytics & Dashboard responsibility.

## Included
- Role-preview dashboards: End-user, Zone Admin and Enterprise Admin.
- KPI/stat cards and Chart.js consumption and bill-status charts.
- Week/Month/Year chart range selector.
- Reports & Analytics page with zone comparison chart.
- Alerts & Notifications page with All/Unread filters and severity styling.
- Responsive sidebar, role switcher, notification indicator and light/dark theme.
- Typed `HttpClient` service for the read-only dashboard and alerts endpoints.
- Clearly labelled preview data when the API is unavailable.

## Important Phase 1 alignment
The supplied MDMS Phase 1 brief explicitly excludes Google Maps integration (Phase 2). The map area is therefore a labelled placeholder, not a fake map. Phase 1 is read-only: no alert creation, notification sending, payment, CRUD or database writes are implemented. The brief also requires dashboard data to come through Backend GET APIs.

## Run
Requires the .NET 8 SDK (or change TargetFramework to the team's selected SDK).

```powershell
cd MDMS.Web
dotnet restore
dotnet run
```

Open the URL printed by `dotnet run`.

## Backend connection
Edit `appsettings.json`:
```json
{
  "ApiSettings": {
    "BaseUrl": "https://localhost:7001/"
  }
}
```
Replace the example with the actual Backend API URL. The frontend calls:
- `GET /api/dashboard/end-user`
- `GET /api/dashboard/zone`
- `GET /api/dashboard/enterprise`
- `GET /api/alerts`

Expected dashboard JSON fields match `Models/AnalyticsModels.cs`. Alerts are expected as a JSON array matching `AlertVm`. Adjust DTO mapping in `Services/ApiClient/DashboardApiClient.cs` if the Backend uses a different response contract.

## Role preview
Use the role links in the sidebar, or append:
- `?role=end-user`
- `?role=zone`
- `?role=enterprise`

This is a demo switcher only, not authentication or authorisation.

## Integration into the team's existing frontend
Copy the `Controllers`, `Models`, `Services`, `Views/Analytics`, `wwwroot/css/site.css`, and `wwwroot/js/site.js` files into the existing `Frontend/MDMS.Web` project. Merge the `Program.cs` HttpClient registration and route setup rather than replacing your team's existing startup configuration. Keep only one shared `_Layout.cshtml`; merge its nav items if another member owns the application shell.

## Notes
Chart.js is loaded from jsDelivr CDN. An internet connection is required for chart rendering unless the library is hosted locally.

## Authentication and utility screens (Phase 1)
The app opens at `/login`. The login, forgot-password, check-email, reset-password, password-updated, access-denied and maintenance screens are UI prototypes. Temporary role-preview links lead to the analytics dashboard. No real credential verification, session, access control, email sending or password update is performed; these belong to Phase 2.
