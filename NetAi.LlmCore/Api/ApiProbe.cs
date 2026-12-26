using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace NetAi.LlmCore.Api;

public enum ApiProbeStatus
{
    Ok,

    /// <summary>The server answered 401/403: key missing or wrong.</summary>
    Unauthorized,

    /// <summary>The model list was readable but does not contain the model.</summary>
    ModelNotFound,

    Unreachable
}

/// <param name="Models">Model ids from GET v1/models (empty when the list was not readable).</param>
public sealed record ApiProbeResult(ApiProbeStatus Status, IReadOnlyList<string> Models);

/// <summary>
///     Checks an OpenAI-compatible endpoint with GET "v1/models" (same base as the chat clients, see
///     <see cref="ApiUrl.NormalizeBase" />) and reads the model list for the model picker. When the list is not readable the
///     endpoint still counts as reachable.
/// </summary>
public static class ApiProbe
{
    public static async Task<ApiProbeResult> ProbeAsync(string url, string? key, string? model = null, HttpClient? http = null,
        CancellationToken ct = default)
    {
        if (!ApiUrl.IsValid(url))
        {
            return new ApiProbeResult(ApiProbeStatus.Unreachable, []);
        }

        var ownClient = http is null;
        http ??= new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        try
        {
            var normalized = ApiUrl.NormalizeBase(url) + "v1/models";
            var (status, body) = await GetAsync(http, normalized, key, ct).ConfigureAwait(false);

            // Some servers list their models only without "/v1" (e.g. an URL without /v1 that was entered on purpose)
            if (status is not HttpStatusCode.OK)
            {
                var legacy = url.Trim().TrimEnd('/') + "/models";
                if (!string.Equals(legacy, normalized, StringComparison.OrdinalIgnoreCase) &&
                    status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
                {
                    (status, body) = await GetAsync(http, legacy, key, ct).ConfigureAwait(false);
                }
            }

            if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new ApiProbeResult(ApiProbeStatus.Unauthorized, []);
            }

            if (status is not HttpStatusCode.OK)
            {
                return new ApiProbeResult(ApiProbeStatus.Unreachable, []);
            }

            var models = ReadModelIds(body) ?? [];
            if (models.Count > 0 && !string.IsNullOrWhiteSpace(model) && !ContainsModel(models, model))
            {
                return new ApiProbeResult(ApiProbeStatus.ModelNotFound, models);
            }

            return new ApiProbeResult(ApiProbeStatus.Ok, models);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or UriFormatException)
        {
            if (ct.IsCancellationRequested)
            {
                throw;
            }

            return new ApiProbeResult(ApiProbeStatus.Unreachable, []);
        }
        finally
        {
            if (ownClient)
            {
                http.Dispose();
            }
        }
    }

    /// <summary>Ollama lists "name:tag" (e.g. "llama3:latest") while users often enter only "llama3".</summary>
    public static bool ContainsModel(IEnumerable<string> models, string model)
    {
        var wanted = model.Trim();
        return models.Any(id => string.Equals(id, wanted, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(id, wanted + ":latest", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Model ids from an OpenAI-compatible /models answer (object with "data" or a plain array); null when not readable.</summary>
    public static List<string>? ReadModelIds(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            JsonElement? data = root.ValueKind == JsonValueKind.Array
                ? root
                : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Array
                    ? d
                    : null;

            if (data is not { } list)
            {
                return null;
            }

            var ids = new List<string>();
            foreach (var item in list.EnumerateArray())
            {
                var id = item.ValueKind == JsonValueKind.String
                    ? item.GetString()
                    : item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var idProp) &&
                      idProp.ValueKind == JsonValueKind.String
                        ? idProp.GetString()
                        : null;

                if (!string.IsNullOrWhiteSpace(id))
                {
                    ids.Add(id);
                }
            }

            return ids.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<(HttpStatusCode Status, string Body)> GetAsync(HttpClient http, string url, string? key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrWhiteSpace(key))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Trim());
        }

        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        var body = response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false) : "";
        return (response.StatusCode, body);
    }
}
