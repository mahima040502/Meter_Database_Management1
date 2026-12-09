using System.ComponentModel.DataAnnotations;
using MDMS.Application.Phase2Contracts;
using MDMS.Application.QueryParameters;
using MDMS.Application.MeterManagementContracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;


// Legacy Phase 1 read-only endpoints preserved under /api/legacy for Enterprise Admin diagnostics.
[ApiController]
[Authorize(Roles = MdmsRoles.EnterpriseAdmin)]
[Route("api/legacy")]
public sealed class BillingAndProfileController(IMeterManagementQueries queries) : ControllerBase
{
    [HttpGet("bills")]
    public Task<PagedResult<BillDto>> GetBills([FromQuery] BillPageQuery query, CancellationToken ct) =>
        queries.GetBillsAsync(query, ct);

    [HttpGet("bills/{id}")]
    public async Task<ActionResult<BillDetailsDto>> GetBill(
        [FromRoute, Range(1, int.MaxValue)] int id, [FromQuery] PreviewQuery query, CancellationToken ct)
    {
        var result = await queries.GetBillAsync(id, query, ct);
        return result == null ? NotFound() : Ok(result);
    }

    [HttpGet("profile")]
    public async Task<ActionResult<ProfileDto>> GetProfile(
        [FromQuery] PreviewQuery query, CancellationToken ct)
    {
        var result = await queries.GetProfileAsync(query, ct);
        return result == null ? NotFound() : Ok(result);
    }

    [HttpGet("settings/zone")]
    public async Task<ActionResult<ZoneSettingsDto>> GetZoneSettings(
        [FromQuery] PreviewQuery query, CancellationToken ct)
    {
        var result = await queries.GetZoneSettingsAsync(query, ct);
        return result == null ? NotFound() : Ok(result);
    }

    [HttpGet("settings/enterprise")]
    public async Task<ActionResult<EnterpriseSettingsDto>> GetEnterpriseSettings(
        [FromQuery] PreviewQuery query, CancellationToken ct)
    {
        var result = await queries.GetEnterpriseSettingsAsync(query, ct);
        return result == null ? NotFound() : Ok(result);
    }
}
