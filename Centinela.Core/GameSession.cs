using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Centinela.Core;

public enum SessionState { Idle, Checking, Starting, Protected, Reconnecting, Stopped, Error }

public sealed class StatusEventArgs : EventArgs
{
    public SessionState State { get; init; }
    public string Message { get; init; } = "";
    public IReadOnlyList<string>? Details { get; init; }
}

public sealed record ConnectRequest(string GamePath, string ServerAddress, string ServerPassword, string Nickname, string UserId, string ApiKey);

/// <summary>
/// Orquesta una partida protegida:
/// 1. Revisa archivos (SHA-256) → 2. abre sesión en el backend → 3. lanza MOHAA conectado al servidor
/// → 4. envía heartbeats firmados mientras el juego esté abierto → 5. cierra la sesión al salir.
/// </summary>
public sealed partial class GameSession
{
    public event EventHandler<StatusEventArgs>? Status;
    public event EventHandler<string>? Log;

    private readonly ApiClient _api;
    public GameSession(ApiClient api) => _api = api;

    [GeneratedRegex(@"^[A-Za-z0-9.\-]{1,253}:[0-9]{1,5}$")] private static partial Regex ServerRx();
    [GeneratedRegex("[\"\\\\;\\r\\n]")] private static partial Regex UnsafeRx();

