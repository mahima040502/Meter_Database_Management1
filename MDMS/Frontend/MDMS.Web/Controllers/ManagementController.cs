using System.Security.Claims;
using MDMS.Web.Models;
using MDMS.Web.Services.ApiClient;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize]
public sealed class ManagementController(ManagementApiClient api, AuthApiClient authApi) : Controller
{
    private string CurrentRoleKey() => User.FindFirstValue(ClaimTypes.Role) switch
    {
        "Customer" => "end-user",
        "ZoneAdmin" => "zone",
        _ => "enterprise"
    };

    private string BasePrefix() => CurrentRoleKey() switch
    {
        "end-user" => "/user",
        "zone" => "/zone",
        _ => "/enterprise"
    };

    private void SetContext(string active)
    {
        ViewBag.RoleKey = CurrentRoleKey();
        ViewBag.Active = active;
    }

    // ==================== ZONE MANAGEMENT (Enterprise Admin) ====================
    [Authorize(Roles = "EnterpriseAdmin")]
    [HttpGet("/enterprise/zones")]
    public async Task<IActionResult> Zones(
        [FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] string sortBy = "name", [FromQuery] bool descending = false,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 15, CancellationToken ct = default)
    {
        SetContext("Zone Management");
        var qs = $"search={Uri.EscapeDataString(search ?? "")}&status={Uri.EscapeDataString(status ?? "")}&sortBy={Uri.EscapeDataString(sortBy)}&descending={descending}&page={page}&pageSize={pageSize}";
        var res = await api.GetAsync<PagedDto<ZoneItemVm>>($"api/zones?{qs}", ct);
        var admins = await api.GetAsync<PagedDto<UserItemVm>>("api/users?role=ZoneAdmin&page=1&pageSize=100", ct);

        ViewBag.Search = search;
        ViewBag.Status = status;
        ViewBag.SortBy = sortBy;
        ViewBag.Descending = descending;
        ViewBag.Error = res.Error;
        ViewBag.ZoneAdmins = admins.Data?.Items ?? [];
        return View("Zones", res.Data ?? new PagedDto<ZoneItemVm>([], page, pageSize, 0));
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [HttpGet("/enterprise/zones/new")]
    public async Task<IActionResult> CreateZoneForm(CancellationToken ct = default)
    {
        SetContext("Zone Management");
        var admins = await api.GetAsync<PagedDto<UserItemVm>>("api/users?role=ZoneAdmin&page=1&pageSize=100", ct);
        ViewBag.UnassignedAdmins = (admins.Data?.Items ?? []).Where(a => a.ZoneId is null).ToList();
        return View("ZoneForm", new ZoneFormModel { IsActive = true });
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/enterprise/zones/new")]
    public async Task<IActionResult> CreateZone(ZoneFormModel model, CancellationToken ct = default)
    {
        SetContext("Zone Management");
        if (!ModelState.IsValid)
        {
            var admins = await api.GetAsync<PagedDto<UserItemVm>>("api/users?role=ZoneAdmin&page=1&pageSize=100", ct);
            ViewBag.UnassignedAdmins = (admins.Data?.Items ?? []).Where(a => a.ZoneId is null).ToList();
            return View("ZoneForm", model);
        }

        var res = await api.PostJsonAsync<object, ZoneItemVm>("api/zones", new
        {
            model.Name, model.Location, model.Pincode, model.Description, model.IsActive,
            model.Latitude, model.Longitude, model.AdminId
        }, ct);

        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.Error ?? "Could not create zone.");
            var admins = await api.GetAsync<PagedDto<UserItemVm>>("api/users?role=ZoneAdmin&page=1&pageSize=100", ct);
            ViewBag.UnassignedAdmins = (admins.Data?.Items ?? []).Where(a => a.ZoneId is null).ToList();
            return View("ZoneForm", model);
        }

        TempData["Success"] = $"Zone '{res.Data!.Name}' created.";
        return Redirect("/enterprise/zones");
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [HttpGet("/enterprise/zones/{id:int}")]
    [HttpGet("/enterprise/zones/{id:int}/edit")]
    public async Task<IActionResult> EditZoneForm(int id, CancellationToken ct = default)
    {
        SetContext("Zone Management");
        var res = await api.GetAsync<ZoneItemVm>($"api/zones/{id}", ct);
        if (!res.Succeeded || res.Data is null)
        {
            TempData["Error"] = res.Error ?? "Zone not found.";
            return Redirect("/enterprise/zones");
        }
        var z = res.Data;
        var admins = await api.GetAsync<PagedDto<UserItemVm>>("api/users?role=ZoneAdmin&page=1&pageSize=100", ct);
        ViewBag.UnassignedAdmins = (admins.Data?.Items ?? []).Where(a => a.ZoneId is null || a.ZoneId == id).ToList();
        ViewBag.ZoneStats = z;
        return View("ZoneForm", new ZoneFormModel
        {
            Id = z.Id, Name = z.Name, Location = z.Location, Pincode = z.Pincode,
            Description = z.Description, IsActive = z.IsActive,
            Latitude = z.Latitude, Longitude = z.Longitude, AdminId = z.AdminId
        });
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/enterprise/zones/{id:int}/edit")]
    public async Task<IActionResult> EditZone(int id, ZoneFormModel model, CancellationToken ct = default)
    {
        SetContext("Zone Management");
        model.Id = id;
        if (!ModelState.IsValid)
        {
            var admins = await api.GetAsync<PagedDto<UserItemVm>>("api/users?role=ZoneAdmin&page=1&pageSize=100", ct);
            ViewBag.UnassignedAdmins = (admins.Data?.Items ?? []).Where(a => a.ZoneId is null || a.ZoneId == id).ToList();
            return View("ZoneForm", model);
        }

        var error = await api.PutAsync($"api/zones/{id}", new
        {
            model.Name, model.Location, model.Pincode, model.Description, model.IsActive,
            model.Latitude, model.Longitude, model.AdminId
        }, ct);

        if (error is not null)
        {
            ModelState.AddModelError(string.Empty, error);
            var admins = await api.GetAsync<PagedDto<UserItemVm>>("api/users?role=ZoneAdmin&page=1&pageSize=100", ct);
            ViewBag.UnassignedAdmins = (admins.Data?.Items ?? []).Where(a => a.ZoneId is null || a.ZoneId == id).ToList();
            return View("ZoneForm", model);
        }

        TempData["Success"] = $"Zone '{model.Name}' updated.";
        return Redirect("/enterprise/zones");
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/enterprise/zones/{id:int}/status")]
    public async Task<IActionResult> SetZoneStatus(int id, bool isActive, CancellationToken ct = default)
    {
        var error = await api.PatchAsync($"api/zones/{id}/status", new { IsActive = isActive }, ct);
        TempData[error is null ? "Success" : "Error"] = error ?? $"Zone {(isActive ? "activated" : "deactivated")}.";
        return Redirect("/enterprise/zones");
    }

    // ==================== CUSTOMER MANAGEMENT (Zone Admin create/edit/status, Enterprise read-only if needed) ====================
    [Authorize(Roles = "ZoneAdmin")]
    [HttpGet("/zone/users")]
    public async Task<IActionResult> Customers(
        [FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] string sortBy = "name", [FromQuery] bool descending = false,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 15, CancellationToken ct = default)
    {
        SetContext("Customer Management");
        var qs = $"search={Uri.EscapeDataString(search ?? "")}&status={Uri.EscapeDataString(status ?? "")}&sortBy={Uri.EscapeDataString(sortBy)}&descending={descending}&page={page}&pageSize={pageSize}";
        var res = await api.GetAsync<PagedDto<CustomerItemVm>>($"api/customers?{qs}", ct);

        ViewBag.Search = search;
        ViewBag.Status = status;
        ViewBag.SortBy = sortBy;
        ViewBag.Descending = descending;
        ViewBag.Error = res.Error;
        return View("Customers", res.Data ?? new PagedDto<CustomerItemVm>([], page, pageSize, 0));
    }

    [Authorize(Roles = "ZoneAdmin")]
    [HttpGet("/zone/users/new")]
    public IActionResult CreateCustomerForm()
    {
        SetContext("Customer Management");
        return View("CustomerForm", new CustomerFormModel());
    }

    [Authorize(Roles = "ZoneAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/zone/users/new")]
    public async Task<IActionResult> CreateCustomer(CustomerFormModel model, CancellationToken ct = default)
    {
        SetContext("Customer Management");
        if (!ModelState.IsValid)
            return View("CustomerForm", model);

        var res = await api.PostJsonAsync<object, CustomerCreatedResultVm>("api/customers", new
        {
            model.Name, model.Email, model.Phone, model.Address, ZoneId = (int?)null
        }, ct);

        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.Error ?? "Could not create customer.");
            return View("CustomerForm", model);
        }

        var info = res.Data!;
        TempData["Success"] = info.SetupEmailSent
            ? $"Customer '{info.Name}' created and setup email sent."
            : $"Customer '{info.Name}' created. (SMTP is not configured, so no setup email was dispatched.)";
        return Redirect("/zone/users");
    }

    [Authorize(Roles = "ZoneAdmin")]
    [HttpGet("/zone/users/{id:int}")]
    public async Task<IActionResult> CustomerDetail(int id, CancellationToken ct = default)
    {
        SetContext("Customer Management");
        var res = await api.GetAsync<CustomerDetailVm>($"api/customers/{id}", ct);
        if (!res.Succeeded || res.Data is null)
        {
            TempData["Error"] = res.Error ?? "Customer not found.";
            return Redirect("/zone/users");
        }
        return View("CustomerDetail", res.Data);
    }

    [Authorize(Roles = "ZoneAdmin")]
    [HttpGet("/zone/users/{id:int}/edit")]
    public async Task<IActionResult> EditCustomerForm(int id, CancellationToken ct = default)
    {
        SetContext("Customer Management");
        var res = await api.GetAsync<CustomerDetailVm>($"api/customers/{id}", ct);
        if (!res.Succeeded || res.Data is null)
        {
            TempData["Error"] = res.Error ?? "Customer not found.";
            return Redirect("/zone/users");
        }
        var c = res.Data;
        return View("CustomerForm", new CustomerFormModel
        {
            Id = c.Id, Name = c.Name, Email = c.Email, Phone = c.Phone, Address = c.Address
        });
    }

    [Authorize(Roles = "ZoneAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/zone/users/{id:int}/edit")]
    public async Task<IActionResult> EditCustomer(int id, CustomerFormModel model, CancellationToken ct = default)
    {
        SetContext("Customer Management");
        model.Id = id;
        if (!ModelState.IsValid)
            return View("CustomerForm", model);

        var error = await api.PutAsync($"api/customers/{id}", new
        {
            model.Name, model.Email, model.Phone, model.Address, ZoneId = (int?)null
        }, ct);

        if (error is not null)
        {
            ModelState.AddModelError(string.Empty, error);
            return View("CustomerForm", model);
        }

        TempData["Success"] = $"Customer '{model.Name}' updated.";
        return Redirect("/zone/users");
    }

    [Authorize(Roles = "ZoneAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/zone/users/{id:int}/status")]
    public async Task<IActionResult> SetCustomerStatus(int id, bool isActive, CancellationToken ct = default)
    {
        var error = await api.PatchAsync($"api/customers/{id}/status", new { IsActive = isActive }, ct);
        TempData[error is null ? "Success" : "Error"] = error ?? $"Customer {(isActive ? "activated" : "deactivated")}.";
        return Redirect("/zone/users");
    }

    [Authorize(Roles = "ZoneAdmin")]
    [HttpGet("/zone/users/export")]
    public async Task<IActionResult> ExportCustomers([FromQuery] string? search, [FromQuery] string? status, CancellationToken ct = default)
    {
        var qs = $"search={Uri.EscapeDataString(search ?? "")}&status={Uri.EscapeDataString(status ?? "")}";
        var file = await api.DownloadAsync($"api/exports/customers?{qs}", ct);
        if (file.Content is null)
        {
            TempData["Error"] = file.Error ?? "Export failed.";
            return Redirect("/zone/users");
        }
        return File(file.Content, file.ContentType ?? "text/csv", file.FileName ?? "mdms-customers.csv");
    }

    [Authorize(Roles = "ZoneAdmin")]
    [HttpGet("/zone/users/import")]
    public IActionResult ImportCustomersView()
    {
        SetContext("Customer Management");
        return View("CsvImport", new CsvImportPageVm("Customers", "/zone/users/import", "/zone/users"));
    }

    [Authorize(Roles = "ZoneAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/zone/users/import")]
    public async Task<IActionResult> ImportCustomersPost(IFormFile? file, bool confirm = false, string? pendingCsvBase64 = null, string? pendingFileName = null, CancellationToken ct = default)
    {
        SetContext("Customer Management");
        return await HandleCsvImportAsync("Customers", "/zone/users/import", "/zone/users", "api/imports/customers", file, confirm, pendingCsvBase64, pendingFileName, ct);
    }

    // ==================== USER & ROLE MANAGEMENT (Enterprise Admin) ====================
    [Authorize(Roles = "EnterpriseAdmin")]
    [HttpGet("/enterprise/users")]
    public async Task<IActionResult> Users(
        [FromQuery] string? search, [FromQuery] string? role, [FromQuery] int? zoneId, [FromQuery] string? status,
        [FromQuery] string sortBy = "name", [FromQuery] bool descending = false,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 15, CancellationToken ct = default)
    {
        SetContext("User & Role Management");
        var qs = new List<string>
        {
            $"search={Uri.EscapeDataString(search ?? "")}",
            $"role={Uri.EscapeDataString(role ?? "")}",
            $"status={Uri.EscapeDataString(status ?? "")}",
            $"sortBy={Uri.EscapeDataString(sortBy)}",
            $"descending={descending}",
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (zoneId.HasValue) qs.Add($"zoneId={zoneId.Value}");

        var res = await api.GetAsync<PagedDto<UserItemVm>>($"api/users?{string.Join("&", qs)}", ct);
        var zones = await api.GetAsync<PagedDto<ZoneItemVm>>("api/zones?page=1&pageSize=100", ct);

        ViewBag.Search = search;
        ViewBag.RoleFilter = role;
        ViewBag.ZoneId = zoneId;
        ViewBag.Status = status;
        ViewBag.SortBy = sortBy;
        ViewBag.Descending = descending;
        ViewBag.Zones = zones.Data?.Items ?? [];
        ViewBag.Error = res.Error;
        return View("Users", res.Data ?? new PagedDto<UserItemVm>([], page, pageSize, 0));
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [HttpGet("/enterprise/users/new-zone-admin")]
    public async Task<IActionResult> CreateZoneAdminForm(CancellationToken ct = default)
    {
        SetContext("User & Role Management");
        var zones = await api.GetAsync<PagedDto<ZoneItemVm>>("api/zones?page=1&pageSize=100", ct);
        ViewBag.AvailableZones = (zones.Data?.Items ?? []).Where(z => z.IsActive && z.AdminId is null).ToList();
        return View("ZoneAdminForm", new ZoneAdminFormModel());
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/enterprise/users/new-zone-admin")]
    public async Task<IActionResult> CreateZoneAdmin(ZoneAdminFormModel model, CancellationToken ct = default)
    {
        SetContext("User & Role Management");
        if (!ModelState.IsValid)
        {
            var zones = await api.GetAsync<PagedDto<ZoneItemVm>>("api/zones?page=1&pageSize=100", ct);
            ViewBag.AvailableZones = (zones.Data?.Items ?? []).Where(z => z.IsActive && z.AdminId is null).ToList();
            return View("ZoneAdminForm", model);
        }

        var res = await api.PostJsonAsync<object, CustomerCreatedResultVm>("api/users/zone-admins", new
        {
            model.Name, model.Email, model.Phone, model.Address, model.ZoneId
        }, ct);

        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.Error ?? "Could not provision Zone Admin.");
            var zones = await api.GetAsync<PagedDto<ZoneItemVm>>("api/zones?page=1&pageSize=100", ct);
            ViewBag.AvailableZones = (zones.Data?.Items ?? []).Where(z => z.IsActive && z.AdminId is null).ToList();
            return View("ZoneAdminForm", model);
        }

        var created = res.Data!;
        TempData["Success"] = created.SetupEmailSent
            ? $"Zone Admin '{created.Name}' provisioned and setup email sent."
            : $"Zone Admin '{created.Name}' provisioned. (SMTP is not configured, so no setup email was dispatched.)";
        return Redirect("/enterprise/users");
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [HttpGet("/enterprise/users/{id:int}/edit")]
    public async Task<IActionResult> EditUserForm(int id, CancellationToken ct = default)
    {
        SetContext("User & Role Management");
        var res = await api.GetAsync<UserItemVm>($"api/users/{id}", ct);
        if (!res.Succeeded || res.Data is null)
        {
            TempData["Error"] = res.Error ?? "User not found.";
            return Redirect("/enterprise/users");
        }
        var u = res.Data;
        var zones = await api.GetAsync<PagedDto<ZoneItemVm>>("api/zones?page=1&pageSize=100", ct);
        ViewBag.Zones = zones.Data?.Items ?? [];
        ViewBag.UserEmail = u.Email;
        return View("UserEditForm", new UserEditFormModel
        {
            Id = u.Id, Name = u.Name, Phone = u.Phone, Address = u.Address, Role = u.Role, ZoneId = u.ZoneId
        });
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/enterprise/users/{id:int}/edit")]
    public async Task<IActionResult> EditUser(int id, UserEditFormModel model, CancellationToken ct = default)
    {
        SetContext("User & Role Management");
        model.Id = id;
        if (!ModelState.IsValid)
        {
            var zones = await api.GetAsync<PagedDto<ZoneItemVm>>("api/zones?page=1&pageSize=100", ct);
            ViewBag.Zones = zones.Data?.Items ?? [];
            return View("UserEditForm", model);
        }

        var error = await api.PutAsync($"api/users/{id}", new
        {
            model.Name, model.Phone, model.Address, model.Role, model.ZoneId
        }, ct);

        if (error is not null)
        {
            ModelState.AddModelError(string.Empty, error);
            var zones = await api.GetAsync<PagedDto<ZoneItemVm>>("api/zones?page=1&pageSize=100", ct);
            ViewBag.Zones = zones.Data?.Items ?? [];
            return View("UserEditForm", model);
        }

        TempData["Success"] = $"User '{model.Name}' updated.";
        return Redirect("/enterprise/users");
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/enterprise/users/{id:int}/status")]
    public async Task<IActionResult> SetUserStatus(int id, bool isActive, CancellationToken ct = default)
    {
        var error = await api.PatchAsync($"api/users/{id}/status", new { IsActive = isActive }, ct);
        TempData[error is null ? "Success" : "Error"] = error ?? $"User account {(isActive ? "activated" : "deactivated")}.";
        return Redirect("/enterprise/users");
    }

    // ==================== METER MANAGEMENT (Zone Admin & Enterprise Admin) ====================
    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [HttpGet("/zone/meters")]
    [HttpGet("/enterprise/meters")]
    public async Task<IActionResult> Meters(
        [FromQuery] string? search, [FromQuery] string? status, [FromQuery] int? zoneId,
        [FromQuery] string sortBy = "number", [FromQuery] bool descending = false,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 15, CancellationToken ct = default)
    {
        SetContext("Meter Management");
        var isEnterprise = CurrentRoleKey() == "enterprise";
        var qs = new List<string>
        {
            $"search={Uri.EscapeDataString(search ?? "")}",
            $"status={Uri.EscapeDataString(status ?? "")}",
            $"sortBy={Uri.EscapeDataString(sortBy)}",
            $"descending={descending}",
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (isEnterprise && zoneId.HasValue) qs.Add($"zoneId={zoneId.Value}");

        var res = await api.GetAsync<PagedDto<MeterItemVm>>($"api/meters?{string.Join("&", qs)}", ct);
        IReadOnlyList<ZoneItemVm> zones = isEnterprise
            ? (await api.GetAsync<PagedDto<ZoneItemVm>>("api/zones?page=1&pageSize=100", ct)).Data?.Items ?? []
            : [];

        ViewBag.Search = search;
        ViewBag.Status = status;
        ViewBag.ZoneId = zoneId;
        ViewBag.SortBy = sortBy;
        ViewBag.Descending = descending;
        ViewBag.Zones = zones;
        ViewBag.Error = res.Error;
        return View("Meters", res.Data ?? new PagedDto<MeterItemVm>([], page, pageSize, 0));
    }

    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [HttpGet("/zone/meters/new")]
    [HttpGet("/enterprise/meters/new")]
    public async Task<IActionResult> CreateMeterForm(CancellationToken ct = default)
    {
        SetContext("Meter Management");
        var customers = await api.GetAsync<PagedDto<CustomerItemVm>>("api/customers?status=Active&page=1&pageSize=100", ct);
        ViewBag.Customers = customers.Data?.Items ?? [];
        return View("MeterForm", new MeterFormModel { IsActive = true });
    }

    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [ValidateAntiForgeryToken]
    [HttpPost("/zone/meters/new")]
    [HttpPost("/enterprise/meters/new")]
    public async Task<IActionResult> CreateMeter(MeterFormModel model, CancellationToken ct = default)
    {
        SetContext("Meter Management");
        if (!ModelState.IsValid)
        {
            var customers = await api.GetAsync<PagedDto<CustomerItemVm>>("api/customers?status=Active&page=1&pageSize=100", ct);
            ViewBag.Customers = customers.Data?.Items ?? [];
            return View("MeterForm", model);
        }

        var res = await api.PostJsonAsync<object, MeterItemVm>("api/meters", new
        {
            model.Number, model.OwnerId, model.Address, model.InstalledOn, model.TariffCategory, model.IsActive
        }, ct);

        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.Error ?? "Could not create meter.");
            var customers = await api.GetAsync<PagedDto<CustomerItemVm>>("api/customers?status=Active&page=1&pageSize=100", ct);
            ViewBag.Customers = customers.Data?.Items ?? [];
            return View("MeterForm", model);
        }

        TempData["Success"] = $"Meter '{res.Data!.Number}' created.";
        return Redirect($"{BasePrefix()}/meters");
    }

    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [HttpGet("/zone/meters/{id:int}/edit")]
    [HttpGet("/enterprise/meters/{id:int}/edit")]
    public async Task<IActionResult> EditMeterForm(int id, CancellationToken ct = default)
    {
        SetContext("Meter Management");
        var res = await api.GetAsync<MeterItemVm>($"api/meters/{id}", ct);
        if (!res.Succeeded || res.Data is null)
        {
            TempData["Error"] = res.Error ?? "Meter not found.";
            return Redirect($"{BasePrefix()}/meters");
        }
        var m = res.Data;
        var customers = await api.GetAsync<PagedDto<CustomerItemVm>>("api/customers?page=1&pageSize=100", ct);
        ViewBag.Customers = customers.Data?.Items ?? [];
        return View("MeterForm", new MeterFormModel
        {
            Id = m.Id, Number = m.Number, OwnerId = m.OwnerId, Address = m.Address,
            InstalledOn = m.InstalledOn, TariffCategory = m.TariffCategory, IsActive = m.IsActive
        });
    }

    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [ValidateAntiForgeryToken]
    [HttpPost("/zone/meters/{id:int}/edit")]
    [HttpPost("/enterprise/meters/{id:int}/edit")]
    public async Task<IActionResult> EditMeter(int id, MeterFormModel model, CancellationToken ct = default)
    {
        SetContext("Meter Management");
        model.Id = id;
        if (!ModelState.IsValid)
        {
            var customers = await api.GetAsync<PagedDto<CustomerItemVm>>("api/customers?page=1&pageSize=100", ct);
            ViewBag.Customers = customers.Data?.Items ?? [];
            return View("MeterForm", model);
        }

        var error = await api.PutAsync($"api/meters/{id}", new
        {
            model.Number, model.OwnerId, model.Address, model.InstalledOn, model.TariffCategory, model.IsActive
        }, ct);

        if (error is not null)
        {
            ModelState.AddModelError(string.Empty, error);
            var customers = await api.GetAsync<PagedDto<CustomerItemVm>>("api/customers?page=1&pageSize=100", ct);
            ViewBag.Customers = customers.Data?.Items ?? [];
            return View("MeterForm", model);
        }

        TempData["Success"] = $"Meter '{model.Number}' updated.";
        return Redirect($"{BasePrefix()}/meters");
    }

    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [ValidateAntiForgeryToken]
    [HttpPost("/zone/meters/{id:int}/status")]
    [HttpPost("/enterprise/meters/{id:int}/status")]
    public async Task<IActionResult> SetMeterStatus(int id, bool isActive, CancellationToken ct = default)
    {
        var error = await api.PatchAsync($"api/meters/{id}/status", new { IsActive = isActive }, ct);
        TempData[error is null ? "Success" : "Error"] = error ?? $"Meter {(isActive ? "activated" : "deactivated")}.";
        return Redirect($"{BasePrefix()}/meters");
    }

    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [ValidateAntiForgeryToken]
    [HttpPost("/zone/meters/bulk-deactivate")]
    [HttpPost("/enterprise/meters/bulk-deactivate")]
    public async Task<IActionResult> BulkDeactivateMeters([FromForm] int[] ids, [FromForm] bool confirm, CancellationToken ct = default)
    {
        if (ids.Length == 0 || !confirm)
        {
            TempData["Error"] = "Select at least one meter and confirm bulk deactivation.";
            return Redirect($"{BasePrefix()}/meters");
        }

        var res = await api.PostJsonAsync<object, BulkDeactivateResultVm>("api/meters/bulk-deactivate", new { Ids = ids, Confirm = confirm }, ct);
        if (!res.Succeeded || res.Data is null)
            TempData["Error"] = res.Error ?? "Bulk deactivation failed.";
        else
            TempData["Success"] = $"Bulk deactivation processed: {res.Data.Processed} of {res.Data.Requested} meter(s) deactivated.";
        return Redirect($"{BasePrefix()}/meters");
    }

    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [HttpGet("/zone/meters/export")]
    [HttpGet("/enterprise/meters/export")]
    public async Task<IActionResult> ExportMeters([FromQuery] string? search, [FromQuery] string? status, [FromQuery] int? zoneId, CancellationToken ct = default)
    {
        var qs = new List<string>
        {
            $"search={Uri.EscapeDataString(search ?? "")}",
            $"status={Uri.EscapeDataString(status ?? "")}"
        };
        if (CurrentRoleKey() == "enterprise" && zoneId.HasValue)
            qs.Add($"zoneId={zoneId.Value}");

        var file = await api.DownloadAsync($"api/exports/meters?{string.Join("&", qs)}", ct);
        if (file.Content is null)
        {
            TempData["Error"] = file.Error ?? "Export failed.";
            return Redirect($"{BasePrefix()}/meters");
        }
        return File(file.Content, file.ContentType ?? "text/csv", file.FileName ?? "mdms-meters.csv");
    }

    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [HttpGet("/zone/meters/import")]
    [HttpGet("/enterprise/meters/import")]
    public IActionResult ImportMetersView()
    {
        SetContext("Meter Management");
        var path = $"{BasePrefix()}/meters/import";
        return View("CsvImport", new CsvImportPageVm("Meters", path, $"{BasePrefix()}/meters"));
    }

    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [ValidateAntiForgeryToken]
    [HttpPost("/zone/meters/import")]
    [HttpPost("/enterprise/meters/import")]
    public async Task<IActionResult> ImportMetersPost(IFormFile? file, bool confirm = false, string? pendingCsvBase64 = null, string? pendingFileName = null, CancellationToken ct = default)
    {
        SetContext("Meter Management");
        var path = $"{BasePrefix()}/meters/import";
        var back = $"{BasePrefix()}/meters";
        return await HandleCsvImportAsync("Meters", path, back, "api/imports/meters", file, confirm, pendingCsvBase64, pendingFileName, ct);
    }

    private async Task<IActionResult> HandleCsvImportAsync(
        string kind, string postUrl, string backUrl, string apiPath,
        IFormFile? file, bool confirm, string? pendingCsvBase64, string? pendingFileName, CancellationToken ct)
    {
        byte[]? bytes = null;
        string fileName = $"{kind.ToLowerInvariant()}.csv";
        if (file is not null && file.Length > 0)
        {
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            bytes = ms.ToArray();
            fileName = Path.GetFileName(file.FileName);
        }
        else if (!string.IsNullOrWhiteSpace(pendingCsvBase64))
        {
            try
            {
                bytes = Convert.FromBase64String(pendingCsvBase64);
                if (!string.IsNullOrWhiteSpace(pendingFileName))
                    fileName = Path.GetFileName(pendingFileName);
            }
            catch
            {
                bytes = null;
            }
        }

        if (bytes is null || bytes.Length == 0)
        {
            ViewBag.Error = "Select a CSV file to upload.";
            return View("CsvImport", new CsvImportPageVm(kind, postUrl, backUrl));
        }

        await using var uploadStream = new MemoryStream(bytes);
        var formFile = new FormFile(uploadStream, 0, bytes.Length, "file", fileName);
        var res = await api.UploadCsvAsync<CsvImportResultVm>($"{apiPath}?confirm={confirm.ToString().ToLowerInvariant()}", formFile, ct);
        if (!res.Succeeded || res.Data is null)
        {
            ViewBag.Error = res.Error ?? "Import failed.";
            return View("CsvImport", new CsvImportPageVm(kind, postUrl, backUrl));
        }

        if (!res.Data.Preview && res.Data.Imported > 0)
            TempData["Success"] = $"Imported {res.Data.Imported} {kind.ToLowerInvariant()} record(s).";

        var pending = res.Data.Preview && res.Data.InvalidRows == 0 ? Convert.ToBase64String(bytes) : null;
        return View("CsvImport", new CsvImportPageVm(kind, postUrl, backUrl, res.Data, pending, fileName));
    }

    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [HttpGet("/zone/meters/{id:int}")]
    [HttpGet("/enterprise/meters/{id:int}")]
    public async Task<IActionResult> MeterDetail(
        int id, [FromQuery] string period = "week", [FromQuery] string interval = "daily",
        [FromQuery] int page = 1, [FromQuery] int pageSize = 15, CancellationToken ct = default)
    {
        SetContext("Meter Management");
        var meter = await api.GetAsync<MeterItemVm>($"api/meters/{id}", ct);
        if (!meter.Succeeded || meter.Data is null)
        {
            TempData["Error"] = meter.Error ?? "Meter not found.";
            return Redirect($"{BasePrefix()}/meters");
        }
        var safePeriod = period is "day" or "week" or "month" ? period : "week";
        var safeInterval = interval is "daily" or "hourly" ? interval : "daily";
        var usage = await api.GetAsync<UsageComparisonVm>($"api/meters/{id}/usage?period={safePeriod}", ct);
        var readings = await api.GetAsync<PagedDto<ReadingItemVm>>($"api/meters/{id}/readings?interval={safeInterval}&page={page}&pageSize={pageSize}&descending=true", ct);

        ViewBag.Meter = meter.Data;
        ViewBag.Usage = usage.Data;
        ViewBag.Readings = readings.Data ?? new PagedDto<ReadingItemVm>([], page, pageSize, 0);
        ViewBag.Period = safePeriod;
        ViewBag.Interval = safeInterval;
        return View("MeterDetail");
    }

    // ==================== END-USER METER DATA ====================
    [Authorize(Roles = "Customer")]
    [HttpGet("/user/meters")]
    public async Task<IActionResult> UserMeters(
        [FromQuery] int? meterId, [FromQuery] string period = "week", [FromQuery] string interval = "daily",
        [FromQuery] int page = 1, [FromQuery] int pageSize = 15, CancellationToken ct = default)
    {
        SetContext("Meter Data");
        var metersRes = await api.GetAsync<IReadOnlyList<MeterItemVm>>("api/me/meters", ct);
        var meters = metersRes.Data ?? [];
        var selected = meterId.HasValue ? meters.FirstOrDefault(m => m.Id == meterId.Value) : meters.FirstOrDefault();

        UsageComparisonVm? usage = null;
        PagedDto<ReadingItemVm>? readings = null;
        var safePeriod = period is "day" or "week" or "month" ? period : "week";
        var safeInterval = interval is "daily" or "hourly" ? interval : "daily";
        if (selected is not null)
        {
            usage = (await api.GetAsync<UsageComparisonVm>($"api/meters/{selected.Id}/usage?period={safePeriod}", ct)).Data;
            readings = (await api.GetAsync<PagedDto<ReadingItemVm>>($"api/meters/{selected.Id}/readings?interval={safeInterval}&page={page}&pageSize={pageSize}&descending=true", ct)).Data;
        }

        ViewBag.Meters = meters;
        ViewBag.SelectedMeter = selected;
        ViewBag.Usage = usage;
        ViewBag.Readings = readings ?? new PagedDto<ReadingItemVm>([], page, pageSize, 0);
        ViewBag.Period = safePeriod;
        ViewBag.Interval = safeInterval;
        ViewBag.Error = metersRes.Error;
        return View("UserMeters");
    }

    // ==================== BILLS (READ-ONLY) ====================
    [Authorize(Roles = "Customer,ZoneAdmin,EnterpriseAdmin")]
    [HttpGet("/user/bills")]
    [HttpGet("/zone/bills")]
    [HttpGet("/enterprise/bills")]
    public async Task<IActionResult> Bills(
        [FromQuery] string? search, [FromQuery] string? status, [FromQuery] string? month,
        [FromQuery] int? zoneId, [FromQuery] string sortBy = "month", [FromQuery] bool descending = true,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 15, CancellationToken ct = default)
    {
        SetContext("Bills & Payments");
        var qs = new List<string>
        {
            $"search={Uri.EscapeDataString(search ?? "")}",
            $"status={Uri.EscapeDataString(status ?? "")}",
            $"month={Uri.EscapeDataString(month ?? "")}",
            $"sortBy={Uri.EscapeDataString(sortBy)}",
            $"descending={descending}",
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (CurrentRoleKey() == "enterprise" && zoneId.HasValue)
            qs.Add($"zoneId={zoneId.Value}");

        var res = await api.GetAsync<PagedDto<ScopedBillItemVm>>($"api/bills?{string.Join("&", qs)}", ct);
        IReadOnlyList<ZoneItemVm> zones = CurrentRoleKey() == "enterprise"
            ? (await api.GetAsync<PagedDto<ZoneItemVm>>("api/zones?page=1&pageSize=100", ct)).Data?.Items ?? []
            : [];

        ViewBag.Search = search;
        ViewBag.Status = status;
        ViewBag.Month = month;
        ViewBag.ZoneId = zoneId;
        ViewBag.SortBy = sortBy;
        ViewBag.Descending = descending;
        ViewBag.Zones = zones;
        ViewBag.Error = res.Error;
        return View("Bills", res.Data ?? new PagedDto<ScopedBillItemVm>([], page, pageSize, 0));
    }

    [Authorize(Roles = "Customer,ZoneAdmin,EnterpriseAdmin")]
    [HttpGet("/user/bills/{id:int}")]
    [HttpGet("/zone/bills/{id:int}")]
    [HttpGet("/enterprise/bills/{id:int}")]
    public async Task<IActionResult> BillDetail(int id, CancellationToken ct = default)
    {
        SetContext("Bills & Payments");
        var res = await api.GetAsync<BillDetailsVm>($"api/bills/{id}", ct);
        if (!res.Succeeded || res.Data is null)
        {
            TempData["Error"] = res.Error ?? "Bill not found.";
            return Redirect($"{BasePrefix()}/bills");
        }
        return View("BillDetail", res.Data);
    }

    [Authorize(Roles = "Customer,ZoneAdmin,EnterpriseAdmin")]
    [HttpGet("/bills/{id:int}/pdf")]
    public async Task<IActionResult> BillPdf(int id, CancellationToken ct = default)
    {
        var file = await api.DownloadAsync($"api/bills/{id}/pdf", ct);
        if (file.Content is null)
        {
            TempData["Error"] = file.Error ?? "Could not download bill PDF.";
            return Redirect($"{BasePrefix()}/bills");
        }
        return File(file.Content, file.ContentType ?? "application/pdf", file.FileName ?? $"mdms-bill-{id}.pdf");
    }

    // ==================== ALERTS & NOTIFICATIONS ====================
    [Authorize(Roles = "Customer")]
    [HttpGet("/user/alerts")]
    public async Task<IActionResult> CustomerNotifications([FromQuery] string filter = "all", CancellationToken ct = default)
    {
        SetContext("Alerts");
        var unreadOnly = string.Equals(filter, "unread", StringComparison.OrdinalIgnoreCase);
        var res = await api.GetAsync<IReadOnlyList<InboxNotificationVm>>($"api/notifications?unreadOnly={unreadOnly.ToString().ToLowerInvariant()}", ct);
        ViewBag.Filter = unreadOnly ? "unread" : "all";
        ViewBag.Error = res.Error;
        return View("Notifications", res.Data ?? []);
    }

    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [HttpGet("/zone/alerts")]
    [HttpGet("/enterprise/alerts")]
    public async Task<IActionResult> AlertsAndNotifications(
        [FromQuery] string? search, [FromQuery] string? severity, [FromQuery] string? status, [FromQuery] int? zoneId,
        [FromQuery] string sortBy = "timestamp", [FromQuery] bool descending = true,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 15, [FromQuery] bool unreadOnly = false, CancellationToken ct = default)
    {
        SetContext("Alerts");
        var qs = new List<string>
        {
            $"search={Uri.EscapeDataString(search ?? "")}",
            $"severity={Uri.EscapeDataString(severity ?? "")}",
            $"status={Uri.EscapeDataString(status ?? "")}",
            $"sortBy={Uri.EscapeDataString(sortBy)}",
            $"descending={descending}",
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (CurrentRoleKey() == "enterprise" && zoneId.HasValue)
            qs.Add($"zoneId={zoneId.Value}");

        var alertsRes = await api.GetAsync<PagedDto<AlertItemVm>>($"api/alerts?{string.Join("&", qs)}", ct);
        var notifsRes = await api.GetAsync<IReadOnlyList<InboxNotificationVm>>($"api/notifications?unreadOnly={unreadOnly.ToString().ToLowerInvariant()}", ct);
        IReadOnlyList<ZoneItemVm> zones = CurrentRoleKey() == "enterprise"
            ? (await api.GetAsync<PagedDto<ZoneItemVm>>("api/zones?page=1&pageSize=100", ct)).Data?.Items ?? []
            : [];

        ViewBag.Search = search;
        ViewBag.Severity = severity;
        ViewBag.Status = status;
        ViewBag.ZoneId = zoneId;
        ViewBag.SortBy = sortBy;
        ViewBag.Descending = descending;
        ViewBag.UnreadOnly = unreadOnly;
        ViewBag.Zones = zones;
        ViewBag.Notifications = notifsRes.Data ?? [];
        ViewBag.Error = alertsRes.Error ?? notifsRes.Error;
        return View("AdminAlerts", alertsRes.Data ?? new PagedDto<AlertItemVm>([], page, pageSize, 0));
    }

    // ==================== AUDIT LOGS (Enterprise Admin) ====================
    [Authorize(Roles = "EnterpriseAdmin")]
    [HttpGet("/enterprise/audit-logs")]
    public async Task<IActionResult> AuditLogs(
        [FromQuery] string? search, [FromQuery] int? userId, [FromQuery] string? actionFilter,
        [FromQuery] string? resource, [FromQuery] string? status, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] string sortBy = "timestamp", [FromQuery] bool descending = true,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        SetContext("Audit Logs");
        var qs = new List<string>
        {
            $"search={Uri.EscapeDataString(search ?? "")}",
            $"actionFilter={Uri.EscapeDataString(actionFilter ?? "")}",
            $"resource={Uri.EscapeDataString(resource ?? "")}",
            $"status={Uri.EscapeDataString(status ?? "")}",
            $"sortBy={Uri.EscapeDataString(sortBy)}",
            $"descending={descending}",
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (userId.HasValue) qs.Add($"userId={userId.Value}");
        if (from.HasValue) qs.Add($"from={from.Value:yyyy-MM-dd}");
        if (to.HasValue) qs.Add($"to={to.Value:yyyy-MM-dd}");

        var res = await api.GetAsync<PagedDto<AuditLogItemVm>>($"api/audit-logs?{string.Join("&", qs)}", ct);
        ViewBag.Search = search;
        ViewBag.UserId = userId;
        ViewBag.ActionFilter = actionFilter;
        ViewBag.Resource = resource;
        ViewBag.Status = status;
        ViewBag.From = from;
        ViewBag.To = to;
        ViewBag.SortBy = sortBy;
        ViewBag.Descending = descending;
        ViewBag.Error = res.Error;
        return View("AuditLogs", res.Data ?? new PagedDto<AuditLogItemVm>([], page, pageSize, 0));
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [HttpGet("/enterprise/audit-logs/export")]
    public async Task<IActionResult> ExportAuditLogs(
        [FromQuery] string format, [FromQuery] string? search, [FromQuery] int? userId,
        [FromQuery] string? actionFilter, [FromQuery] string? resource, [FromQuery] string? status,
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct = default)
    {
        var qs = new List<string>
        {
            $"search={Uri.EscapeDataString(search ?? "")}",
            $"actionFilter={Uri.EscapeDataString(actionFilter ?? "")}",
            $"resource={Uri.EscapeDataString(resource ?? "")}",
            $"status={Uri.EscapeDataString(status ?? "")}"
        };
        if (userId.HasValue) qs.Add($"userId={userId.Value}");
        if (from.HasValue) qs.Add($"from={from.Value:yyyy-MM-dd}");
        if (to.HasValue) qs.Add($"to={to.Value:yyyy-MM-dd}");

        var endpoint = string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase)
            ? $"api/reports/audit-logs/pdf?{string.Join("&", qs)}"
            : $"api/reports/audit-logs?{string.Join("&", qs)}";

        var file = await api.DownloadAsync(endpoint, ct);
        if (file.Content is null)
        {
            TempData["Error"] = file.Error ?? "Audit export failed.";
            return Redirect("/enterprise/audit-logs");
        }
        return File(file.Content, file.ContentType ?? "application/octet-stream", file.FileName ?? "mdms-audit-logs");
    }

    // ==================== PROFILE, PASSWORD & PREFERENCES ====================
    [HttpGet("/user/profile")]
    [HttpGet("/shared/profile")]
    public async Task<IActionResult> Profile(CancellationToken ct = default)
    {
        SetContext("Profile & Settings");
        var prof = await api.GetAsync<ProfileItemVm>("api/settings/profile", ct);
        var prefs = await api.GetAsync<NotificationPreferenceVm>("api/settings/preferences", ct);

        ViewBag.ProfileInfo = prof.Data;
        ViewBag.Preferences = prefs.Data ?? new NotificationPreferenceVm(0, true, false);
        ViewBag.Error = prof.Error;

        var model = new ProfileFormModel
        {
            Name = prof.Data?.Name ?? User.Identity?.Name ?? "",
            Phone = prof.Data?.Phone ?? "",
            Address = prof.Data?.Address ?? ""
        };
        return View("Profile", model);
    }

    [ValidateAntiForgeryToken, HttpPost("/shared/profile/update")]
    public async Task<IActionResult> UpdateProfile(ProfileFormModel model, CancellationToken ct = default)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please provide a valid name and contact details.";
            return Redirect("/shared/profile");
        }
        var error = await api.PutAsync("api/settings/profile", new { model.Name, model.Phone, model.Address }, ct);
        TempData[error is null ? "Success" : "Error"] = error ?? "Profile updated successfully.";
        return Redirect("/shared/profile");
    }

    [ValidateAntiForgeryToken, HttpPost("/shared/profile/password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordFormModel model, CancellationToken ct = default)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Ensure current password is entered and new password matches (minimum 8 chars).";
            return Redirect("/shared/profile");
        }
        var error = await authApi.ChangePasswordAsync(model.CurrentPassword, model.NewPassword, ct);
        TempData[error is null ? "Success" : "Error"] = error ?? "Password changed successfully.";
        return Redirect("/shared/profile");
    }

    [ValidateAntiForgeryToken, HttpPost("/shared/profile/preferences")]
    public async Task<IActionResult> UpdatePreferences(bool emailEnabled, bool smsEnabled, CancellationToken ct = default)
    {
        var error = await api.PutAsync("api/settings/preferences", new { EmailEnabled = emailEnabled, SmsEnabled = smsEnabled }, ct);
        TempData[error is null ? "Success" : "Error"] = error ?? "Notification preferences saved. (SMS remains simulated unless a provider is configured.)";
        return Redirect("/shared/profile");
    }

    // ==================== ZONE & ENTERPRISE SETTINGS ====================
    [Authorize(Roles = "ZoneAdmin")]
    [HttpGet("/zone/settings")]
    public async Task<IActionResult> ZoneSettings(CancellationToken ct = default)
    {
        SetContext("Settings");
        var res = await api.GetAsync<ZoneSettingsVm>("api/settings/zone", ct);
        ViewBag.Error = res.Error;
        var s = res.Data;
        return View("ZoneSettings", s is null ? new ZoneSettingsFormModel() : new ZoneSettingsFormModel
        {
            ZoneId = s.ZoneId,
            HighConsumptionKwh = s.HighConsumptionKwh,
            LowConsumptionKwh = s.LowConsumptionKwh,
            AbnormalFrequencyMinutes = s.AbnormalFrequencyMinutes,
            InactiveMeterHours = s.InactiveMeterHours,
            EmailEnabled = s.EmailEnabled,
            SmsEnabled = s.SmsEnabled
        });
    }

    [Authorize(Roles = "ZoneAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/zone/settings")]
    public async Task<IActionResult> SaveZoneSettings(ZoneSettingsFormModel model, CancellationToken ct = default)
    {
        SetContext("Settings");
        if (!ModelState.IsValid)
            return View("ZoneSettings", model);

        var error = await api.PutAsync("api/settings/zone", model, ct);
        if (error is not null)
        {
            ModelState.AddModelError(string.Empty, error);
            return View("ZoneSettings", model);
        }
        TempData["Success"] = "Zone settings saved.";
        return Redirect("/zone/settings");
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [HttpGet("/enterprise/settings")]
    public async Task<IActionResult> EnterpriseSettings(CancellationToken ct = default)
    {
        SetContext("Settings");
        var res = await api.GetAsync<EnterpriseSettingsVm>("api/settings/enterprise", ct);
        ViewBag.Error = res.Error;
        var s = res.Data;
        return View("EnterpriseSettings", s is null ? new EnterpriseSettingsFormModel() : new EnterpriseSettingsFormModel
        {
            DataRetentionMonths = s.DataRetentionMonths,
            AutoLogoutMinutes = s.AutoLogoutMinutes,
            AuditRetentionMonths = s.AuditRetentionMonths,
            TimeZone = s.TimeZone,
            Language = s.Language,
            Currency = s.Currency,
            EmailEnabled = s.EmailEnabled,
            SmsEnabled = s.SmsEnabled
        });
    }

    [Authorize(Roles = "EnterpriseAdmin")]
    [ValidateAntiForgeryToken, HttpPost("/enterprise/settings")]
    public async Task<IActionResult> SaveEnterpriseSettings(EnterpriseSettingsFormModel model, CancellationToken ct = default)
    {
        SetContext("Settings");
        if (!ModelState.IsValid)
            return View("EnterpriseSettings", model);

        var error = await api.PutAsync("api/settings/enterprise", model, ct);
        if (error is not null)
        {
            ModelState.AddModelError(string.Empty, error);
            return View("EnterpriseSettings", model);
        }
        TempData["Success"] = "Enterprise settings saved.";
        return Redirect("/enterprise/settings");
    }
}

public sealed record CsvImportPageVm(string Kind, string PostUrl, string BackUrl, CsvImportResultVm? Result = null, string? PendingCsvBase64 = null, string? PendingFileName = null);
