using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DevKit.Core.Auth;
using DevKit.Core.Configuration;
using DevKit.Core.OpenApi;

namespace DevKit.Core.Calls;

/// <summary>
/// Führt einen direkten Call gegen die API aus: Token, Dev-Header, Pfad-/Query-Auflösung, Timing —
/// und legt das Ergebnis in die History. Die SPA kennt nur diesen einen Weg zur API (Plan 6.1).
/// </summary>
public sealed class ApiCallService(
    IHttpClientFactory httpClientFactory,
    OperationIndex operations,
    DevTokenService tokens,
    WorkbenchSession session,
    CallHistory history,
    IOptions<DevKitOptions> options,
    DevKitConfig config,
    ILogger<ApiCallService> logger)
{
    private const int MaxResponseChars = 1_000_000;

    private string ApiUrl => options.Value.ApiUrl.TrimEnd('/');

    public async Task<ApiCallResult> ExecuteAsync(ApiCallRequest request, CancellationToken cancellationToken = default)
    {
        var context = session.Current;
        var user    = string.IsNullOrWhiteSpace(request.User) ? context.User : request.User.Trim();

        OperationDescriptor? operation = null;

        if (!string.IsNullOrWhiteSpace(request.OperationId))
            operation = await operations.ResolveAsync(request.Doc, request.OperationId!, cancellationToken);

        var method = (request.Method ?? operation?.Method ?? "GET").ToUpperInvariant();
        var path   = request.Path ?? operation?.Path;

        if (string.IsNullOrWhiteSpace(path))
            throw new DevKitException("Weder path noch (doc + operationId) angegeben.", 400);

        var resolvedPath = ResolvePath(path, request.PathParams);
        var url          = BuildUrl(resolvedPath, request.Query);
        var mandant      = string.IsNullOrWhiteSpace(request.Mandant) ? context.Mandant : request.Mandant.Trim();
        var token        = await tokens.GetTokenAsync(user, cancellationToken: cancellationToken);

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Authorization"]   = $"Bearer {token.AccessToken}",
            ["X-Client-Version"] = options.Value.ClientVersion,
            ["Accept"]           = "application/json"
        };

        // zusätzliche API-Header aus devkit.yaml (api.headers) — überschreiben die Defaults.
        foreach (var (name, value) in options.Value.ApiHeaders)
            headers[name] = value;

        // Header des primären Kontext-Slots (devkit.yaml); ohne Slots kein Kontext-Header.
        var slotHeader = config.Context.Count > 0 ? config.Context[0].Header : null;
        if (!string.IsNullOrWhiteSpace(mandant) && !string.IsNullOrWhiteSpace(slotHeader))
            headers[slotHeader!] = mandant;

        if (request.Headers is not null)
        {
            foreach (var (key, value) in request.Headers)
            {
                if (string.IsNullOrWhiteSpace(key))
                    continue;

                headers[key.Trim()] = value;
            }
        }

        var body        = request.RawBody ?? request.Body?.ToJsonString();
        var contentType = request.ContentType
                          ?? (request.RawBody is not null ? "text/plain" : body is not null ? "application/json" : null);

        using var message = new HttpRequestMessage(new HttpMethod(method), url);

        foreach (var (key, value) in headers)
        {
            if (key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                continue;

            message.Headers.TryAddWithoutValidation(key, value);
        }

        if (body is not null)
        {
            message.Content = new StringContent(body, Encoding.UTF8);
            message.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType!);
        }

        var stopwatch = Stopwatch.StartNew();

        ApiCallResult result;

        try
        {
            using var client   = httpClientFactory.CreateClient(DocStore.ClientName);
            using var response = await client.SendAsync(message, cancellationToken);

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            var truncated    = responseBody.Length > MaxResponseChars;

            stopwatch.Stop();

            result = new ApiCallResult
            {
                Id             = Guid.NewGuid().ToString("n")[..12],
                Timestamp      = DateTimeOffset.UtcNow,
                Doc            = operation?.Doc ?? request.Doc,
                OperationId    = operation?.OperationId ?? request.OperationId,
                Method         = method,
                Url            = url,
                RequestHeaders = Mask(headers),
                RequestBody    = body,
                Status         = (int)response.StatusCode,
                IsSuccess      = response.IsSuccessStatusCode,
                ContentType    = response.Content.Headers.ContentType?.ToString(),
                ResponseBody   = truncated ? responseBody[..MaxResponseChars] : responseBody,
                Truncated      = truncated,
                DurationMs     = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1),
                User           = user,
                Mandant        = mandant,
                System         = request.System
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            stopwatch.Stop();

            result = new ApiCallResult
            {
                Id             = Guid.NewGuid().ToString("n")[..12],
                Timestamp      = DateTimeOffset.UtcNow,
                Doc            = operation?.Doc ?? request.Doc,
                OperationId    = operation?.OperationId ?? request.OperationId,
                Method         = method,
                Url            = url,
                RequestHeaders = Mask(headers),
                RequestBody    = body,
                Status         = 0,
                IsSuccess      = false,
                DurationMs     = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1),
                User           = user,
                Mandant        = mandant,
                Error          = ex.Message,
                System         = request.System
            };
        }

        history.Add(result);

        logger.LogInformation(
            "{Method} {Url} → {Status} ({Duration}ms) als {User} ({Doc}.{Op})",
            result.Method,
            result.Url,
            result.Status,
            result.DurationMs,
            result.User,
            result.Doc,
            result.OperationId);

        return result;
    }

    private string ResolvePath(string path, Dictionary<string, string>? pathParams)
    {
        var missing = new List<string>();

        var resolved = System.Text.RegularExpressions.Regex.Replace(path, @"\{([^}]+)\}", match =>
        {
            var name = match.Groups[1].Value;

            string? value = null;

            if (pathParams is not null)
                value = pathParams
                    .FirstOrDefault(x => string.Equals(x.Key, name, StringComparison.OrdinalIgnoreCase))
                    .Value;

            if (string.IsNullOrWhiteSpace(value))
            {
                missing.Add(name);
                return match.Value;
            }

            return Uri.EscapeDataString(value);
        });

        if (missing.Count > 0)
            throw new DevKitException($"Pfadparameter fehlen: {string.Join(", ", missing)}", 400);

        return resolved;
    }

    private string BuildUrl(string path, Dictionary<string, string>? query)
    {
        var url = path.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? path
            : $"{ApiUrl}{(path.StartsWith('/') ? "" : "/")}{path}";

        if (query is null || query.Count == 0)
            return url;

        var pairs = query
            .Where(x => !string.IsNullOrWhiteSpace(x.Key))
            .SelectMany(x => ExpandQuery(x.Key, x.Value))
            .ToList();

        if (pairs.Count == 0)
            return url;

        var separator = url.Contains('?') ? "&" : "?";
        return url + separator + string.Join("&", pairs);
    }

    /// <summary>
    /// Ein Query-Wert darf mehrere Werte tragen: <c>"a,b"</c> oder ein JSON-Array
    /// (<c>["a","b"]</c>) werden zu mehreren <c>key=</c>-Paaren.
    /// </summary>
    private static IEnumerable<string> ExpandQuery(string key, string? value)
    {
        if (value is null)
            yield break;

        var trimmed = value.Trim();

        if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
        {
            var items = JsonSerializer.Deserialize<string?[]>(trimmed) ?? [];

            foreach (var item in items)
                if (item is not null)
                    yield return Pair(key, item);

            yield break;
        }

        yield return Pair(key, trimmed);
    }

    private static string Pair(string key, string value) =>
        $"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}";

    private static Dictionary<string, string> Mask(Dictionary<string, string> headers)
    {
        var copy = new Dictionary<string, string>(headers, StringComparer.OrdinalIgnoreCase);

        if (copy.TryGetValue("Authorization", out var auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            copy["Authorization"] = "Bearer <dev-token>";

        return copy;
    }
}
