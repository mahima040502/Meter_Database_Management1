// using System.Net.Http.Json;
// using System.Text.Json;

// namespace MDMS.Web.Services.ApiClient;

// public sealed record Phase3BillItem(
//     int Id,
//     int? MeterId,
//     string MeterNumber,
//     int CustomerId,
//     string BillingPeriod,
//     decimal OpeningReading,
//     decimal ClosingReading,
//     decimal Consumption,
//     decimal TariffPerKwh,
//     decimal Amount,
//     string Status,
//     DateTime CreatedAt,
//     DateOnly? PaidOn);

// public sealed record PaymentTxItem(
//     int Id,
//     int BillId,
//     string ReferenceNumber,
//     decimal Amount,
//     string PaymentMethod,
//     string Status,
//     DateTime Timestamp,
//     string BillStatus);

// public sealed record HighConsumptionAlertItem(
//     int Id,
//     int? MeterId,
//     string MeterNumber,
//     int ZoneId,
//     decimal? Consumption,
//     decimal? Threshold,
//     string? BillingPeriod,
//     string Message,
//     string Status,
//     DateTime CreatedAt);

// public sealed record BulkCommandSummary(
//     int Id,
//     string CommandType,
//     int RequestedByUserId,
//     int TotalMeters,
//     string Status,
//     DateTime CreatedAt,
//     int PendingCount,
//     int QueuedCount,
//     int ProcessingCount,
//     int SucceededCount,
//     int FailedCount);

// public sealed record MeterCommandItem(
//     int Id,
//     int BulkCommandRequestId,
//     int MeterId,
//     string MeterNumber,
//     string CommandType,
//     string Status,
//     string? ResultPayload,
//     int RetryCount,
//     DateTime UpdatedAt);

// public sealed record MeterOptionItem(int Id, string Number, string Address);

// public sealed class Phase3ApiClient(HttpClient http)
// {
//     private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

//     // public async Task<List<Phase3BillItem>> GetBillsAsync(CancellationToken ct = default)
//     // {
//     //     var res = await http.GetAsync("api/bills", ct);
//     //     if (!res.IsSuccessStatusCode) return [];
//     //     return await res.Content.ReadFromJsonAsync<List<Phase3BillItem>>(JsonOpts, ct) ?? [];
//     // }

//     public async Task<List<Phase3BillItem>> GetBillsAsync(CancellationToken ct = default)
//     {
//         var res = await http.GetAsync("api/bills", ct);
//         var body = await res.Content.ReadAsStringAsync(ct);

//         Console.WriteLine("BILLS API STATUS: " + res.StatusCode);
//         Console.WriteLine("BILLS API RESPONSE: " + body);

//         if (!res.IsSuccessStatusCode)
//             return [];

//         return JsonSerializer.Deserialize<List<Phase3BillItem>>(body, JsonOpts) ?? [];
//     }
//     public async Task<(bool Ok, string? Error)> GenerateBillAsync(int meterId, string billingPeriod, CancellationToken ct = default)
//     {
//         var res = await http.PostAsJsonAsync("api/billing/generate", new { meterId, billingPeriod }, ct);
//         if (res.IsSuccessStatusCode) return (true, null);
//         var body = await res.Content.ReadAsStringAsync(ct);
//         return (false, ExtractMessage(body, res.ReasonPhrase));
//     }

//     public async Task<(bool Ok, PaymentTxItem? Tx, string? Error)> MockPayAsync(int billId, string paymentMethod, bool simulateFailure, CancellationToken ct = default)
//     {
//         var res = await http.PostAsJsonAsync($"api/bills/{billId}/payments/mock", new { paymentMethod, simulateFailure }, ct);
//         if (res.IsSuccessStatusCode)
//         {
//             var tx = await res.Content.ReadFromJsonAsync<PaymentTxItem>(JsonOpts, ct);
//             return (true, tx, null);
//         }
//         var body = await res.Content.ReadAsStringAsync(ct);
//         return (false, null, ExtractMessage(body, res.ReasonPhrase));
//     }

//     public async Task<List<PaymentTxItem>> GetBillPaymentsAsync(int billId, CancellationToken ct = default)
//     {
//         var res = await http.GetAsync($"api/bills/{billId}/payments", ct);
//         if (!res.IsSuccessStatusCode) return [];
//         return await res.Content.ReadFromJsonAsync<List<PaymentTxItem>>(JsonOpts, ct) ?? [];
//     }

//     public async Task<List<HighConsumptionAlertItem>> GetAlertsAsync(CancellationToken ct = default)
//     {
//         var res = await http.GetAsync("api/alerts", ct);
//         if (!res.IsSuccessStatusCode) return [];
//         return await res.Content.ReadFromJsonAsync<List<HighConsumptionAlertItem>>(JsonOpts, ct) ?? [];
//     }

