using System.Security.Cryptography;

namespace Centinela.Core;

public sealed record ScannedFile(string Path, string Sha256, long Size);

/// <summary>
/// Calcula SHA-256 de los archivos que importan para el anticheat:
///  - openmohaa.exe y todas las DLL/ASI de la carpeta raíz (cgame, game, renderer, SDL2, OpenAL...)
///  - .pk3/.dll/.asi/.flt/.m3d de main, mainta y maintt
/// Las rutas se envían relativas a la carpeta del juego, con "/".
/// Usa caché por (tamaño, fecha) para que los re-escaneos durante la partida sean baratos.
/// </summary>
public sealed class FileScanner
{
    private static readonly string[] ModDirs = { "main", "mainta", "maintt" };
    private static readonly HashSet<string> DirExt = new(StringComparer.OrdinalIgnoreCase) { ".pk3", ".dll", ".asi", ".flt", ".m3d" };
    private static readonly HashSet<string> RootExt = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".asi", ".flt", ".m3d" };

    private readonly string _root;
    private readonly Dictionary<string, (long size, DateTime mtime, string hash)> _cache = new(StringComparer.OrdinalIgnoreCase);

    public FileScanner(string gameRoot) => _root = gameRoot;

    public IReadOnlyList<ScannedFile> Scan(out List<string> problems)
    {
        problems = new List<string>();
        var result = new List<ScannedFile>();

        foreach (var f in Directory.EnumerateFiles(_root))
        {
            var name = Path.GetFileName(f);
            if (!RootExt.Contains(Path.GetExtension(f))) continue;
            // De los .exe de la raíz solo importa el del juego.
            if (Path.GetExtension(f).Equals(".exe", StringComparison.OrdinalIgnoreCase) && !name.Equals("openmohaa.exe", StringComparison.OrdinalIgnoreCase)) continue;
            Add(result, f, name, problems);
        }

        foreach (var dirName in ModDirs)
        {
            var dir = Path.Combine(_root, dirName);
            if (!Directory.Exists(dir)) continue;
            if (IsReparsePoint(dir)) { problems.Add($"La carpeta {dirName} es un acceso directo/junction."); continue; }

            // Recursivo: un PK3 o DLL escondido en una subcarpeta también cuenta.
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                if (!DirExt.Contains(Path.GetExtension(f))) continue;
                var rel = dirName + "/" + Path.GetRelativePath(dir, f).Replace('\\', '/');
                Add(result, f, rel, problems);
            }
        }
        return result;
    }

    private void Add(List<ScannedFile> list, string full, string rel, List<string> problems)
    {
        try
        {
            if (IsReparsePoint(full)) { problems.Add($"{rel} es un enlace simbólico."); return; }
            var info = new FileInfo(full);
            if (_cache.TryGetValue(full, out var c) && c.size == info.Length && c.mtime == info.LastWriteTimeUtc)
            {
                list.Add(new ScannedFile(rel, c.hash, c.size));
                return;
            }
            string hash;
            using (var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
                hash = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
            _cache[full] = (info.Length, info.LastWriteTimeUtc, hash);
            list.Add(new ScannedFile(rel, hash, info.Length));
        }
        catch (IOException ex) { problems.Add($"No se pudo leer {rel}: {ex.Message}"); }
        catch (UnauthorizedAccessException) { problems.Add($"Sin permiso para leer {rel}."); }
    }

    /// <summary>Devuelve los archivos cuyo hash cambió respecto del escaneo anterior (o que aparecieron).</summary>
    public static List<ScannedFile> Diff(IReadOnlyList<ScannedFile> before, IReadOnlyList<ScannedFile> after)
    {
        var old = before.ToDictionary(f => f.Path, f => f.Sha256, StringComparer.OrdinalIgnoreCase);
        var changed = after.Where(f => !old.TryGetValue(f.Path, out var h) || h != f.Sha256).ToList();
        return changed;
    }

    private static bool IsReparsePoint(string path)
    {
        try { return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint); }
        catch { return false; }
    }

    public static string HashOfFile(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }
}
