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
public sealed class MeterDirectoryController(IMeterManagementQueries queries) : ControllerBase
{
    [HttpGet("zones")]
    public Task<PagedResult<ZoneDto>> GetZones([FromQuery] StatusPageQuery query, CancellationToken ct) =>
        queries.GetZonesAsync(query, ct);

    [HttpGet("zones/{id}")]
    public async Task<ActionResult<ZoneDto>> GetZone(
        [FromRoute, Range(1, int.MaxValue)] int id, [FromQuery] PreviewQuery query, CancellationToken ct)
    {
        var result = await queries.GetZoneAsync(id, query, ct);
        return result == null ? NotFound() : Ok(result);
    }

    [HttpGet("customers")]
    public Task<PagedResult<UserDto>> GetCustomers([FromQuery] StatusPageQuery query, CancellationToken ct) =>
        queries.GetCustomersAsync(query, ct);

    [HttpGet("customers/{id}")]
    public async Task<ActionResult<CustomerDetailsDto>> GetCustomer(
        [FromRoute, Range(1, int.MaxValue)] int id, [FromQuery] PreviewQuery query, CancellationToken ct)
    {
        var result = await queries.GetCustomerAsync(id, query, ct);
        return result == null ? NotFound() : Ok(result);
    }

    [HttpGet("users")]
    public Task<PagedResult<UserDto>> GetUsers([FromQuery] UserPageQuery query, CancellationToken ct) =>
        queries.GetUsersAsync(query, ct);

    [HttpGet("meters")]
    public Task<PagedResult<MeterDto>> GetMeters([FromQuery] StatusPageQuery query, CancellationToken ct) =>
        queries.GetMetersAsync(query, ct);

    [HttpGet("meters/{id}")]
    public async Task<ActionResult<MeterDto>> GetMeter(
        [FromRoute, Range(1, int.MaxValue)] int id, [FromQuery] PreviewQuery query, CancellationToken ct)
    {
        var result = await queries.GetMeterAsync(id, query, ct);
        return result == null ? NotFound() : Ok(result);
    }
}
