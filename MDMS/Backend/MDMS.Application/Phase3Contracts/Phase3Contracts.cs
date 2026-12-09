using MDMS.Application.Phase2Contracts;

namespace MDMS.Application.Phase3Contracts;

public sealed class BillingSettings
{
    public const string SectionName = "Billing";
    public decimal FixedTariffPerKwh { get; set; } = 5.0m;
    public decimal HighConsumptionThresholdKwh { get; set; } = 200.0m;
}

public sealed record GenerateBillRequest(int MeterId, string BillingPeriod);

public sealed record Phase3BillDto(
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

public sealed record MockPaymentRequest(string PaymentMethod, bool SimulateFailure = false);

public sealed record PaymentTransactionDto(
    int Id,
    int BillId,
    string ReferenceNumber,
    decimal Amount,
    string PaymentMethod,
    string Status,
    DateTime Timestamp,
    string BillStatus);

public sealed record HighConsumptionAlertDto(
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

public sealed record BulkCommandCreateRequest(string CommandType, List<int> MeterIds);

public sealed record BulkCommandRequestDto(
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

public sealed record MeterCommandDto(
    int Id,
    int BulkCommandRequestId,
    int MeterId,
    string MeterNumber,
    string CommandType,
    string Status,
    string? ResultPayload,
    int RetryCount,
    DateTime UpdatedAt);

public sealed record MeterCommandMessage(int MeterCommandId, int BulkCommandRequestId, int MeterId, string CommandType);

public interface IPhase3BillingService
{
    Task<ServiceResult<Phase3BillDto>> GenerateBillAsync(CallerContext caller, GenerateBillRequest request, CancellationToken ct = default);
    Task<ServiceResult<List<Phase3BillDto>>> GetBillsAsync(CallerContext caller, CancellationToken ct = default);
}

public interface IMockPaymentService
{
    Task<ServiceResult<PaymentTransactionDto>> ProcessMockPaymentAsync(CallerContext caller, int billId, MockPaymentRequest request, CancellationToken ct = default);
    Task<ServiceResult<List<PaymentTransactionDto>>> GetPaymentsForBillAsync(CallerContext caller, int billId, CancellationToken ct = default);
}

public interface IPhase3AlertService
{
    Task<ServiceResult<List<HighConsumptionAlertDto>>> GetAlertsAsync(CallerContext caller, CancellationToken ct = default);
}

public interface IBulkCommandService
{
    Task<ServiceResult<BulkCommandRequestDto>> CreateBulkCommandAsync(CallerContext caller, BulkCommandCreateRequest request, CancellationToken ct = default);
    Task<ServiceResult<BulkCommandRequestDto>> GetBulkCommandAsync(CallerContext caller, int requestId, CancellationToken ct = default);
    Task<ServiceResult<List<MeterCommandDto>>> GetBulkCommandItemsAsync(CallerContext caller, int requestId, CancellationToken ct = default);
}

public interface IRabbitMqCommandPublisher
{
    Task PublishAsync(MeterCommandMessage message, CancellationToken ct = default);
}