    public static string? Validate(ConnectRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.GamePath) || !File.Exists(r.GamePath)) return "No se encontró openmohaa.exe en la ruta indicada.";
        if (!Path.GetFileName(r.GamePath).Equals("openmohaa.exe", StringComparison.OrdinalIgnoreCase)) return "Debes seleccionar openmohaa.exe.";
        if (!ServerRx().IsMatch(r.ServerAddress.Trim())) return "Dirección de servidor inválida. Usa el formato ip:puerto (ej: 190.10.10.10:12203).";
        var port = int.Parse(r.ServerAddress.Trim().Split(':')[1]);
        if (port < 1 || port > 65535) return "Puerto inválido.";
        if (string.IsNullOrWhiteSpace(r.Nickname) || r.Nickname.Length > 32 || UnsafeRx().IsMatch(r.Nickname)) return "Nickname vacío o con caracteres no permitidos (\" ; \\).";
        if (r.ServerPassword.Length > 64 || UnsafeRx().IsMatch(r.ServerPassword) || r.ServerPassword.Contains(' ')) return "La contraseña del servidor tiene caracteres no permitidos.";
        if (string.IsNullOrWhiteSpace(r.UserId) || string.IsNullOrWhiteSpace(r.ApiKey)) return "Ingresa tu User ID y API key.";
        return null;
    }

    public static string BuildArguments(ConnectRequest r)
    {
        var args = $"+set cl_playintro 0 +set name \"{r.Nickname}\"";
        if (!string.IsNullOrEmpty(r.ServerPassword)) args += $" +set password \"{r.ServerPassword}\"";
        args += $" +connect {r.ServerAddress.Trim()}";
        return args;
    }

    public async Task RunAsync(ConnectRequest req, CancellationToken ct)
    {
        var error = Validate(req);
        if (error != null) { Emit(SessionState.Error, error); return; }

        var root = Path.GetDirectoryName(req.GamePath)!;
        if (Process.GetProcessesByName("openmohaa").Length > 0)
        {
            Emit(SessionState.Error, "OpenMoHAA ya está abierto. Ciérralo y conecta desde el launcher.");
            return;
        }

        // 1. Archivos
        Emit(SessionState.Checking, "Verificando archivos del juego...");
        var scanner = new FileScanner(root);
        var (baseline, problems) = await Task.Run(() => { var f = scanner.Scan(out var p); return (f, p); }, ct);
        if (problems.Count > 0) { Emit(SessionState.Error, "Problemas con la carpeta del juego.", problems); return; }
        WriteLog($"{baseline.Count} archivos revisados.");

        // 2. Sesión
        Emit(SessionState.Starting, "Abriendo sesión protegida...");
        SessionInfo session;
        try { session = await _api.StartSessionAsync(req.UserId.Trim(), req.ApiKey.Trim(), req.Nickname, LauncherHash(), baseline, req.ServerAddress.Trim(), ct); }
        catch (ApiException ex) { Emit(SessionState.Error, ex.Message, Violations(ex)); return; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { Emit(SessionState.Error, "No se pudo conectar con el servidor del anticheat: " + ex.Message); return; }
        WriteLog($"Sesión abierta (IP vista por el servidor: {session.Ip}).");

        // 3. Juego
        Process game;
        try
        {
            game = Process.Start(new ProcessStartInfo(req.GamePath, BuildArguments(req)) { WorkingDirectory = root, UseShellExecute = false })
                   ?? throw new InvalidOperationException("Process.Start devolvió null");
        }
        catch (Exception ex)
        {
            await SafeEnd(session);
            Emit(SessionState.Error, "No se pudo iniciar MOHAA: " + ex.Message);
            return;
        }
        Emit(SessionState.Protected, "Conectado y protegido.");

        // 4. Heartbeats
        int beat = 0;
        int failures = 0;
        var interval = TimeSpan.FromSeconds(Math.Clamp(session.HeartbeatSeconds, 5, 60));
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var exited = await WaitForExitOrDelay(game, interval, ct);
                if (exited) break;
                beat++;

                List<ScannedFile>? changed = null;
                if (beat % 4 == 0) // re-escaneo cada ~4 latidos; usa caché, solo re-hashea lo que cambió
                {
                    var now = await Task.Run(() => scanner.Scan(out _), ct);
                    changed = FileScanner.Diff(baseline, now);
                    if (changed.Count > 0) WriteLog($"Cambios detectados en: {string.Join(", ", changed.Select(c => c.Path))}");
                    baseline = now;
                }

                try
                {
                    var payload = new
                    {
                        gameRunning = true,
                        gamePid = game.Id,
                        files = changed is { Count: > 0 } ? changed.Select(f => new { path = f.Path, sha256 = f.Sha256, size = f.Size }) : null,
                    };
                    var hb = await _api.HeartbeatAsync(session, payload, ct);
                    failures = 0;
                    if (hb.Action == "stop")
                    {
                        Emit(SessionState.Reconnecting, hb.Reason ?? "El servidor cerró la sesión.");
                        // Reintento automático (p.ej. tras un corte de internet). Si es un baneo o archivos malos, fallará y se informa.
                        try
                        {
                            var fresh = await Task.Run(() => scanner.Scan(out _), ct);
                            session = await _api.StartSessionAsync(req.UserId.Trim(), req.ApiKey.Trim(), req.Nickname, LauncherHash(), fresh, req.ServerAddress.Trim(), ct);
                            baseline = fresh;
                            Emit(SessionState.Protected, "Sesión restablecida. Protegido.");
                        }
                        catch (ApiException ex)
                        {
                            Emit(SessionState.Error, ex.Message + "\nEl servidor de juego te expulsará si sigues conectado.", Violations(ex));
                            return;
                        }
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
                {
                    failures++;
                    Emit(SessionState.Reconnecting, $"Sin conexión con el anticheat ({failures}). Reintentando...");
                }
            }
        }
        finally
        {
            await SafeEnd(session);
            Emit(SessionState.Stopped, "Juego cerrado. Sesión finalizada.");
        }
    }

    private static async Task<bool> WaitForExitOrDelay(Process p, TimeSpan delay, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(delay);
        try { await p.WaitForExitAsync(cts.Token); return true; }
        catch (OperationCanceledException) { return p.HasExited; }
    }

    private async Task SafeEnd(SessionInfo s)
    {
        try { using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5)); await _api.EndSessionAsync(s, cts.Token); }
        catch { /* la sesión expirará sola en el backend */ }
    }

    private static string LauncherHash()
    {
        try { return Environment.ProcessPath is { } p ? FileScanner.HashOfFile(p) : ""; }
        catch { return ""; }
    }

    private static List<string>? Violations(ApiException ex)
    {
        if (ex.Body is not { } b || !b.TryGetProperty("violations", out var v) || v.ValueKind != System.Text.Json.JsonValueKind.Array) return null;
        return v.EnumerateArray().Select(x => $"{x.GetProperty("detail").GetString()}: {x.GetProperty("path").GetString()}").ToList();
    }

    private void Emit(SessionState st, string msg, IReadOnlyList<string>? details = null)
    {
        WriteLog(msg + (details is { Count: > 0 } ? "\n  " + string.Join("\n  ", details) : ""));
        Status?.Invoke(this, new StatusEventArgs { State = st, Message = msg, Details = details });
    }

    private void WriteLog(string msg)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {msg}";
        Log?.Invoke(this, line);
        try { File.AppendAllText(Path.Combine(AppInfo.DataDir, "launcher.log"), line + Environment.NewLine); } catch { }
    }
}