//     public async Task<(bool Ok, BulkCommandSummary? Summary, string? Error)> CreateBulkCommandAsync(string commandType, List<int> meterIds, CancellationToken ct = default)
//     {
//         var res = await http.PostAsJsonAsync("api/meter-commands/bulk", new { commandType, meterIds }, ct);
//         if (res.IsSuccessStatusCode)
//         {
//             var summary = await res.Content.ReadFromJsonAsync<BulkCommandSummary>(JsonOpts, ct);
//             return (true, summary, null);
//         }
//         var body = await res.Content.ReadAsStringAsync(ct);
//         return (false, null, ExtractMessage(body, res.ReasonPhrase));
//     }

//     public async Task<BulkCommandSummary?> GetBulkCommandAsync(int requestId, CancellationToken ct = default)
//     {
//         var res = await http.GetAsync($"api/meter-commands/{requestId}", ct);
//         if (!res.IsSuccessStatusCode) return null;
//         return await res.Content.ReadFromJsonAsync<BulkCommandSummary>(JsonOpts, ct);
//     }

//     public async Task<List<MeterCommandItem>> GetBulkCommandItemsAsync(int requestId, CancellationToken ct = default)
//     {
//         var res = await http.GetAsync($"api/meter-commands/{requestId}/commands", ct);
//         if (!res.IsSuccessStatusCode) return [];
//         return await res.Content.ReadFromJsonAsync<List<MeterCommandItem>>(JsonOpts, ct) ?? [];
//     }

//     public async Task<List<MeterOptionItem>> GetMetersAsync(CancellationToken ct = default)
//     {
//         var res = await http.GetAsync("api/meters?page=1&pageSize=100", ct);
//         if (!res.IsSuccessStatusCode) return [];
//         using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
//         var list = new List<MeterOptionItem>();
//         if (doc.RootElement.TryGetProperty("items", out var items))
//         {
//             foreach (var item in items.EnumerateArray())
//             {
//                 var id = item.TryGetProperty("id", out var idEl) ? idEl.GetInt32() : 0;
//                 var num = item.TryGetProperty("number", out var numEl) ? numEl.GetString() ?? "" : "";
//                 var addr = item.TryGetProperty("address", out var addrEl) ? addrEl.GetString() ?? "" : "";
//                 if (id > 0) list.Add(new MeterOptionItem(id, num, addr));
//             }
//         }
//         return list;
//     }

//     private static string ExtractMessage(string body, string? fallback)
//     {
//         try
//         {
//             using var doc = JsonDocument.Parse(body);
//             if (doc.RootElement.TryGetProperty("message", out var msg))
//                 return msg.GetString() ?? fallback ?? "Request failed.";
//         }
//         catch { }
//         return string.IsNullOrWhiteSpace(body) ? (fallback ?? "Request failed.") : body;
//     }
// }



using System.Net.Http.Json;
using System.Text.Json;

namespace MDMS.Web.Services.ApiClient;

public sealed record Phase3BillItem(
    int Id,
    int? MeterId,
    string MeterNumber,
    int CustomerId,
    string BillingPeriod,
    decimal OpeningReading,
    decimal ClosingReading,
    decimal Consumption,
    decimal TariffPerKwh,
    decimal Amount,
    string Status,
    DateTime CreatedAt,
    DateOnly? PaidOn);

public sealed record PaymentTxItem(
    int Id,
    int BillId,
    string ReferenceNumber,
    decimal Amount,
    string PaymentMethod,
    string Status,
    DateTime Timestamp,
    string BillStatus);

public sealed record HighConsumptionAlertItem(
    int Id,
    int? MeterId,
    string MeterNumber,
    int ZoneId,
    decimal? Consumption,
    decimal? Threshold,
    string? BillingPeriod,
    string Message,
    string Status,
    DateTime CreatedAt);

public sealed record BulkCommandSummary(
    int Id,
    string CommandType,
    int RequestedByUserId,
    int TotalMeters,
    string Status,
    DateTime CreatedAt,
    int PendingCount,
    int QueuedCount,
    int ProcessingCount,
    int SucceededCount,
    int FailedCount);

public sealed record MeterCommandItem(
    int Id,
    int BulkCommandRequestId,
    int MeterId,
    string MeterNumber,
    string CommandType,
    string Status,
    string? ResultPayload,
    int RetryCount,
    DateTime UpdatedAt);

public sealed record MeterOptionItem(
    int Id,
    string Number,
    string Address);

public sealed class Phase3ApiClient(HttpClient http)
{
    private static readonly JsonSerializerOptions JsonOpts =
        new(JsonSerializerDefaults.Web);

    // GET BILLS
    public async Task<List<Phase3BillItem>> GetBillsAsync(
        CancellationToken ct = default)
    {
        var res = await http.GetAsync("api/phase3/bills", ct);

        if (!res.IsSuccessStatusCode)
            return [];

        return await res.Content.ReadFromJsonAsync<List<Phase3BillItem>>(
            JsonOpts, ct) ?? [];
    }

