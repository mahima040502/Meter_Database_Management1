using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace MDMS.Web.Services.ApiClient;

public sealed record ApiCallResult<T>(T? Data, string? Error, int StatusCode)
{
    public bool Succeeded => Error is null && StatusCode is >= 200 and < 300;
}

public sealed record ApiFileResult(byte[]? Content, string? ContentType, string? FileName, string? Error, int StatusCode);

public sealed class ManagementApiClient(HttpClient http)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<ApiCallResult<T>> GetAsync<T>(string endpoint, CancellationToken ct = default)
    {
        try
        {
            using var response = await http.GetAsync(endpoint, ct);
            if (!response.IsSuccessStatusCode)
                return new(default, await ErrorAsync(response, ct), (int)response.StatusCode);

            var data = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
            return new(data, null, (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new(default, "Backend API is unavailable or returned an invalid response.", 502);
        }
    }

    public async Task<(string? Json, string? Error, int StatusCode)> GetRawJsonAsync(string endpoint, CancellationToken ct = default)
    {
        try
        {
            using var response = await http.GetAsync(endpoint, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                return (null, ParseErrorText(text, (int)response.StatusCode), (int)response.StatusCode);
            return (text, null, (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return (null, "Backend API is unavailable.", 502);
        }
    }

    public async Task<ApiCallResult<TRes>> PostJsonAsync<TReq, TRes>(string endpoint, TReq body, CancellationToken ct = default)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(endpoint, body, ct);
            if (!response.IsSuccessStatusCode)
                return new(default, await ErrorAsync(response, ct), (int)response.StatusCode);
            var data = await response.Content.ReadFromJsonAsync<TRes>(JsonOptions, ct);
            return new(data, null, (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new(default, "Backend API request failed.", 502);
        }
    }

    public async Task<string?> PostAsync<T>(string endpoint, T body, CancellationToken ct = default)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(endpoint, body, ct);
            return response.IsSuccessStatusCode ? null : await ErrorAsync(response, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Backend API is unavailable.";
        }
    }

    public async Task<string?> PostEmptyAsync(string endpoint, CancellationToken ct = default)
    {
        try
        {
            using var response = await http.PostAsync(endpoint, null, ct);
            return response.IsSuccessStatusCode ? null : await ErrorAsync(response, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Backend API is unavailable.";
        }
    }

    public async Task<string?> PutAsync<T>(string endpoint, T body, CancellationToken ct = default)
    {
        try
        {
            using var response = await http.PutAsJsonAsync(endpoint, body, ct);
            return response.IsSuccessStatusCode ? null : await ErrorAsync(response, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Backend API is unavailable.";
        }
    }

    public async Task<string?> PatchAsync<T>(string endpoint, T body, CancellationToken ct = default)
    {
        try
        {
            using var response = await http.PatchAsJsonAsync(endpoint, body, ct);
            return response.IsSuccessStatusCode ? null : await ErrorAsync(response, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Backend API is unavailable.";
        }
    }

    public async Task<string?> PatchEmptyAsync(string endpoint, CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Patch, endpoint);
            using var response = await http.SendAsync(request, ct);
            return response.IsSuccessStatusCode ? null : await ErrorAsync(response, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Backend API is unavailable.";
        }
    }

    public async Task<ApiCallResult<TRes>> UploadCsvAsync<TRes>(string endpoint, IFormFile file, CancellationToken ct = default)
    {
        try
        {
            using var content = new MultipartFormDataContent();
            await using var stream = file.OpenReadStream();
            using var fileContent = new StreamContent(stream);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
            content.Add(fileContent, "file", Path.GetFileName(file.FileName));

            using var response = await http.PostAsync(endpoint, content, ct);
            if (!response.IsSuccessStatusCode)
                return new(default, await ErrorAsync(response, ct), (int)response.StatusCode);

            var data = await response.Content.ReadFromJsonAsync<TRes>(JsonOptions, ct);
            return new(data, null, (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new(default, "CSV upload failed while communicating with Backend API.", 502);
        }
    }

    public async Task<ApiFileResult> DownloadAsync(string endpoint, CancellationToken ct = default)
    {
        try
        {
            using var response = await http.GetAsync(endpoint, ct);
            if (!response.IsSuccessStatusCode)
                return new(null, null, null, await ErrorAsync(response, ct), (int)response.StatusCode);

            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
            var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
                ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
                ?? "export";
            return new(bytes, contentType, fileName, null, (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new(null, null, null, "Backend API is unavailable.", 502);
        }
    }

    private static async Task<string> ErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            return "Your session has expired or is unauthorized. Please sign in again.";
        if (response.StatusCode == HttpStatusCode.Forbidden)
            return "You are not authorized to perform this operation.";

        var bodyText = await response.Content.ReadAsStringAsync(ct);
        return ParseErrorText(bodyText, (int)response.StatusCode);
    }

    private static string ParseErrorText(string bodyText, int statusCode)
    {
        try
        {
            using var doc = JsonDocument.Parse(bodyText);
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
        return $"Request failed (HTTP {statusCode}). Check required fields and permissions.";
    }
}
