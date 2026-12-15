using Centinela.Core;

// Uso: Centinela.SelfTest <backendUrl> <userId> <apiKey> <carpetaJuego>
// Verifica que firma, sesión, heartbeat y cierre calcen con el backend Node.
if (args.Length < 4) { Console.Error.WriteLine("Uso: SelfTest <backendUrl> <userId> <apiKey> <carpetaJuego>"); return 2; }
var (url, userId, apiKey, root) = (args[0], args[1], args[2], args[3]);

int fails = 0;
void Check(bool cond, string what) { Console.WriteLine((cond ? "OK   " : "FAIL ") + what); if (!cond) fails++; }

var scanner = new FileScanner(root);
var files = scanner.Scan(out var problems);
Check(problems.Count == 0, $"escaneo sin problemas ({files.Count} archivos)");
Check(files.Any(f => f.Path == "openmohaa.exe"), "incluye openmohaa.exe");
Check(files.Any(f => f.Path.StartsWith("main/") && f.Path.EndsWith(".pk3")), "incluye PK3 de main");

using var api = new ApiClient(url);
var ver = await api.GetVersionAsync();
Check(ver.GetProperty("ok").GetBoolean(), "GET /api/version");

var s = await api.StartSessionAsync(userId, apiKey, "SelfTest", "", files, "127.0.0.1:12203");
Check(s.SessionId.Length > 10 && s.Secret.Length > 20, "sesión abierta");

var hb = await api.HeartbeatAsync(s, new { gameRunning = true, gamePid = 1 });
Check(hb.Action == "continue", "heartbeat firmado aceptado");

// Archivo cambiado durante la partida → el backend debe cerrar la sesión
var tampered = files.Select(f => f.Path.EndsWith(".pk3") ? f with { Sha256 = new string('0', 64) } : f).Where(f => f.Path.EndsWith(".pk3")).ToList();
hb = await api.HeartbeatAsync(s, new { gameRunning = true, files = tampered.Select(f => new { path = f.Path, sha256 = f.Sha256, size = f.Size }) });
Check(hb.Action == "stop", "PK3 modificado en partida → stop");

try { await api.StartSessionAsync(userId, "clave-mala", "x", "", files, "x:1"); Check(false, "clave mala rechazada"); }
catch (ApiException ex) { Check(ex.Code == "BAD_CREDENTIALS", "clave mala rechazada (" + ex.Code + ")"); }

var s2 = await api.StartSessionAsync(userId, apiKey, "SelfTest", "", files, "127.0.0.1:12203");
await api.EndSessionAsync(s2);
hb = await api.HeartbeatAsync(s2, new { gameRunning = true });
Check(hb.Action == "stop", "tras /end la sesión queda cerrada");

Check(GameSession.Validate(new ConnectRequest(Path.Combine(root, "openmohaa.exe"), "1.2.3.4:12203", "", "Nick\"; quit", userId, apiKey)) != null, "nick con comillas rechazado");
Check(GameSession.BuildArguments(new ConnectRequest("", "1.2.3.4:12203", "pw", "Jhon", "", "")) == "+set cl_playintro 0 +set name \"Jhon\" +set password \"pw\" +connect 1.2.3.4:12203", "argumentos del juego");

Console.WriteLine(fails == 0 ? "\nTODO OK" : $"\n{fails} FALLAS");
return fails == 0 ? 0 : 1;
