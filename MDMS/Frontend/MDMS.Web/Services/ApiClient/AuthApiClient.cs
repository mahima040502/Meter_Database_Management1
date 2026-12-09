using System.Net.Http.Json;
using System.Text.Json;

namespace MDMS.Web.Services.ApiClient;

public sealed class AuthApiClient(HttpClient http)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public sealed record LoginResult(string AccessToken, DateTime ExpiresAtUtc, string Name, string Email, string Role, int? ZoneId, int ProfileId);
    public sealed record ForgotResult(bool EmailDeliveryConfigured, string Message);

    public async Task<(LoginResult? Result, string? Error)> LoginAsync(string email, string password, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/login", new { Email = email, Password = password }, ct);
            if (!response.IsSuccessStatusCode)
                return (null, await ExtractErrorAsync(response, "Invalid credentials, inactive account, or authentication failed.", ct));
            var result = await response.Content.ReadFromJsonAsync<LoginResult>(JsonOptions, ct);
            return result is null ? (null, "Invalid response from authentication server.") : (result, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return (null, "Backend API is unavailable. Ensure MDMS.API is running and ApiSettings:BaseUrl is correct.");
        }
    }

    public async Task LogoutAsync(CancellationToken ct)
    {
        try
        {
            using var _ = await http.PostAsync("api/auth/logout", null, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Ignore transient logout audit failure; local cookie is always cleared.
        }
    }

    public async Task<(ForgotResult? Result, string? Error)> ForgotAsync(string email, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/forgot-password", new { Email = email }, ct);
            if (!response.IsSuccessStatusCode)
                return (null, await ExtractErrorAsync(response, "Unable to process password reset request.", ct));
            var result = await response.Content.ReadFromJsonAsync<ForgotResult>(JsonOptions, ct);
            return (result, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return (null, "Backend API is unavailable.");
        }
    }

    public async Task<string?> ResetAsync(string email, string token, string password, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/reset-password", new { Email = email, Token = token, NewPassword = password }, ct);
            return response.IsSuccessStatusCode ? null : await ExtractErrorAsync(response, "Invalid or expired reset link.", ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Backend API is unavailable.";
        }
    }

    public async Task<string?> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/change-password", new { CurrentPassword = currentPassword, NewPassword = newPassword }, ct);
            return response.IsSuccessStatusCode ? null : await ExtractErrorAsync(response, "Could not change password.", ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Backend API is unavailable.";
        }
    }

    private static async Task<string> ExtractErrorAsync(HttpResponseMessage response, string fallback, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("message", out var msg) && !string.IsNullOrWhiteSpace(msg.GetString()))
                return msg.GetString()!;
            if (doc.RootElement.TryGetProperty("detail", out var detail) && !string.IsNullOrWhiteSpace(detail.GetString()))
                return detail.GetString()!;
            if (doc.RootElement.TryGetProperty("title", out var title) && !string.IsNullOrWhiteSpace(title.GetString()))
                return title.GetString()!;
        }
        catch
        {
        }
        return fallback;
    }
}
