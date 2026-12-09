using System.Globalization;
using System.Text;
using MDMS.Application.MeterManagementContracts;
using MDMS.Application.Phase2Contracts;
using MDMS.Application.QueryParameters;
using MDMS.Application.UsageAnalyticsContracts;
using MDMS.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

namespace MDMS.Infrastructure.Phase2Operations;

public sealed partial class Phase2ManagementService
{
    private const string ImportPolicy = "All-or-nothing transactional import: all rows must pass validation before any record is committed.";

    public async Task<ServiceResult<CsvImportResultDto>> ImportCustomersCsvAsync(
        CallerContext caller, Stream fileStream, string fileName, bool confirm, CancellationToken ct)
    {
        if (!caller.IsZoneAdmin || caller.ZoneId is null)
            return ServiceResult<CsvImportResultDto>.Forbidden("Only Zone Admins can import customers into their assigned zone.");

        var parsed = new List<(int Row, string Name, string Email, string Phone, string Address, string? Error)>();
        using (var parser = new TextFieldParser(fileStream, Encoding.UTF8) { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true })
        {
            parser.SetDelimiters(",");
            if (parser.EndOfData)
                return ServiceResult<CsvImportResultDto>.BadRequest("CSV file is empty.");

            var header = parser.ReadFields() ?? [];
            var required = new[] { "Name", "Email", "Phone", "Address" };
            if (!required.All(h => header.Contains(h, StringComparer.OrdinalIgnoreCase)))
                return ServiceResult<CsvImportResultDto>.BadRequest("Required columns: Name, Email, Phone, Address.");

            int row = 1;
            while (!parser.EndOfData)
            {
                row++;
                var values = parser.ReadFields() ?? [];
                string Get(string key)
                {
                    var idx = Array.FindIndex(header, h => string.Equals(h, key, StringComparison.OrdinalIgnoreCase));
                    return idx >= 0 && idx < values.Length ? values[idx].Trim() : string.Empty;
                }

                var name = Get("Name");
                var email = Get("Email").ToLowerInvariant();
                var phone = Get("Phone");
                var address = Get("Address");

                string? error = null;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
                    error = "Name and a valid email are required.";
                else if (parsed.Any(x => x.Email == email))
                    error = $"Duplicate email in CSV ({email}).";
                else if (await db.Profiles.AnyAsync(u => u.Email.ToLower() == email, ct) || await identity.FindByEmailAsync(email) is not null)
                    error = $"Email already exists in system ({email}).";

                parsed.Add((row, name, email, phone, address, error));
            }
        }

        if (parsed.Count == 0)
            return ServiceResult<CsvImportResultDto>.BadRequest("CSV contains no data rows.");

        var errors = parsed.Where(x => x.Error is not null).Select(x => new CsvRowErrorDto(x.Row, x.Error!)).ToList();
        var previewRows = parsed.Select(x => new CsvPreviewRowDto(x.Row, x.Name, x.Email, x.Phone, x.Address, x.Error)).ToList();
        string? errorCsvBase64 = errors.Count > 0
            ? Convert.ToBase64String(BuildCsvBytes("Row,Error", errors.Select(e => new[] { e.Row.ToString(), e.Error })))
            : null;

        if (!confirm || errors.Count > 0)
        {
            return ServiceResult<CsvImportResultDto>.Ok(new CsvImportResultDto(
                Preview: true,
                TotalRows: parsed.Count,
                ValidRows: parsed.Count - errors.Count,
                InvalidRows: errors.Count,
                Imported: 0,
                Failed: errors.Count,
                ConfirmationRequired: true,
                Policy: ImportPolicy,
                SetupEmailsSent: false,
                SmtpConfigured: emailService.IsConfigured,
                Rows: previewRows,
                Errors: errors,
                ErrorCsvBase64: errorCsvBase64));
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        int sentCount = 0;
        foreach (var item in parsed)
        {
            var account = new IdentityUser<int>
            {
                UserName = item.Email,
                Email = item.Email,
                EmailConfirmed = true,
                LockoutEnabled = true
            };
            var result = await identity.CreateAsync(account, GenerateInitialPassword());
            if (!result.Succeeded)
            {
                await tx.RollbackAsync(ct);
                return ServiceResult<CsvImportResultDto>.BadRequest(
                    $"Import rolled back at row {item.Row}: could not create Identity account.",
                    result.Errors.Select(e => e.Description).ToList());
            }

            await identity.AddToRoleAsync(account, MdmsRoles.Customer);
            var profile = new User
            {
                IdentityUserId = account.Id,
                Name = item.Name,
                Email = item.Email,
                Phone = item.Phone,
                Address = item.Address,
                Role = MdmsRoles.Customer,
                ZoneId = caller.ZoneId.Value,
                IsActive = true,
                JoinedOn = DateOnly.FromDateTime(DateTime.UtcNow)
            };
            db.Profiles.Add(profile);
            await db.SaveChangesAsync(ct);
            db.UserNotificationPreferences.Add(new UserNotificationPreference { UserId = profile.Id, EmailEnabled = true, SmsEnabled = false });

            if (await SendAccountSetupAsync(account, ct))
                sentCount++;
        }

        db.ImportJobs.Add(new ImportJob
        {
            ImportedByUserId = caller.ProfileId,
            ZoneId = caller.ZoneId,
            ImportType = "Customers",
            FileName = string.IsNullOrWhiteSpace(fileName) ? "customers.csv" : Path.GetFileName(fileName),
            TotalRows = parsed.Count,
            ValidRows = parsed.Count,
            InvalidRows = 0,
            Status = "Completed",
            Summary = $"Imported {parsed.Count} customer(s).",
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "CSV import", $"Customers/{parsed.Count}", ct: ct);
        await tx.CommitAsync(ct);

        return ServiceResult<CsvImportResultDto>.Ok(new CsvImportResultDto(
            Preview: false,
            TotalRows: parsed.Count,
            ValidRows: parsed.Count,
            InvalidRows: 0,
            Imported: parsed.Count,
            Failed: 0,
            ConfirmationRequired: false,
            Policy: ImportPolicy,
            SetupEmailsSent: sentCount > 0,
            SmtpConfigured: emailService.IsConfigured,
            Rows: previewRows,
            Errors: [],
            ErrorCsvBase64: null));
    }

    public async Task<ServiceResult<CsvImportResultDto>> ImportMetersCsvAsync(
        CallerContext caller, Stream fileStream, string fileName, bool confirm, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<CsvImportResultDto>.Forbidden();

        var parsed = new List<(int Row, string Number, string OwnerEmail, string Address, DateOnly InstalledOn, string Tariff, int OwnerId, string? Error)>();
        using (var parser = new TextFieldParser(fileStream, Encoding.UTF8) { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true })
        {
            parser.SetDelimiters(",");
            if (parser.EndOfData)
                return ServiceResult<CsvImportResultDto>.BadRequest("CSV file is empty.");

            var header = parser.ReadFields() ?? [];
            var required = new[] { "Number", "OwnerEmail", "Address", "InstalledOn", "TariffCategory" };
            if (!required.All(h => header.Contains(h, StringComparer.OrdinalIgnoreCase)))
                return ServiceResult<CsvImportResultDto>.BadRequest("Required columns: Number, OwnerEmail, Address, InstalledOn, TariffCategory.");

            int row = 1;
            while (!parser.EndOfData)
            {
                row++;
                var values = parser.ReadFields() ?? [];
                string Get(string key)
                {
                    var idx = Array.FindIndex(header, h => string.Equals(h, key, StringComparison.OrdinalIgnoreCase));
                    return idx >= 0 && idx < values.Length ? values[idx].Trim() : string.Empty;
                }

                var number = Get("Number");
                var ownerEmail = Get("OwnerEmail").ToLowerInvariant();
                var address = Get("Address");
                var installedRaw = Get("InstalledOn");
                var tariff = Get("TariffCategory");
                var validDate = DateOnly.TryParse(installedRaw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var installedOn);

                string? error = null;
                int ownerId = 0;

                if (string.IsNullOrWhiteSpace(number) || string.IsNullOrWhiteSpace(address) || string.IsNullOrWhiteSpace(tariff) || !validDate)
                {
                    error = "Number, Address, TariffCategory, and a valid InstalledOn (yyyy-MM-dd) are required.";
                }
                else if (parsed.Any(x => string.Equals(x.Number, number, StringComparison.OrdinalIgnoreCase)))
                {
                    error = $"Duplicate meter number in CSV ({number}).";
                }
                else if (await db.Meters.AnyAsync(m => m.Number.ToLower() == number.ToLower(), ct))
                {
                    error = $"Meter number already exists ({number}).";
                }
                else
                {
                    var owner = await db.Profiles.AsNoTracking()
                        .SingleOrDefaultAsync(u => u.Email.ToLower() == ownerEmail && u.Role == MdmsRoles.Customer, ct);
                    if (owner is null)
                        error = $"Customer email not found ({ownerEmail}).";
                    else if (!caller.IsEnterprise && owner.ZoneId != caller.ZoneId)
                        error = $"Customer ({ownerEmail}) belongs to another zone.";
                    else
                        ownerId = owner.Id;
                }

                parsed.Add((row, number, ownerEmail, address, installedOn, tariff, ownerId, error));
            }
        }

        if (parsed.Count == 0)
            return ServiceResult<CsvImportResultDto>.BadRequest("CSV contains no data rows.");

        var errors = parsed.Where(x => x.Error is not null).Select(x => new CsvRowErrorDto(x.Row, x.Error!)).ToList();
        var previewRows = parsed.Select(x => new CsvPreviewRowDto(x.Row, x.Number, x.OwnerEmail, x.Tariff, x.InstalledOn == default ? "" : x.InstalledOn.ToString("yyyy-MM-dd"), x.Error)).ToList();
        string? errorCsvBase64 = errors.Count > 0
            ? Convert.ToBase64String(BuildCsvBytes("Row,Error", errors.Select(e => new[] { e.Row.ToString(), e.Error })))
            : null;

        if (!confirm || errors.Count > 0)
        {
            return ServiceResult<CsvImportResultDto>.Ok(new CsvImportResultDto(
                Preview: true,
                TotalRows: parsed.Count,
                ValidRows: parsed.Count - errors.Count,
                InvalidRows: errors.Count,
                Imported: 0,
                Failed: errors.Count,
                ConfirmationRequired: true,
                Policy: ImportPolicy,
                SetupEmailsSent: false,
                SmtpConfigured: emailService.IsConfigured,
                Rows: previewRows,
                Errors: errors,
                ErrorCsvBase64: errorCsvBase64));
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        foreach (var item in parsed)
        {
            db.Meters.Add(new Meter
            {
                Number = item.Number,
                OwnerId = item.OwnerId,
                Address = item.Address,
                InstalledOn = item.InstalledOn,
                TariffCategory = item.Tariff,
                IsActive = true
            });
        }

        await db.SaveChangesAsync(ct);
        db.ImportJobs.Add(new ImportJob
        {
            ImportedByUserId = caller.ProfileId,
            ZoneId = caller.ZoneId,
            ImportType = "Meters",
            FileName = string.IsNullOrWhiteSpace(fileName) ? "meters.csv" : Path.GetFileName(fileName),
            TotalRows = parsed.Count,
            ValidRows = parsed.Count,
            InvalidRows = 0,
            Status = "Completed",
            Summary = $"Imported {parsed.Count} meter(s).",
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "CSV import", $"Meters/{parsed.Count}", ct: ct);
        await tx.CommitAsync(ct);

        return ServiceResult<CsvImportResultDto>.Ok(new CsvImportResultDto(
            Preview: false,
            TotalRows: parsed.Count,
            ValidRows: parsed.Count,
            InvalidRows: 0,
            Imported: parsed.Count,
            Failed: 0,
            ConfirmationRequired: false,
            Policy: ImportPolicy,
            SetupEmailsSent: false,
            SmtpConfigured: emailService.IsConfigured,
            Rows: previewRows,
            Errors: [],
            ErrorCsvBase64: null));
    }

    public async Task<ServiceResult<IReadOnlyList<MeterListItemDto>>> GetMyMetersAsync(CallerContext caller, CancellationToken ct)
    {
        if (!caller.IsCustomer)
            return ServiceResult<IReadOnlyList<MeterListItemDto>>.Forbidden();

        var items = await db.Meters.AsNoTracking()
            .Include(m => m.Owner).ThenInclude(o => o.Zone)
            .Where(m => m.OwnerId == caller.ProfileId)
            .OrderBy(m => m.Number)
            .Select(m => new MeterListItemDto(
                m.Id, m.Number, m.OwnerId, m.Owner.Name, m.Owner.Email, m.Owner.ZoneId,
                m.Owner.Zone != null ? m.Owner.Zone.Name : null, m.Address, m.IsActive, m.InstalledOn, m.TariffCategory, m.LastReading))
            .ToListAsync(ct);

        return ServiceResult<IReadOnlyList<MeterListItemDto>>.Ok(items);
    }

    public async Task<ServiceResult<PagedResult<BillDto>>> GetMyBillsAsync(
        CallerContext caller, string? search, string? status, string? month, int page, int pageSize, string sortBy, bool descending, CancellationToken ct)
    {
        if (!caller.IsCustomer)
            return ServiceResult<PagedResult<BillDto>>.Forbidden();

        var q = db.Bills.AsNoTracking().Where(b => b.CustomerId == caller.ProfileId);
        if (!string.IsNullOrWhiteSpace(status))
            q = q.Where(b => b.Status.ToLower() == status.Trim().ToLower());
        if (!string.IsNullOrWhiteSpace(month) && DateOnly.TryParseExact(month.Trim() + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var monthDate))
            q = q.Where(b => b.Month == monthDate);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            int.TryParse(term, out var idSearch);
            q = q.Where(b => b.Id == idSearch || b.Status.ToLower().Contains(term));
        }

        var total = await q.CountAsync(ct);
        IOrderedQueryable<Bill> ordered = ((sortBy ?? "month").ToLowerInvariant(), descending) switch
        {
            ("amount", false) => q.OrderBy(b => b.Amount),
            ("amount", true) => q.OrderByDescending(b => b.Amount),
            ("duedate", false) => q.OrderBy(b => b.DueDate),
            ("duedate", true) => q.OrderByDescending(b => b.DueDate),
            ("status", false) => q.OrderBy(b => b.Status),
            ("status", true) => q.OrderByDescending(b => b.Status),
            ("month", false) => q.OrderBy(b => b.Month),
            _ => q.OrderByDescending(b => b.Month)
        };

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var items = await ordered.ThenByDescending(b => b.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(b => new BillDto(b.Id, b.CustomerId, b.Month, b.Amount, b.DueDate, b.Status, b.PaidOn))
            .ToListAsync(ct);

        return ServiceResult<PagedResult<BillDto>>.Ok(new PagedResult<BillDto>(items, safePage, safeSize, total));
    }

    public async Task<ServiceResult<BillDetailsDto>> GetMyBillAsync(CallerContext caller, int id, CancellationToken ct)
    {
        if (!caller.IsCustomer)
            return ServiceResult<BillDetailsDto>.Forbidden();

        var bill = await db.Bills.AsNoTracking().Include(b => b.Days).SingleOrDefaultAsync(b => b.Id == id, ct);
        if (bill is null)
            return ServiceResult<BillDetailsDto>.NotFound();
        if (bill.CustomerId != caller.ProfileId)
            return ServiceResult<BillDetailsDto>.Forbidden();

        var dto = new BillDto(bill.Id, bill.CustomerId, bill.Month, bill.Amount, bill.DueDate, bill.Status, bill.PaidOn);
        var days = bill.Days.OrderBy(d => d.Date).Select(d => new BillDayDto(d.Date, d.Reading, d.Consumption, d.Cost)).ToList();
        return ServiceResult<BillDetailsDto>.Ok(new BillDetailsDto(dto, days));
    }

    public async Task<ServiceResult<PagedResult<ScopedBillDto>>> GetBillsAsync(
        CallerContext caller, string? search, string? status, string? month, int? zoneId, int? customerId, int page, int pageSize, string sortBy, bool descending, CancellationToken ct)
    {
        var q = db.Bills.AsNoTracking().Include(b => b.Customer).ThenInclude(c => c.Zone).AsQueryable();
        if (caller.IsCustomer)
        {
            q = q.Where(b => b.CustomerId == caller.ProfileId);
        }
        else if (caller.IsZoneAdmin)
        {
            if (caller.ZoneId is null)
                return ServiceResult<PagedResult<ScopedBillDto>>.Forbidden();
            if (zoneId.HasValue && zoneId.Value != caller.ZoneId.Value)
                return ServiceResult<PagedResult<ScopedBillDto>>.Forbidden("Zone Admin cannot query bills in another zone.");
            q = q.Where(b => b.Customer.ZoneId == caller.ZoneId.Value);
        }
        else if (caller.IsEnterprise)
        {
            if (zoneId.HasValue)
                q = q.Where(b => b.Customer.ZoneId == zoneId.Value);
        }
        else
        {
            return ServiceResult<PagedResult<ScopedBillDto>>.Forbidden();
        }

        if (customerId.HasValue)
        {
            if (caller.IsCustomer && customerId.Value != caller.ProfileId)
                return ServiceResult<PagedResult<ScopedBillDto>>.Forbidden("Cannot view another customer's bills.");
            q = q.Where(b => b.CustomerId == customerId.Value);
        }
        if (!string.IsNullOrWhiteSpace(status))
            q = q.Where(b => b.Status.ToLower() == status.Trim().ToLower());
        if (!string.IsNullOrWhiteSpace(month) && DateOnly.TryParseExact(month.Trim() + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var monthDate))
            q = q.Where(b => b.Month == monthDate);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            int.TryParse(term, out var idSearch);
            q = q.Where(b => b.Id == idSearch || b.Status.ToLower().Contains(term) || b.Customer.Name.ToLower().Contains(term) || b.Customer.Email.ToLower().Contains(term));
        }

        var total = await q.CountAsync(ct);
        IOrderedQueryable<Bill> ordered = ((sortBy ?? "month").ToLowerInvariant(), descending) switch
        {
            ("customer", false) => q.OrderBy(b => b.Customer.Name),
            ("customer", true) => q.OrderByDescending(b => b.Customer.Name),
            ("amount", false) => q.OrderBy(b => b.Amount),
            ("amount", true) => q.OrderByDescending(b => b.Amount),
            ("duedate", false) => q.OrderBy(b => b.DueDate),
            ("duedate", true) => q.OrderByDescending(b => b.DueDate),
            ("status", false) => q.OrderBy(b => b.Status),
            ("status", true) => q.OrderByDescending(b => b.Status),
            ("month", false) => q.OrderBy(b => b.Month),
            _ => q.OrderByDescending(b => b.Month)
        };

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var items = await ordered.ThenByDescending(b => b.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(b => new ScopedBillDto(
                b.Id, b.CustomerId, b.Customer.Name, b.Customer.Email,
                b.Customer.ZoneId, b.Customer.Zone != null ? b.Customer.Zone.Name : null,
                b.Month, b.Amount, b.DueDate, b.Status, b.PaidOn))
            .ToListAsync(ct);

        return ServiceResult<PagedResult<ScopedBillDto>>.Ok(new PagedResult<ScopedBillDto>(items, safePage, safeSize, total));
    }

    public async Task<ServiceResult<BillDetailsDto>> GetBillAsync(CallerContext caller, int id, CancellationToken ct)
    {
        var bill = await db.Bills.AsNoTracking().Include(b => b.Customer).Include(b => b.Days).SingleOrDefaultAsync(b => b.Id == id, ct);
        if (bill is null)
            return ServiceResult<BillDetailsDto>.NotFound();
        if (caller.IsCustomer && bill.CustomerId != caller.ProfileId)
            return ServiceResult<BillDetailsDto>.Forbidden();
        if (caller.IsZoneAdmin && bill.Customer.ZoneId != caller.ZoneId)
            return ServiceResult<BillDetailsDto>.Forbidden();

        var dto = new BillDto(bill.Id, bill.CustomerId, bill.Month, bill.Amount, bill.DueDate, bill.Status, bill.PaidOn);
        var days = bill.Days.OrderBy(d => d.Date).Select(d => new BillDayDto(d.Date, d.Reading, d.Consumption, d.Cost)).ToList();
        return ServiceResult<BillDetailsDto>.Ok(new BillDetailsDto(dto, days));
    }

    public async Task<ServiceResult<FileDownloadDto>> GetBillPdfAsync(CallerContext caller, int id, CancellationToken ct)
    {
        var bill = await db.Bills.AsNoTracking().Include(x => x.Customer).ThenInclude(c => c.Zone).Include(x => x.Days).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (bill is null)
            return ServiceResult<FileDownloadDto>.NotFound();
        if (caller.IsCustomer && bill.CustomerId != caller.ProfileId)
            return ServiceResult<FileDownloadDto>.Forbidden();
        if (caller.IsZoneAdmin && bill.Customer.ZoneId != caller.ZoneId)
            return ServiceResult<FileDownloadDto>.Forbidden();

        var lines = new List<string>
        {
            $"Bill ID: #{bill.Id}",
            $"Customer: {bill.Customer.Name} ({bill.Customer.Email})",
            $"Zone: {bill.Customer.Zone?.Name ?? "N/A"}",
            $"Statement Period: {bill.Month:yyyy-MM}",
            $"Total Amount: INR {bill.Amount:N2}",
            $"Status: {bill.Status}",
            $"Due Date: {bill.DueDate:yyyy-MM-dd}",
            bill.PaidOn.HasValue ? $"Paid On: {bill.PaidOn.Value:yyyy-MM-dd}" : "Paid On: Not yet settled",
            string.Empty,
            "Daily Breakdown (Persisted Phase 1/2 Records):",
            "Date       | Reading (kWh) | Consumption (kWh) | Amount (INR)"
        };
        lines.AddRange(bill.Days.OrderBy(d => d.Date).Select(d =>
            $"{d.Date:yyyy-MM-dd} | {d.Reading,13:N2} | {d.Consumption,17:N2} | INR {d.Cost:N2}"));

        var bytes = PdfDocumentBuilder.Create("MDMS Electricity Statement", lines);
        return ServiceResult<FileDownloadDto>.Ok(new FileDownloadDto(bytes, "application/pdf", $"mdms-bill-{bill.Id}.pdf"));
    }

    public async Task<ServiceResult<PagedResult<AlertDto>>> GetAlertsAsync(
        CallerContext caller, string? search, string? severity, string? status, int? zoneId, int page, int pageSize, string sortBy, bool descending, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<PagedResult<AlertDto>>.Forbidden();

        var q = db.Alerts.AsNoTracking().Include(a => a.Zone)
            .Where(a => caller.IsEnterprise || a.ZoneId == caller.ZoneId);
        if (caller.IsEnterprise && zoneId.HasValue)
            q = q.Where(a => a.ZoneId == zoneId.Value);
        if (!string.IsNullOrWhiteSpace(severity))
            q = q.Where(a => a.Severity.ToLower() == severity.Trim().ToLower());
        if (!string.IsNullOrWhiteSpace(status))
            q = q.Where(a => a.Status.ToLower() == status.Trim().ToLower());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            q = q.Where(a => a.Message.ToLower().Contains(term) || a.Type.ToLower().Contains(term) || a.Zone.Name.ToLower().Contains(term));
        }

        var total = await q.CountAsync(ct);
        IOrderedQueryable<Alert> ordered = ((sortBy ?? "timestamp").ToLowerInvariant(), descending) switch
        {
            ("severity", false) => q.OrderBy(a => a.Severity == "Critical" ? 3 : a.Severity == "Warning" ? 2 : 1),
            ("severity", true) => q.OrderByDescending(a => a.Severity == "Critical" ? 3 : a.Severity == "Warning" ? 2 : 1),
            ("status", false) => q.OrderBy(a => a.Status),
            ("status", true) => q.OrderByDescending(a => a.Status),
            ("timestamp", false) => q.OrderBy(a => a.Timestamp),
            _ => q.OrderByDescending(a => a.Timestamp)
        };

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var items = await ordered.ThenByDescending(a => a.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(a => new AlertDto(a.Id, a.ZoneId, a.Zone.Name, a.Type, a.Severity, a.Status, a.Message, a.Timestamp))
            .ToListAsync(ct);

        return ServiceResult<PagedResult<AlertDto>>.Ok(new PagedResult<AlertDto>(items, safePage, safeSize, total));
    }

    private IQueryable<AuditLog> BuildAuditQuery(string? search, int? userId, string? actionFilter, string? resource, string? status, DateOnly? from, DateOnly? to)
    {
        var q = db.AuditLogs.AsNoTracking().Include(l => l.User).AsQueryable();
        if (userId.HasValue)
            q = q.Where(l => l.UserId == userId.Value);
        if (!string.IsNullOrWhiteSpace(actionFilter))
        {
            var a = actionFilter.Trim().ToLowerInvariant();
            q = q.Where(l => l.Action.ToLower().Contains(a));
        }
        if (!string.IsNullOrWhiteSpace(resource))
        {
            var r = resource.Trim().ToLowerInvariant();
            q = q.Where(l => l.Resource.ToLower().Contains(r));
        }
        if (!string.IsNullOrWhiteSpace(status))
            q = q.Where(l => l.Status.ToLower() == status.Trim().ToLower());
        if (from.HasValue)
            q = q.Where(l => l.Timestamp >= UsageWindow.Midnight(from.Value));
        if (to.HasValue && to.Value < DateOnly.MaxValue)
            q = q.Where(l => l.Timestamp < UsageWindow.Midnight(to.Value.AddDays(1)));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            q = q.Where(l => l.User.Name.ToLower().Contains(term) || l.Action.ToLower().Contains(term) || l.Resource.ToLower().Contains(term));
        }
        return q;
    }

    public async Task<ServiceResult<PagedResult<AuditLogDto>>> GetAuditLogsAsync(
        CallerContext caller, string? search, int? userId, string? actionFilter, string? resource, string? status, DateOnly? from, DateOnly? to, int page, int pageSize, string sortBy, bool descending, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<PagedResult<AuditLogDto>>.Forbidden();
        if (from.HasValue && to.HasValue && from > to)
            return ServiceResult<PagedResult<AuditLogDto>>.BadRequest("From date must be on or before To date.");

        var q = BuildAuditQuery(search, userId, actionFilter, resource, status, from, to);
        var total = await q.CountAsync(ct);
        IOrderedQueryable<AuditLog> ordered = ((sortBy ?? "timestamp").ToLowerInvariant(), descending) switch
        {
            ("user", false) => q.OrderBy(l => l.User.Name),
            ("user", true) => q.OrderByDescending(l => l.User.Name),
            ("action", false) => q.OrderBy(l => l.Action),
            ("action", true) => q.OrderByDescending(l => l.Action),
            ("status", false) => q.OrderBy(l => l.Status),
            ("status", true) => q.OrderByDescending(l => l.Status),
            ("timestamp", false) => q.OrderBy(l => l.Timestamp),
            _ => q.OrderByDescending(l => l.Timestamp)
        };

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var items = await ordered.ThenByDescending(l => l.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(l => new AuditLogDto(l.Id, l.UserId, l.User.Name, l.Action, l.Resource, l.Status, l.Timestamp))
            .ToListAsync(ct);

        return ServiceResult<PagedResult<AuditLogDto>>.Ok(new PagedResult<AuditLogDto>(items, safePage, safeSize, total));
    }

    public async Task<ServiceResult<FileDownloadDto>> ExportAuditLogsCsvAsync(
        CallerContext caller, string? search, int? userId, string? actionFilter, string? resource, string? status, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<FileDownloadDto>.Forbidden();
        if (from.HasValue && to.HasValue && from > to)
            return ServiceResult<FileDownloadDto>.BadRequest("From date must be on or before To date.");

        var rows = await BuildAuditQuery(search, userId, actionFilter, resource, status, from, to)
            .OrderByDescending(x => x.Timestamp)
            .Take(10000)
            .Select(x => new[]
            {
                x.Id.ToString(),
                x.UserId.ToString(),
                x.User.Name,
                x.Action,
                x.Resource,
                x.Status,
                x.Timestamp.ToString("O")
            })
            .ToListAsync(ct);

        var bytes = BuildCsvBytes("AuditId,UserId,UserName,Action,Resource,Status,TimestampUtc", rows);
        return ServiceResult<FileDownloadDto>.Ok(new FileDownloadDto(bytes, "text/csv", "mdms-audit-logs.csv"));
    }

    public async Task<ServiceResult<FileDownloadDto>> ExportAuditLogsPdfAsync(
        CallerContext caller, string? search, int? userId, string? actionFilter, string? resource, string? status, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<FileDownloadDto>.Forbidden();
        if (from.HasValue && to.HasValue && from > to)
            return ServiceResult<FileDownloadDto>.BadRequest("From date must be on or before To date.");

        var rows = await BuildAuditQuery(search, userId, actionFilter, resource, status, from, to)
            .OrderByDescending(x => x.Timestamp)
            .Take(500)
            .Select(x => new { x.Timestamp, UserName = x.User.Name, x.Action, x.Resource, x.Status })
            .ToListAsync(ct);

        var lines = new List<string>
        {
            $"Filter Range: {(from.HasValue ? from.Value.ToString("yyyy-MM-dd") : "Any")} to {(to.HasValue ? to.Value.ToString("yyyy-MM-dd") : "Any")}",
            $"Total Exported Records: {rows.Count}",
            string.Empty,
            "Timestamp (UTC)      | User | Action | Resource | Status"
        };
        lines.AddRange(rows.Select(x => $"{x.Timestamp:yyyy-MM-dd HH:mm:ss} | {x.UserName} | {x.Action} | {x.Resource} | {x.Status}"));

        var bytes = PdfDocumentBuilder.Create("MDMS Audit Logs Report", lines);
        return ServiceResult<FileDownloadDto>.Ok(new FileDownloadDto(bytes, "application/pdf", "mdms-audit-logs.pdf"));
    }

    private async Task<ServiceResult<(DateOnly Start, DateOnly End, int? EffectiveZoneId, string? ZoneName, string? MeterNumber, IQueryable<MeterReading> Readings)>> PrepareConsumptionQueryAsync(
        CallerContext caller, DateOnly? from, DateOnly? to, int? meterId, int? zoneId, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<(DateOnly, DateOnly, int?, string?, string?, IQueryable<MeterReading>)>.Forbidden();

        int? effectiveZoneId = caller.IsEnterprise ? zoneId : caller.ZoneId;
        if (caller.IsZoneAdmin && caller.ZoneId is null)
            return ServiceResult<(DateOnly, DateOnly, int?, string?, string?, IQueryable<MeterReading>)>.Forbidden();

        string? zoneName = null;
        if (effectiveZoneId.HasValue)
        {
            zoneName = await db.Zones.AsNoTracking().Where(z => z.Id == effectiveZoneId.Value).Select(z => z.Name).SingleOrDefaultAsync(ct);
            if (zoneName is null)
                return ServiceResult<(DateOnly, DateOnly, int?, string?, string?, IQueryable<MeterReading>)>.NotFound("Zone not found.");
        }

        string? meterNumber = null;
        if (meterId.HasValue)
        {
            var meter = await db.Meters.AsNoTracking().Include(m => m.Owner).SingleOrDefaultAsync(m => m.Id == meterId.Value, ct);
            if (meter is null)
                return ServiceResult<(DateOnly, DateOnly, int?, string?, string?, IQueryable<MeterReading>)>.NotFound("Meter not found.");
            if (!caller.IsEnterprise && meter.Owner.ZoneId != caller.ZoneId)
                return ServiceResult<(DateOnly, DateOnly, int?, string?, string?, IQueryable<MeterReading>)>.Forbidden("Meter belongs to another zone.");
            if (effectiveZoneId.HasValue && meter.Owner.ZoneId != effectiveZoneId.Value)
                return ServiceResult<(DateOnly, DateOnly, int?, string?, string?, IQueryable<MeterReading>)>.BadRequest("Meter does not belong to the selected zone.");
            meterNumber = meter.Number;
        }

        var dailyLatest = db.MeterReadings.AsNoTracking().Where(r => r.Interval == "Daily");
        if (effectiveZoneId.HasValue)
            dailyLatest = dailyLatest.Where(r => r.Meter.Owner.ZoneId == effectiveZoneId.Value);
        if (meterId.HasValue)
            dailyLatest = dailyLatest.Where(r => r.MeterId == meterId.Value);

        var latestTimestamp = await dailyLatest.MaxAsync(r => (DateTime?)r.Timestamp, ct);
        var latestDay = latestTimestamp.HasValue ? DateOnly.FromDateTime(latestTimestamp.Value) : DateOnly.FromDateTime(DateTime.UtcNow);
        var (start, end) = UsageWindow.DateRange(from, to, latestDay);

        var readings = db.MeterReadings.AsNoTracking();
        if (effectiveZoneId.HasValue)
            readings = readings.Where(r => r.Meter.Owner.ZoneId == effectiveZoneId.Value);
        if (meterId.HasValue)
            readings = readings.Where(r => r.MeterId == meterId.Value);

        return ServiceResult<(DateOnly, DateOnly, int?, string?, string?, IQueryable<MeterReading>)>.Ok((start, end, effectiveZoneId, zoneName, meterNumber, readings));
    }

    public async Task<ServiceResult<ConsumptionReportResponseDto>> GetConsumptionReportAsync(
        CallerContext caller, DateOnly? from, DateOnly? to, int? meterId, int? zoneId, string? period, CancellationToken ct)
    {
        var prep = await PrepareConsumptionQueryAsync(caller, from, to, meterId, zoneId, ct);
        if (!prep.Succeeded)
            return ServiceResult<ConsumptionReportResponseDto>.Forbidden(prep.ErrorMessage ?? "Error") with { StatusCode = prep.StatusCode };

        var (start, end, effectiveZoneId, zoneName, meterNumber, readings) = prep.Value;
        var startUtc = UsageWindow.Midnight(start);
        var endUtc = UsageWindow.Midnight(end.AddDays(1));

        var dailyRows = await readings
            .Where(r => r.Interval == "Daily" && r.Timestamp >= startUtc && r.Timestamp < endUtc)
            .GroupBy(r => r.Timestamp.Date)
            .OrderBy(g => g.Key)
            .Select(g => new UsageDayDto(DateOnly.FromDateTime(g.Key), g.Sum(r => r.Consumption), g.Select(r => r.MeterId).Distinct().Count()))
            .ToListAsync(ct);

        var normalizedPeriod = UsageWindow.ParsePeriod(period, "week", "day", "week", "month", "year");
        var window = UsageWindow.Create(normalizedPeriod, end);
        var interval = window.IsHourly ? "Hourly" : "Daily";
        var seriesRows = await readings
            .Where(r => r.Interval == interval && r.Timestamp >= window.StartUtc && r.Timestamp < window.EndExclusiveUtc)
            .Select(r => new { r.Timestamp, r.Consumption })
            .ToListAsync(ct);
        var grouped = seriesRows
            .GroupBy(r => window.Slot(r.Timestamp, r.Timestamp.Hour))
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Consumption));
        var series = window.Series(grouped);

        return ServiceResult<ConsumptionReportResponseDto>.Ok(new ConsumptionReportResponseDto(
            start, end, effectiveZoneId, zoneName, meterId, meterNumber, normalizedPeriod,
            dailyRows.Sum(d => d.ConsumptionKwh), dailyRows, series.Points));
    }

    public async Task<ServiceResult<FileDownloadDto>> ExportConsumptionCsvAsync(
        CallerContext caller, DateOnly? from, DateOnly? to, int? meterId, int? zoneId, string? period, CancellationToken ct)
    {
        var report = await GetConsumptionReportAsync(caller, from, to, meterId, zoneId, period ?? "week", ct);
        if (!report.Succeeded)
            return ServiceResult<FileDownloadDto>.Forbidden(report.ErrorMessage ?? "Error") with { StatusCode = report.StatusCode };

        var r = report.Value!;
        var rows = r.Daily.Select(d => new[]
        {
            d.Date.ToString("yyyy-MM-dd"),
            r.ZoneName ?? "All Permitted Zones",
            r.MeterNumber ?? "All Permitted Meters",
            d.MetersReporting.ToString(),
            d.ConsumptionKwh.ToString("0.###")
        });
        var bytes = BuildCsvBytes("Date,Zone,Meter,MetersReporting,ConsumptionKwh", rows);
        return ServiceResult<FileDownloadDto>.Ok(new FileDownloadDto(bytes, "text/csv", "mdms-consumption-report.csv"));
    }

    public async Task<ServiceResult<FileDownloadDto>> ExportConsumptionPdfAsync(
        CallerContext caller, DateOnly? from, DateOnly? to, int? meterId, int? zoneId, string? period, CancellationToken ct)
    {
        var report = await GetConsumptionReportAsync(caller, from, to, meterId, zoneId, period ?? "week", ct);
        if (!report.Succeeded)
            return ServiceResult<FileDownloadDto>.Forbidden(report.ErrorMessage ?? "Error") with { StatusCode = report.StatusCode };

        var r = report.Value!;
        var lines = new List<string>
        {
            $"Date Range: {r.From:yyyy-MM-dd} to {r.To:yyyy-MM-dd} (Aggregation: {r.Period})",
            $"Zone Scope: {r.ZoneName ?? "All Permitted Zones"}",
            $"Meter Scope: {r.MeterNumber ?? "All Permitted Meters"}",
            $"Total Consumption: {r.TotalConsumption:N2} kWh",
            string.Empty,
            "Period Breakdown:",
            "Bucket / Label | Consumption (kWh)"
        };
        lines.AddRange(r.Series.Select(p => $"{p.Label,-18} | {(p.ConsumptionKwh ?? 0m),14:N2}"));
        lines.Add(string.Empty);
        lines.Add("Daily Breakdown:");
        lines.Add("Date       | Meters Reporting | Consumption (kWh)");
        lines.AddRange(r.Daily.Select(d => $"{d.Date:yyyy-MM-dd} | {d.MetersReporting,16} | {d.ConsumptionKwh,17:N2}"));

        var bytes = PdfDocumentBuilder.Create("MDMS Consumption Report", lines);
        return ServiceResult<FileDownloadDto>.Ok(new FileDownloadDto(bytes, "application/pdf", "mdms-consumption-report.pdf"));
    }

    public async Task<ServiceResult<EnterpriseReportResponseDto>> GetEnterpriseReportAsync(
        CallerContext caller, DateOnly? from, DateOnly? to, int? year, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<EnterpriseReportResponseDto>.Forbidden();

        var comparison = await analytics.EnterpriseReportAsync(new ReportQuery { From = from, To = to }, ct);
        var userStatus = await analytics.UserStatusAsync(year, ct);

        var zoneCounts = await db.Zones.AsNoTracking()
            .OrderBy(z => z.Name)
            .Select(z => new
            {
                z.Id,
                z.Name,
                Customers = db.Profiles.Count(u => u.ZoneId == z.Id && u.Role == MdmsRoles.Customer),
                ActiveMeters = db.Meters.Count(m => m.Owner.ZoneId == z.Id && m.IsActive)
            })
            .ToListAsync(ct);

        var zones = zoneCounts.Select(z =>
        {
            var match = comparison.Zones.FirstOrDefault(c => c.ZoneId == z.Id);
            return new EnterpriseZoneReportRowDto(
                z.Id, z.Name, z.Customers, z.ActiveMeters,
                match?.CurrentKwh ?? 0m, match?.PreviousKwh ?? 0m);
        }).ToList();

        return ServiceResult<EnterpriseReportResponseDto>.Ok(new EnterpriseReportResponseDto(
            comparison.From,
            comparison.To,
            comparison.PreviousFrom,
            comparison.PreviousTo,
            await db.Profiles.CountAsync(u => u.Role == MdmsRoles.Customer, ct),
            await db.Profiles.CountAsync(u => u.IsActive, ct),
            await db.Profiles.CountAsync(u => !u.IsActive, ct),
            zones.Sum(z => z.Consumption),
            zones,
            userStatus));
    }

    public async Task<ServiceResult<FileDownloadDto>> ExportEnterpriseReportCsvAsync(
        CallerContext caller, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var report = await GetEnterpriseReportAsync(caller, from, to, null, ct);
        if (!report.Succeeded)
            return ServiceResult<FileDownloadDto>.Forbidden(report.ErrorMessage ?? "Error") with { StatusCode = report.StatusCode };

        var r = report.Value!;
        var rows = r.Zones.Select(z => new[]
        {
            z.Id.ToString(),
            z.Name,
            z.Customers.ToString(),
            z.ActiveMeters.ToString(),
            z.Consumption.ToString("0.###"),
            z.PreviousConsumption.ToString("0.###")
        });
        var bytes = BuildCsvBytes("ZoneId,ZoneName,Customers,ActiveMeters,CurrentPeriodKwh,PreviousPeriodKwh", rows);
        return ServiceResult<FileDownloadDto>.Ok(new FileDownloadDto(bytes, "text/csv", "mdms-enterprise-comparison.csv"));
    }

    public async Task<ServiceResult<FileDownloadDto>> ExportEnterpriseReportPdfAsync(
        CallerContext caller, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var report = await GetEnterpriseReportAsync(caller, from, to, null, ct);
        if (!report.Succeeded)
            return ServiceResult<FileDownloadDto>.Forbidden(report.ErrorMessage ?? "Error") with { StatusCode = report.StatusCode };

        var r = report.Value!;
        var lines = new List<string>
        {
            $"Current Period: {r.From:yyyy-MM-dd} to {r.To:yyyy-MM-dd}",
            $"Previous Period: {r.PreviousFrom:yyyy-MM-dd} to {r.PreviousTo:yyyy-MM-dd}",
            $"Total Customers: {r.TotalCustomers} | Active Users: {r.ActiveUsers} | Inactive Users: {r.InactiveUsers}",
            $"Total Organisation Consumption: {r.TotalConsumption:N2} kWh",
            string.Empty,
            "Zone | Customers | Active Meters | Current kWh | Previous kWh"
        };
        lines.AddRange(r.Zones.Select(z => $"{z.Name} | {z.Customers} | {z.ActiveMeters} | {z.Consumption:N2} | {z.PreviousConsumption:N2}"));

        var bytes = PdfDocumentBuilder.Create("MDMS Enterprise Zone Comparison Report", lines);
        return ServiceResult<FileDownloadDto>.Ok(new FileDownloadDto(bytes, "application/pdf", "mdms-enterprise-comparison.pdf"));
    }
}
