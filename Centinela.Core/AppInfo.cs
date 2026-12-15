namespace Centinela.Core;

public static class AppInfo
{
    // Súbela en cada release y ajusta MIN_LAUNCHER_VERSION en el backend.
    public const string Version = "1.0.0";
    public const string Name = "MOHAAX Centinela";

    // Se puede cambiar sin recompilar con la variable de entorno CENTINELA_BACKEND.
    public const string DefaultBackendUrl = "https://ladder-ac-production.up.railway.app";

    public static string BackendUrl
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("CENTINELA_BACKEND");
            return string.IsNullOrWhiteSpace(env) ? DefaultBackendUrl : env.Trim().TrimEnd('/');
        }
    }

    public static string DataDir
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MOHAAX Centinela");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
