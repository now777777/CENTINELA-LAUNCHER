using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Centinela.Core;

public sealed class Settings
{
    public string GamePath { get; set; } = "";       // ruta completa a openmohaa.exe
    public string ServerAddress { get; set; } = "";  // host:puerto
    public string Nickname { get; set; } = "";
    public string UserId { get; set; } = "";
    public string ApiKeyProtected { get; set; } = "";  // cifrada con DPAPI (solo este usuario de Windows)
    public string ServerPasswordProtected { get; set; } = "";

    private static string FilePath => Path.Combine(AppInfo.DataDir, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { /* archivo dañado: se parte de cero */ }
        return new Settings();
    }

    public void Save() => File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));

    public string ApiKey
    {
        get => Dpapi.Unprotect(ApiKeyProtected);
        set => ApiKeyProtected = Dpapi.Protect(value);
    }

    public string ServerPassword
    {
        get => Dpapi.Unprotect(ServerPasswordProtected);
        set => ServerPasswordProtected = Dpapi.Protect(value);
    }
}

/// <summary>DPAPI vía crypt32 directo (sin paquete NuGet). En Linux/macOS guarda en base64 sin cifrar (solo pruebas).</summary>
internal static class Dpapi
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("MOHAAX-AC-v1");

    public static string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        var data = Encoding.UTF8.GetBytes(plain);
        if (!OperatingSystem.IsWindows()) return "plain:" + Convert.ToBase64String(data);
        return Convert.ToBase64String(Crypt(data, protect: true));
    }

    public static string Unprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        try
        {
            if (stored.StartsWith("plain:")) return Encoding.UTF8.GetString(Convert.FromBase64String(stored[6..]));
            if (!OperatingSystem.IsWindows()) return "";
            return Encoding.UTF8.GetString(Crypt(Convert.FromBase64String(stored), protect: false));
        }
        catch { return ""; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob { public int cbData; public IntPtr pbData; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob pDataIn, string? desc, ref DataBlob pEntropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DataBlob pDataIn, IntPtr desc, ref DataBlob pEntropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr h);

    private static byte[] Crypt(byte[] input, bool protect)
    {
        var inH = GCHandle.Alloc(input, GCHandleType.Pinned);
        var enH = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        try
        {
            var inBlob = new DataBlob { cbData = input.Length, pbData = inH.AddrOfPinnedObject() };
            var enBlob = new DataBlob { cbData = Entropy.Length, pbData = enH.AddrOfPinnedObject() };
            const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;
            bool ok = protect
                ? CryptProtectData(ref inBlob, "MOHAAX Centinela", ref enBlob, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out var outBlob)
                : CryptUnprotectData(ref inBlob, IntPtr.Zero, ref enBlob, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out outBlob);
            if (!ok) throw new InvalidOperationException("DPAPI falló: " + Marshal.GetLastWin32Error());
            try
            {
                var result = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
                return result;
            }
            finally { LocalFree(outBlob.pbData); }
        }
        finally { inH.Free(); enH.Free(); }
    }
}
