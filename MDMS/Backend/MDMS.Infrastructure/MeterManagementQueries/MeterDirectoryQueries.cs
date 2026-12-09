using System.Linq.Expressions;
using MDMS.Application.QueryParameters;
using MDMS.Application.MeterManagementContracts;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.MeterManagementQueries;

public sealed partial class MeterManagementQueries(ApplicationDbContext db) : IMeterManagementQueries
{
    private static readonly Expression<Func<User, UserDto>> UserRow = u => new UserDto(
        u.Id, u.Name, u.Email, u.Phone, u.Role, u.ZoneId, u.Zone == null ? null : u.Zone.Name,
        u.IsActive, u.JoinedOn, u.Meters.Count);

    private static readonly Expression<Func<Meter, MeterDto>> MeterRow = m => new MeterDto(
        m.Id, m.Number, m.OwnerId, m.Owner.Name, m.Owner.ZoneId!.Value, m.Owner.Zone!.Name,
        m.Address, m.IsActive, m.InstalledOn, m.TariffCategory, m.LastReading);

    private static readonly Expression<Func<Zone, ZoneDto>> ZoneRow = z => new ZoneDto(
        z.Id, z.Name, z.Location, z.Pincode, z.Description, z.IsActive,
        z.Users.Where(u => u.Role == "ZoneAdmin").Select(u => (int?)u.Id).FirstOrDefault(),
        z.Users.Where(u => u.Role == "ZoneAdmin").Select(u => u.Name).FirstOrDefault(),
        z.Users.SelectMany(u => u.Meters).Count(), z.Users.Count(u => u.Role == "Customer"));

    private static IOrderedQueryable<T> Order<T, TKey>(
        IQueryable<T> rows, Expression<Func<T, TKey>> key, bool descending) =>
        descending ? rows.OrderByDescending(key) : rows.OrderBy(key);

