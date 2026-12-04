using System.Net.Http.Json;
using System.Text.Json;

namespace PlugDistrict.ClickerPro;

internal sealed class LicenseClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly string _baseUrl;
    private readonly string _deviceId;

    public LicenseClient(string baseUrl, string deviceId)
    {
        _baseUrl = baseUrl.TrimEnd('/');
        _deviceId = deviceId;
    }

    public async Task<(bool Ok, string Message)> ActivateAsync(string key)
    {
        try
        {
            using var response = await Http.PostAsJsonAsync($"{_baseUrl}/v1/licenses/activate",
                new { key, deviceId = _deviceId });
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (response.IsSuccessStatusCode)
                return (true, $"Activated: {json.GetProperty("plan").GetString()}");
            var error = json.TryGetProperty("error", out var value) ? value.GetString() : "activation_failed";
            return (false, error switch
            {
                "device_limit_reached" => "This license is already activated on another device.",
                "license_invalid_or_expired" => "That license is invalid, revoked, or expired.",
                _ => "Activation failed. Please check your key and try again."
            });
        }
        catch (Exception)
        {
            return (false, "Can't reach the license server. Check your connection and try again.");
        }
    }

    public async Task<bool> ValidateAsync(string key)
    {
        try
        {
            using var response = await Http.PostAsJsonAsync($"{_baseUrl}/v1/licenses/validate",
                new { key, deviceId = _deviceId });
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    public async Task DeactivateAsync(string key)
    {
        try
        {
            await Http.PostAsJsonAsync($"{_baseUrl}/v1/licenses/deactivate",
                new { key, deviceId = _deviceId });
        }
        catch { }
    }
}
