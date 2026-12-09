using MDMS.Web.Services.ApiClient;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize]
public sealed class Phase3Controller(Phase3ApiClient api) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Billing(CancellationToken ct)
    {
        ViewBag.Bills = await api.GetBillsAsync(ct);
        ViewBag.Meters = await api.GetMetersAsync(ct);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateBill(int meterId, string billingPeriod, CancellationToken ct)
    {
        var (ok, error) = await api.GenerateBillAsync(meterId, billingPeriod, ct);
        TempData[ok ? "Success" : "Error"] = ok
            ? $"Bill generated for period {billingPeriod}."
            : (error ?? "Failed to generate bill.");
        return RedirectToAction(nameof(Billing));
    }

    [HttpGet]
    public async Task<IActionResult> Pay(int billId, CancellationToken ct)
    {
        var bills = await api.GetBillsAsync(ct);
        var bill = bills.FirstOrDefault(b => b.Id == billId);
        if (bill is null)
        {
            TempData["Error"] = "Bill not found.";
            return RedirectToAction(nameof(Billing));
        }
        ViewBag.Bill = bill;
        ViewBag.Payments = await api.GetBillPaymentsAsync(billId, ct);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(int billId, string paymentMethod, bool simulateFailure = false, CancellationToken ct = default)
    {
        var (ok, tx, error) = await api.MockPayAsync(billId, paymentMethod, simulateFailure, ct);
        if (ok && tx is not null)
        {
            TempData[tx.Status == "Succeeded" ? "Success" : "Error"] =
                $"Payment {tx.Status} (Ref: {tx.ReferenceNumber}, Method: {tx.PaymentMethod}, Amount: INR {tx.Amount:F2}). Bill is now {tx.BillStatus}.";
        }
        else
        {
            TempData["Error"] = error ?? "Payment failed.";
        }
        return RedirectToAction(nameof(Pay), new { billId });
    }

    [HttpGet]
    public async Task<IActionResult> Alerts(CancellationToken ct)
    {
        ViewBag.Alerts = await api.GetAlertsAsync(ct);
        return View();
    }

    [Authorize(Roles = "EnterpriseAdmin,ZoneAdmin")]
    [HttpGet]
    public async Task<IActionResult> BulkCommands(CancellationToken ct)
    {
        ViewBag.Meters = await api.GetMetersAsync(ct);
        return View();
    }

    [Authorize(Roles = "EnterpriseAdmin,ZoneAdmin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkCommands(string commandType, List<int> meterIds, CancellationToken ct)
    {
        var (ok, summary, error) = await api.CreateBulkCommandAsync(commandType, meterIds, ct);
        if (!ok || summary is null)
        {
            TempData["Error"] = error ?? "Failed to submit bulk command.";
            return RedirectToAction(nameof(BulkCommands));
        }
        return RedirectToAction(nameof(BulkCommandStatus), new { requestId = summary.Id });
    }

    [Authorize(Roles = "EnterpriseAdmin,ZoneAdmin")]
    [HttpGet]
    public async Task<IActionResult> BulkCommandStatus(int requestId, CancellationToken ct)
    {
        var summary = await api.GetBulkCommandAsync(requestId, ct);
        if (summary is null)
        {
            TempData["Error"] = "Bulk command request not found.";
            return RedirectToAction(nameof(BulkCommands));
        }
        ViewBag.Summary = summary;
        ViewBag.Commands = await api.GetBulkCommandItemsAsync(requestId, ct);
        return View();
    }
}