    private static string? Allowed(string? input, string field, params string[] allowed)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;
        return allowed.FirstOrDefault(value => value.Equals(input.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new QueryValidationException($"{field} must be one of {string.Join(", ", allowed)}.");
    }

    private static bool? ActiveFilter(string? status) =>
        Allowed(status, "status", "Active", "Inactive", "Deactivated") switch
        {
            null => null,
            "Active" => true,
            _ => false
        };

    private static string? SearchTerm(PageQuery query) =>
        string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim().ToLowerInvariant();

    private static void RequireOrganizationScope(ReadScope scope)
    {
        if (scope.Name == "end-user")
            throw new QueryValidationException("This resource accepts zone or enterprise scope.");
    }

    private static void RejectCustomerFilter(ReadScope scope)
    {
        if (scope.CustomerId.HasValue)
            throw new QueryValidationException("customerId does not apply to this resource.");
    }

    private IQueryable<User> UsersInScope(ReadScope scope)
    {
        var users = db.Profiles.AsNoTracking();
        if (scope.ZoneId.HasValue)
            users = users.Where(u => u.ZoneId == scope.ZoneId);
        if (scope.CustomerId.HasValue)
            users = users.Where(u => u.Id == scope.CustomerId && u.Role == "Customer");
        return users;
    }

    private IQueryable<Meter> MetersInScope(ReadScope scope)
    {
        var meters = db.Meters.AsNoTracking();
        if (scope.ZoneId.HasValue)
            meters = meters.Where(m => m.Owner.ZoneId == scope.ZoneId);
        if (scope.CustomerId.HasValue)
            meters = meters.Where(m => m.OwnerId == scope.CustomerId);
        return meters;
    }

    private IQueryable<Zone> ZonesInScope(ReadScope scope)
    {
        RequireOrganizationScope(scope);
        RejectCustomerFilter(scope);
        var zones = db.Zones.AsNoTracking();
        return scope.ZoneId.HasValue ? zones.Where(z => z.Id == scope.ZoneId) : zones;
    }

    public Task<PagedResult<ZoneDto>> GetZonesAsync(StatusPageQuery query, CancellationToken ct)
    {
        var zones = ZonesInScope(query.Resolve());
        if (ActiveFilter(query.Status) is bool active)
            zones = zones.Where(z => z.IsActive == active);
        if (SearchTerm(query) is string term)
        {
            int.TryParse(term, out int id);
            zones = zones.Where(z => z.Id == id || z.Name.ToLower().Contains(term) || z.Location.ToLower().Contains(term));
        }

        var ordered = Allowed(query.Sort, "sort", "name", "id", "location", "status") switch
        {
            "id" => Order(zones, z => z.Id, query.Descending),
            "location" => Order(zones, z => z.Location, query.Descending),
            "status" => Order(zones, z => z.IsActive, query.Descending),
            _ => Order(zones, z => z.Name, query.Descending)
        };
        return ordered.ThenBy(z => z.Id).Select(ZoneRow).ToPageAsync(query, ct);
    }

    public Task<ZoneDto?> GetZoneAsync(int id, PreviewQuery query, CancellationToken ct) =>
        ZonesInScope(query.Resolve()).Where(z => z.Id == id).Select(ZoneRow).SingleOrDefaultAsync(ct);

    public Task<PagedResult<UserDto>> GetCustomersAsync(StatusPageQuery query, CancellationToken ct)
    {
        var scope = query.Resolve();
        RequireOrganizationScope(scope);
        return PageUsers(UsersInScope(scope).Where(u => u.Role == "Customer"), query, ct);
    }

    public async Task<CustomerDetailsDto?> GetCustomerAsync(int id, PreviewQuery query, CancellationToken ct)
    {
        var scope = query.Resolve();
        RequireOrganizationScope(scope);
        var customer = await UsersInScope(scope).Where(u => u.Id == id && u.Role == "Customer")
            .Select(u => new
            {
                User = new UserDto(u.Id, u.Name, u.Email, u.Phone, u.Role, u.ZoneId, u.Zone!.Name,
                    u.IsActive, u.JoinedOn, u.Meters.Count),
                u.Address
            }).SingleOrDefaultAsync(ct);
        if (customer == null)
            return null;

        var meters = await MetersInScope(scope).Where(m => m.OwnerId == id).OrderBy(m => m.Number)
            .Select(MeterRow).ToListAsync(ct);
        return new CustomerDetailsDto(customer.User, customer.Address, meters);
    }

    public Task<PagedResult<UserDto>> GetUsersAsync(UserPageQuery query, CancellationToken ct)
    {
        var scope = query.Resolve();
        if (scope.Name != "enterprise")
            throw new QueryValidationException("The user directory uses enterprise scope.");
        var users = UsersInScope(scope);
        var role = Allowed(query.Role, "role", "Admin", "ZoneAdmin", "EnterpriseAdmin", "Customer");
        if (role == "Admin")
            users = users.Where(u => u.Role == "ZoneAdmin" || u.Role == "EnterpriseAdmin");
        else if (role != null)
            users = users.Where(u => u.Role == role);
        return PageUsers(users, query, ct);
    }

    private static Task<PagedResult<UserDto>> PageUsers(IQueryable<User> users, StatusPageQuery query, CancellationToken ct)
    {
        if (ActiveFilter(query.Status) is bool active)
            users = users.Where(u => u.IsActive == active);
        if (SearchTerm(query) is string term)
        {
            int.TryParse(term, out int id);
            users = users.Where(u => u.Id == id || u.Name.ToLower().Contains(term)
                || u.Email.ToLower().Contains(term) || u.Phone.Contains(term));
        }
        var ordered = Allowed(query.Sort, "sort", "name", "id", "email", "role", "status") switch
        {
            "id" => Order(users, u => u.Id, query.Descending),
            "email" => Order(users, u => u.Email, query.Descending),
            "role" => Order(users, u => u.Role, query.Descending),
            "status" => Order(users, u => u.IsActive, query.Descending),
            _ => Order(users, u => u.Name, query.Descending)
        };
        return ordered.ThenBy(u => u.Id).Select(UserRow).ToPageAsync(query, ct);
    }

    public Task<PagedResult<MeterDto>> GetMetersAsync(StatusPageQuery query, CancellationToken ct)
    {
        var meters = MetersInScope(query.Resolve());
        if (ActiveFilter(query.Status) is bool active)
            meters = meters.Where(m => m.IsActive == active);
        if (SearchTerm(query) is string term)
        {
            int.TryParse(term, out int id);
            meters = meters.Where(m => m.Id == id || m.Number.ToLower().Contains(term)
                || m.Owner.Name.ToLower().Contains(term) || m.Address.ToLower().Contains(term));
        }
        var ordered = Allowed(query.Sort, "sort", "number", "id", "owner", "status", "lastReading") switch
        {
            "id" => Order(meters, m => m.Id, query.Descending),
            "owner" => Order(meters, m => m.Owner.Name, query.Descending),
            "status" => Order(meters, m => m.IsActive, query.Descending),
            "lastReading" => Order(meters, m => m.LastReading, query.Descending),
            _ => Order(meters, m => m.Number, query.Descending)
        };
        return ordered.ThenBy(m => m.Id).Select(MeterRow).ToPageAsync(query, ct);
    }

    public Task<MeterDto?> GetMeterAsync(int id, PreviewQuery query, CancellationToken ct) =>
        MetersInScope(query.Resolve()).Where(m => m.Id == id).Select(MeterRow).SingleOrDefaultAsync(ct);
}