    // GENERATE BILL
    public async Task<(bool Ok, string? Error)> GenerateBillAsync(
        int meterId,
        string billingPeriod,
        CancellationToken ct = default)
    {
        var res = await http.PostAsJsonAsync(
            "api/phase3/billing/generate",
            new { meterId, billingPeriod },
            ct);

        if (res.IsSuccessStatusCode)
            return (true, null);

        var body = await res.Content.ReadAsStringAsync(ct);

        return (false, ExtractMessage(body, res.ReasonPhrase));
    }

    // MOCK PAYMENT
    public async Task<(bool Ok, PaymentTxItem? Tx, string? Error)> MockPayAsync(
        int billId,
        string paymentMethod,
        bool simulateFailure,
        CancellationToken ct = default)
    {
        var res = await http.PostAsJsonAsync(
            $"api/phase3/bills/{billId}/payments/mock",
            new { paymentMethod, simulateFailure },
            ct);

        if (res.IsSuccessStatusCode)
        {
            var tx = await res.Content.ReadFromJsonAsync<PaymentTxItem>(
                JsonOpts, ct);

            return (true, tx, null);
        }

        var body = await res.Content.ReadAsStringAsync(ct);

        return (false, null, ExtractMessage(body, res.ReasonPhrase));
    }

    // PAYMENT HISTORY
    public async Task<List<PaymentTxItem>> GetBillPaymentsAsync(
        int billId,
        CancellationToken ct = default)
    {
        var res = await http.GetAsync(
            $"api/phase3/bills/{billId}/payments", ct);

        if (!res.IsSuccessStatusCode)
            return [];

        return await res.Content.ReadFromJsonAsync<List<PaymentTxItem>>(
            JsonOpts, ct) ?? [];
    }

    // ALERTS
    public async Task<List<HighConsumptionAlertItem>> GetAlertsAsync(
        CancellationToken ct = default)
    {
        var res = await http.GetAsync("api/phase3/alerts", ct);

        if (!res.IsSuccessStatusCode)
            return [];

        return await res.Content.ReadFromJsonAsync<List<HighConsumptionAlertItem>>(
            JsonOpts, ct) ?? [];
    }

    // CREATE BULK COMMAND
    public async Task<(bool Ok, BulkCommandSummary? Summary, string? Error)>
        CreateBulkCommandAsync(
            string commandType,
            List<int> meterIds,
            CancellationToken ct = default)
    {
        var res = await http.PostAsJsonAsync(
            "api/phase3/meter-commands/bulk",
            new { commandType, meterIds },
            ct);

        if (res.IsSuccessStatusCode)
        {
            var summary =
                await res.Content.ReadFromJsonAsync<BulkCommandSummary>(
                    JsonOpts, ct);

            return (true, summary, null);
        }

        var body = await res.Content.ReadAsStringAsync(ct);

        return (false, null, ExtractMessage(body, res.ReasonPhrase));
    }

    // GET BULK COMMAND
    public async Task<BulkCommandSummary?> GetBulkCommandAsync(
        int requestId,
        CancellationToken ct = default)
    {
        var res = await http.GetAsync(
            $"api/phase3/meter-commands/{requestId}", ct);

        if (!res.IsSuccessStatusCode)
            return null;

        return await res.Content.ReadFromJsonAsync<BulkCommandSummary>(
            JsonOpts, ct);
    }

    // GET BULK COMMAND ITEMS
    public async Task<List<MeterCommandItem>> GetBulkCommandItemsAsync(
        int requestId,
        CancellationToken ct = default)
    {
        var res = await http.GetAsync(
            $"api/phase3/meter-commands/{requestId}/commands", ct);

        if (!res.IsSuccessStatusCode)
            return [];

        return await res.Content.ReadFromJsonAsync<List<MeterCommandItem>>(
            JsonOpts, ct) ?? [];
    }

    // GET METERS
    public async Task<List<MeterOptionItem>> GetMetersAsync(
        CancellationToken ct = default)
    {
        var res = await http.GetAsync(
            "api/meters?page=1&pageSize=100", ct);

        if (!res.IsSuccessStatusCode)
            return [];

        using var doc = await JsonDocument.ParseAsync(
            await res.Content.ReadAsStreamAsync(ct),
            cancellationToken: ct);

        var list = new List<MeterOptionItem>();

        if (doc.RootElement.TryGetProperty("items", out var items))
        {
            foreach (var item in items.EnumerateArray())
            {
                var id = item.TryGetProperty("id", out var idEl)
                    ? idEl.GetInt32() : 0;

                var num = item.TryGetProperty("number", out var numEl)
                    ? numEl.GetString() ?? "" : "";

                var addr = item.TryGetProperty("address", out var addrEl)
                    ? addrEl.GetString() ?? "" : "";

                if (id > 0)
                    list.Add(new MeterOptionItem(id, num, addr));
            }
        }

        return list;
    }

    // ERROR MESSAGE
    private static string ExtractMessage(string body, string? fallback)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);

            if (doc.RootElement.TryGetProperty("message", out var msg))
                return msg.GetString() ?? fallback ?? "Request failed.";
        }
        catch { }

        return string.IsNullOrWhiteSpace(body)
            ? fallback ?? "Request failed."
            : body;
    }
}
