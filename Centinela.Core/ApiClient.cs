using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Centinela.Core;

public sealed class ApiException : Exception
{
    public string Code { get; }
    public JsonElement? Body { get; }
    public ApiException(string code, string message, JsonElement? body = null) : base(message) { Code = code; Body = body; }
}

public sealed record SessionInfo(string SessionId, string Secret, int HeartbeatSeconds, string Ip);
public sealed record HeartbeatResult(string Action, string? Reason);

/// <summary>
/// Cliente HTTP del backend. Fuerza IPv4: el servidor de MOHAA ve al jugador por IPv4,
/// y el enforcer empareja jugador↔sesión por IP. Si el launcher hablara por IPv6, no calzarían.
/// </summary>
public sealed class ApiClient : IDisposable
{
    private readonly HttpClient _http;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public ApiClient(string baseUrl)
    {
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (ctx, ct) =>
            {
                var addrs = await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, AddressFamily.InterNetwork, ct);
                if (addrs.Length == 0) throw new HttpRequestException($"{ctx.DnsEndPoint.Host} no tiene dirección IPv4.");
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try { await socket.ConnectAsync(addrs, ctx.DnsEndPoint.Port, ct); return new NetworkStream(socket, ownsSocket: true); }
                catch { socket.Dispose(); throw; }
            },
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        _http = new HttpClient(handler) { BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"MOHAAX-AC/{AppInfo.Version}");
    }

    public async Task<JsonElement> GetVersionAsync(CancellationToken ct = default)
        => await ReadAsync(await _http.GetAsync("api/version", ct), ct);

    public async Task<SessionInfo> StartSessionAsync(string userId, string apiKey, string nickname, string launcherHash,
        IReadOnlyList<ScannedFile> files, string targetServer, CancellationToken ct = default)
    {
        var body = new
        {
            userId, apiKey, nickname, launcherHash, targetServer,
            launcherVersion = AppInfo.Version,
            files = files.Select(f => new { path = f.Path, sha256 = f.Sha256, size = f.Size }),
        };
        var res = await ReadAsync(await _http.PostAsJsonAsync("api/session/start", body, Json, ct), ct);
        return new SessionInfo(
            res.GetProperty("sessionId").GetString()!,
            res.GetProperty("secret").GetString()!,
            res.TryGetProperty("heartbeatSeconds", out var hb) ? hb.GetInt32() : 15,
            res.TryGetProperty("ip", out var ip) ? ip.GetString() ?? "" : "");
    }

    public async Task<HeartbeatResult> HeartbeatAsync(SessionInfo s, object payload, CancellationToken ct = default)
    {
        var res = await PostSignedAsync(s, "api/session/heartbeat", payload, ct);
        return new HeartbeatResult(res.GetProperty("action").GetString() ?? "continue",
            res.TryGetProperty("reason", out var r) ? r.GetString() : null);
    }

    public Task EndSessionAsync(SessionInfo s, CancellationToken ct = default)
        => PostSignedAsync(s, "api/session/end", new { }, ct);

    private async Task<JsonElement> PostSignedAsync(SessionInfo s, string path, object payload, CancellationToken ct)
    {
        var raw = JsonSerializer.Serialize(payload, Json);
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
        var sig = Sign(s.Secret, ts, nonce, raw);

        using var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(raw, Encoding.UTF8, "application/json") };
        req.Headers.Add("x-ac-session", s.SessionId);
        req.Headers.Add("x-ac-ts", ts);
        req.Headers.Add("x-ac-nonce", nonce);
        req.Headers.Add("x-ac-sig", sig);
        return await ReadAsync(await _http.SendAsync(req, ct), ct);
    }

    /// <summary>HMAC-SHA256(secret, "ts\nnonce\nbody") en hex. Debe calzar con backend/src/security.js.</summary>
    public static string Sign(string secret, string ts, string nonce, string rawBody)
    {
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{ts}\n{nonce}\n{rawBody}"));
        return Convert.ToHexString(mac).ToLowerInvariant();
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage res, CancellationToken ct)
    {
        using (res)
        {
            var text = await res.Content.ReadAsStringAsync(ct);
            JsonElement json;
            try { json = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text).RootElement.Clone(); }
            catch (JsonException) { throw new ApiException("BAD_RESPONSE", $"Respuesta inválida del servidor (HTTP {(int)res.StatusCode})."); }

            bool ok = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("ok", out var okEl) && okEl.ValueKind == JsonValueKind.True;
            if (res.IsSuccessStatusCode && ok) return json;

            string code = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("error", out var e) ? e.GetString() ?? "ERROR" : "HTTP_" + (int)res.StatusCode;
            string msg = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("message", out var m) ? m.GetString() ?? code : $"Error HTTP {(int)res.StatusCode}";
            throw new ApiException(code, msg, json);
        }
    }

    public void Dispose() => _http.Dispose();
}
