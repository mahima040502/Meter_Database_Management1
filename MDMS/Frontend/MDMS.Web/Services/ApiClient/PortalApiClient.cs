using System.Net;
using System.Text.Json;
using MDMS.Web.Models;

namespace MDMS.Web.Services.ApiClient;

/// <summary>Typed read-only client for directory, billing, alert and settings endpoints.</summary>
public sealed class PortalApiClient(HttpClient http, ILogger<PortalApiClient> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public async Task<PortalPageVm> GetAsync(string title, string role, string active,
        string endpoint, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync(endpoint, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new() { Title = title, RoleKey = role, Active = active, Endpoint = endpoint,
                    Error = "The requested record was not found (HTTP 404)." };
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(json);
            return new() { Title = title, RoleKey = role, Active = active, Endpoint = endpoint,
                JsonData = JsonSerializer.Serialize(document.RootElement, JsonOptions) };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Timed out calling MDMS API endpoint {Endpoint}", endpoint);
            return new() { Title = title, RoleKey = role, Active = active, Endpoint = endpoint,
                Error = "The Backend API request timed out. Confirm that the API is running, then retry." };
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "MDMS API request failed for {Endpoint}", endpoint);
            return new() { Title = title, RoleKey = role, Active = active, Endpoint = endpoint,
                Error = "Backend API is unavailable. Start MDMS.API and verify ApiSettings:BaseUrl." };
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Invalid JSON returned by {Endpoint}", endpoint);
            return new() { Title = title, RoleKey = role, Active = active, Endpoint = endpoint,
                Error = "The Backend returned an invalid response. Check the API contract." };
        }
    }
}
