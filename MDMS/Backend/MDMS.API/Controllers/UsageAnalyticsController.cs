using System.ComponentModel.DataAnnotations;
using MDMS.Application.Phase2Contracts;
using MDMS.Application.UsageAnalyticsContracts;
using MDMS.Application.QueryParameters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;


// Legacy Phase 1 read-only endpoints preserved under /api/legacy for Enterprise Admin diagnostics.
[ApiController]
[Authorize(Roles = MdmsRoles.EnterpriseAdmin)]
[Route("api/legacy")]
public sealed class UsageAnalyticsController(IAnalyticsQueries analytics) : ControllerBase
{
    //End user dashboard endpoint
    [HttpGet("dashboard/end-user")]
    public async Task<ActionResult<EndUserDashboardDto>> EndUser([FromQuery] ChartQuery query, CancellationToken ct) =>
        Result(await analytics.EndUserAsync(query.ResolveFixed("end-user"), query, ct));
    //Zone dashboard endpoint
    [HttpGet("dashboard/zone")]
    public async Task<ActionResult<ZoneDashboardDto>> Zone([FromQuery] ChartQuery query, CancellationToken ct) =>
        Result(await analytics.ZoneAsync(query.ResolveFixed("zone"), query, ct));
    //Enterprise dashboard endpoint
    [HttpGet("dashboard/enterprise")]
    public Task<EnterpriseDashboardDto> Enterprise([FromQuery] PreviewQuery query, CancellationToken ct)
    {
        query.ResolveFixed("enterprise");
        return analytics.EnterpriseAsync(ct);
    }

    //Meter dashboard endpoint
    [HttpGet("meters/{id:int}/readings")]
    public async Task<ActionResult<PagedResult<ReadingDto>>> Readings([Range(1, int.MaxValue)] int id,
        [FromQuery] ReadingListQuery query, CancellationToken ct) =>
        Result(await analytics.ReadingsAsync(id, query.Resolve(), query, ct));
    
    //Meter usage comparison endpoint
    [HttpGet("meters/{id:int}/usage")]
    public async Task<ActionResult<UsageComparisonDto>> Usage([Range(1, int.MaxValue)] int id,
        [FromQuery] MeterUsageQuery query, CancellationToken ct) =>
        Result(await analytics.MeterUsageAsync(id, query.Resolve(), query, ct));

    //Reports endpoints
    [HttpGet("reports/zone")]
    public async Task<ActionResult<ZoneReportDto>> ZoneReport([FromQuery] ZoneReportQuery query, CancellationToken ct) =>
        Result(await analytics.ZoneReportAsync(query.ResolveFixed("zone"), query, ct));

    //Reports endpoints
    [HttpGet("reports/enterprise")]
    public Task<EnterpriseReportDto> EnterpriseReport([FromQuery] ReportQuery query, CancellationToken ct)
    {
        query.ResolveFixed("enterprise");
        return analytics.EnterpriseReportAsync(query, ct);
    }

    //Endpoint for user status report
    [HttpGet("reports/user-status")]
    public Task<UserStatusReportDto> UserStatus([FromQuery] PreviewQuery query,
        [FromQuery, Range(1900, 9998)] int? year, CancellationToken ct)
    {
        query.ResolveFixed("enterprise");
        return analytics.UserStatusAsync(year, ct);
    }


    private ActionResult<T> Result<T>(T? value) where T : class =>
        value == null ? NotFound() : Ok(value);
}
