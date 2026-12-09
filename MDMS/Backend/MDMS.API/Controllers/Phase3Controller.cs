using System.Security.Claims;
using MDMS.Application.Phase2Contracts;
using MDMS.Application.Phase3Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize]
[Route("api/phase3")]
public sealed class Phase3Controller(
    IPhase3BillingService billingService,
    IMockPaymentService paymentService,
    IPhase3AlertService alertService,
    IBulkCommandService bulkCommandService) : ControllerBase
{
    private CallerContext Caller()
    {
        int profileId = int.TryParse(User.FindFirstValue("profile_id"), out var id) ? id : 0;
        int? zoneId = int.TryParse(User.FindFirstValue("zone_id"), out var zid) ? zid : null;
        string role = User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
        return new CallerContext(profileId, role, zoneId);
    }

    private IActionResult ToActionResult<T>(ServiceResult<T> result)
    {
        if (result.Succeeded)
        {
            return result.StatusCode switch
            {
                201 => StatusCode(201, result.Value),
                204 => NoContent(),
                _ => Ok(result.Value)
            };
        }

        return result.StatusCode switch
        {
            401 => Unauthorized(new { message = result.ErrorMessage ?? "Unauthorized." }),
            403 => StatusCode(403, new { message = result.ErrorMessage ?? "Forbidden." }),
            404 => NotFound(new { message = result.ErrorMessage ?? "Record not found." }),
            409 => Conflict(new { message = result.ErrorMessage ?? "Conflict." }),
            _ => BadRequest(new { message = result.ErrorMessage ?? "Validation failed.", errors = result.Errors })
        };
    }

    [HttpPost("billing/generate")]
    public async Task<IActionResult> GenerateBill([FromBody] GenerateBillRequest request, CancellationToken ct) =>
        ToActionResult(await billingService.GenerateBillAsync(Caller(), request, ct));

    [HttpGet("bills")]
    public async Task<IActionResult> GetBills(CancellationToken ct) =>
        ToActionResult(await billingService.GetBillsAsync(Caller(), ct));

    [HttpPost("bills/{id:int}/payments/mock")]
    public async Task<IActionResult> MockPay([FromRoute] int id, [FromBody] MockPaymentRequest request, CancellationToken ct) =>
        ToActionResult(await paymentService.ProcessMockPaymentAsync(Caller(), id, request, ct));

    [HttpGet("bills/{id:int}/payments")]
    public async Task<IActionResult> GetBillPayments([FromRoute] int id, CancellationToken ct) =>
        ToActionResult(await paymentService.GetPaymentsForBillAsync(Caller(), id, ct));

    [HttpGet("alerts")]
    public async Task<IActionResult> GetAlerts(CancellationToken ct) =>
        ToActionResult(await alertService.GetAlertsAsync(Caller(), ct));

    [Authorize(Roles = $"{MdmsRoles.EnterpriseAdmin},{MdmsRoles.ZoneAdmin}")]
    [HttpPost("meter-commands/bulk")]
    public async Task<IActionResult> CreateBulkCommand([FromBody] BulkCommandCreateRequest request, CancellationToken ct) =>
        ToActionResult(await bulkCommandService.CreateBulkCommandAsync(Caller(), request, ct));

    [Authorize(Roles = $"{MdmsRoles.EnterpriseAdmin},{MdmsRoles.ZoneAdmin}")]
    [HttpGet("meter-commands/{requestId:int}")]
    public async Task<IActionResult> GetBulkCommand([FromRoute] int requestId, CancellationToken ct) =>
        ToActionResult(await bulkCommandService.GetBulkCommandAsync(Caller(), requestId, ct));

    [Authorize(Roles = $"{MdmsRoles.EnterpriseAdmin},{MdmsRoles.ZoneAdmin}")]
    [HttpGet("meter-commands/{requestId:int}/commands")]
    public async Task<IActionResult> GetBulkCommandItems([FromRoute] int requestId, CancellationToken ct) =>
        ToActionResult(await bulkCommandService.GetBulkCommandItemsAsync(Caller(), requestId, ct));
}
