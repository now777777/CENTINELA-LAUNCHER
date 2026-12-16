using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using Centinela.Core;

namespace Centinela;

/// <summary>Ventana única del launcher. Toda la lógica vive en Centinela.Core (GameSession).</summary>
public sealed class MainForm : Form
{
    private const int W = 460, H = 748;      // tamaño base a 96 dpi
    private const int HeaderH = 94;
    private const int Pad = 28, Content = W - Pad * 2;

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    private readonly InputBox _gamePath = new(false, @"C:\...\openmohaa.exe");
    private readonly InputBox _server = new(false, "ip:puerto");
    private readonly InputBox _serverPass = new(true, "Si el servidor la pide");
    private readonly InputBox _nick = new(false, "Tu nombre en el juego");
    private readonly InputBox _userId = new(false, "Número de tu cuenta");
    private readonly InputBox _apiKey = new(true, "ac_...");
    private readonly FlatButton _connect = new() { Kind = BtnKind.Primary, Radius = 14, Font = Theme.BigButtonText, Text = "JUGAR CON CENTINELA" };
    private readonly StatusCard _status = new();
    private readonly TextBox _log = new();
    private readonly Label _footDot = new();
    private readonly Label _footText = new();

    private readonly Settings _settings = Settings.Load();
    private CancellationTokenSource? _cts;
    private Task? _running;
    private Image? _logo;

    public MainForm()
    {
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = $"{AppInfo.Name} {AppInfo.Version}";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        DoubleBuffered = true;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        ClientSize = new Size(W, H);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        _logo = LoadLogo();

        BuildHeader();
        BuildForm();

        LoadSettings();
        AcceptButton = _connect;
        FormClosing += OnClosing;
        Shown += async (_, _) => await CheckVersionAsync();
        SetStatus(SessionState.Idle, "Elige tu servidor y pulsa el botón. Centinela revisará tus archivos antes de entrar.");
        SetFooter(Theme.Faint, "Conectando con el servidor Centinela…");
    }

    // ---------- Construcción de la ventana ----------

    private void BuildHeader()
    {
        var logo = new PictureBox { Image = _logo, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent, TabStop = false };
        Place(logo, Pad, 22, 52, 52);

        var title = new Label { Text = "CENTINELA", Font = Theme.Title, ForeColor = Theme.Text, BackColor = Color.Transparent, AutoSize = true };
        Place(title, 90, 16, 0, 0);
        int titleW = TextRenderer.MeasureText("CENTINELA", Theme.Title).Width;

        var pill = new Pill("ANTICHEAT");
        Place(pill, 90 + titleW + 4, 26, pill.Width, pill.Height);

        var sub = new Label { Text = "MOHAAX.CL  ·  Medal of Honor: Allied Assault", Font = Theme.Small, ForeColor = Theme.Dim, BackColor = Color.Transparent, AutoSize = true };
        Place(sub, 92, 58, 0, 0);

        var min = new GlyphButton { IsClose = false };
        Place(min, W - Pad - 34 - 40, 28, 34, 34);
        min.Click += (_, _) => WindowState = FormWindowState.Minimized;
        var close = new GlyphButton { IsClose = true };
        Place(close, W - Pad - 34, 28, 34, 34);
        close.Click += (_, _) => Close();

        foreach (Control c in new Control[] { logo, title, sub, pill }) c.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) StartDrag(); };
    }

    private void BuildForm()
    {
        int y = HeaderH + 18;

        Place(Caption("RUTA DE OPENMOHAA.EXE"), Pad, y, Content, 16);
        Place(_gamePath, Pad, y + 20, Content - 108, 44);
        var browse = new FlatButton { Kind = BtnKind.Ghost, Text = "EXAMINAR", Radius = 10, Font = Theme.Caption };
        browse.Click += (_, _) => BrowseGame();
        Place(browse, Pad + Content - 100, y + 20, 100, 44);

        y += 78;
        int half = (Content - 12) / 2;
        Place(Caption("NICKNAME"), Pad, y, half, 16);
        Place(_nick, Pad, y + 20, half, 44);
        Place(Caption("ID DE CUENTA"), Pad + half + 12, y, half, 16);
        Place(_userId, Pad + half + 12, y + 20, half, 44);

        y += 78;
        Place(Caption("API KEY"), Pad, y, Content, 16);
        Place(_apiKey, Pad, y + 20, Content, 44);

        y += 78;
        Place(Caption("IP DEL SERVIDOR"), Pad, y, half, 16);
        Place(_server, Pad, y + 20, half, 44);
        Place(Caption("CONTRASEÑA DEL SERVIDOR"), Pad + half + 12, y, half, 16);
        Place(_serverPass, Pad + half + 12, y + 20, half, 44);

        y += 80;
        var live = new FlatButton { Kind = BtnKind.Ghost, Text = "SERVIDORES EN VIVO", Radius = 10, Font = Theme.Caption };
        live.Click += (_, _) => OpenPanel();
        Place(live, Pad, y, half, 40);
        var account = new FlatButton { Kind = BtnKind.Ghost, Text = "MI CUENTA", Radius = 10, Font = Theme.Caption };
        account.Click += (_, _) => OpenPanel();
        Place(account, Pad + half + 12, y, half, 40);

        y += 54;
        Place(_status, Pad, y, Content, 78);

        y += 92;
        _connect.Click += async (_, _) => await ConnectAsync();
        Place(_connect, Pad, y, Content, 56);

        y += 70;
        var logCard = new RoundedPanel { Fill = Theme.Field, Radius = 10, Padding = new Padding(10, 8, 6, 8) };
        _log.Multiline = true;
        _log.ReadOnly = true;
        _log.ScrollBars = ScrollBars.Vertical;
        _log.BorderStyle = BorderStyle.None;
        _log.BackColor = Theme.Field;
        _log.ForeColor = Theme.Faint;
        _log.Font = Theme.Mono;
        _log.Dock = DockStyle.Fill;
        logCard.Controls.Add(_log);
        Place(logCard, Pad, y, Content, 64);

        y += 76;
        _footDot.Text = "●";
        _footDot.AutoSize = false;
        _footDot.Font = new Font("Segoe UI", 8f);
        _footDot.BackColor = Color.Transparent;
        Place(_footDot, Pad, y, 14, 20);
        _footText.AutoSize = false;
        _footText.Font = Theme.Small;
        _footText.ForeColor = Theme.Dim;
        _footText.BackColor = Color.Transparent;
        _footText.TextAlign = ContentAlignment.MiddleLeft;
        Place(_footText, Pad + 16, y, 250, 20);
        var ver = new Label
        {
            Text = $"Centinela v{AppInfo.Version}", AutoSize = false, Font = Theme.Small, ForeColor = Theme.Faint,
            BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleRight,
        };
        Place(ver, W - Pad - 150, y, 150, 20);
    }

    private T Place<T>(T c, int x, int y, int w, int h) where T : Control
    {
        if (w > 0 && h > 0) c.SetBounds(x, y, w, h); else c.Location = new Point(x, y);
        Controls.Add(c);
        return c;
    }

    private static Label Caption(string text) => new()
    {
        Text = text, Font = Theme.Caption, ForeColor = Theme.Faint, BackColor = Color.Transparent, AutoSize = false,
    };

    private static Image? LoadLogo()
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png");
            return s == null ? null : new Bitmap(s);
        }
        catch { return null; }
    }

    // ---------- Pintado de la ventana ----------

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= 0x00020000; // WS_MINIMIZEBOX: permite minimizar desde la barra de tareas
            return cp;
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width <= 0 || Height <= 0) return;
        using var p = Theme.Round(new RectangleF(0, 0, Width, Height), 18f);
        Region = new Region(p);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = DeviceDpi / 96f;

        // brillo rojo suave detrás del logo
        using (var glow = new GraphicsPath())
        {
            glow.AddEllipse(-150 * s, -190 * s, 480 * s, 360 * s);
            using var pg = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(52, Theme.Accent), SurroundColors = new[] { Color.FromArgb(0, Theme.Accent) } };
            g.FillPath(pg, glow);
        }

        using (var line = new Pen(Theme.Border)) g.DrawLine(line, 0, HeaderH * s, Width, HeaderH * s);
        using var border = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 18f);
        using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, border);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && e.Y < HeaderH * (DeviceDpi / 96f)) StartDrag();
    }

    private void StartDrag()
    {
        ReleaseCapture();
        SendMessage(Handle, 0xA1, 0x2, 0); // WM_NCLBUTTONDOWN, HTCAPTION: arrastrar la ventana
    }

    // ---------- Acciones ----------

    private void BrowseGame()
    {
        using var dlg = new OpenFileDialog { Title = "Selecciona openmohaa.exe", Filter = "OpenMoHAA|openmohaa.exe|Ejecutables|*.exe", CheckFileExists = true };
        if (File.Exists(_gamePath.Value)) dlg.InitialDirectory = Path.GetDirectoryName(_gamePath.Value);
        if (dlg.ShowDialog(this) == DialogResult.OK) _gamePath.Value = dlg.FileName;
    }

    private static void OpenPanel()
    {
        try { Process.Start(new ProcessStartInfo(AppInfo.BackendUrl) { UseShellExecute = true }); }
        catch { /* sin navegador predeterminado */ }
    }

    private async Task ConnectAsync()
    {
        if (_running is { IsCompleted: false }) return;

        var req = new ConnectRequest(_gamePath.Value.Trim(), _server.Value.Trim(), _serverPass.Value, _nick.Value.Trim(), _userId.Value.Trim(), _apiKey.Value.Trim());
        var err = GameSession.Validate(req);
        if (err != null) { SetStatus(SessionState.Error, err); return; }

        SaveSettings();
        SetInputsEnabled(false);
        _cts = new CancellationTokenSource();

        var api = new ApiClient(AppInfo.BackendUrl);
        var session = new GameSession(api);
        session.Status += (_, e) => Ui(() => OnStatus(e));
        session.Log += (_, line) => Ui(() => AppendLog(line));

        _running = Task.Run(() => session.RunAsync(req, _cts.Token));
        try { await _running; }
        catch (Exception ex) { SetStatus(SessionState.Error, "Error inesperado: " + ex.Message); }
        finally
        {
            api.Dispose();
            SetInputsEnabled(true);
        }
    }

    private async Task CheckVersionAsync()
    {
        try
        {
            using var api = new ApiClient(AppInfo.BackendUrl);
            var v = await api.GetVersionAsync();
            var min = v.GetProperty("minVersion").GetString() ?? "0";
            var latest = v.GetProperty("latestVersion").GetString() ?? "0";
            SetFooter(Theme.Ok, "Servidor Centinela conectado");
            if (!VersionGte(AppInfo.Version, min))
            {
                SetStatus(SessionState.Error, $"Tu launcher ({AppInfo.Version}) está desactualizado. Descarga la versión {latest}.");
                _connect.Enabled = false;
                OfferDownload(v);
            }
            else if (!VersionGte(AppInfo.Version, latest))
            {
                AppendLog($"Hay una versión nueva disponible: {latest}.");
            }
        }
        catch (Exception ex)
        {
            SetFooter(Theme.Bad, "Sin conexión con el servidor Centinela");
            AppendLog("No se pudo consultar la versión: " + ex.Message);
        }
    }

    private void OfferDownload(System.Text.Json.JsonElement v)
    {
        if (!v.TryGetProperty("downloadUrl", out var u) || u.GetString() is not { Length: > 0 } url) return;
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        if (MessageBox.Show(this, "¿Abrir la página de descarga de la nueva versión?", "Actualización requerida", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private void OnStatus(StatusEventArgs e)
    {
        var msg = e.Message;
        if (e.Details is { Count: > 0 })
        {
            msg += "\n" + string.Join("\n", e.Details.Take(3)) + (e.Details.Count > 3 ? $"\n(+{e.Details.Count - 3} más, ver registro)" : "");
            if (e.State == SessionState.Error)
                MessageBox.Show(this, e.Message + "\n\n" + string.Join("\n", e.Details.Take(15)), "MOHAAX Centinela", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        SetStatus(e.State, msg);
    }

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (_running is { IsCompleted: false })
        {
            // Cerrar el launcher con el juego abierto = expulsión. Se avisa y se ofrece cerrar igual.
            var r = MessageBox.Show(this, "OpenMoHAA sigue abierto. Si cierras el anticheat serás expulsado del servidor.\n\n¿Cerrar de todas formas?",
                "MOHAAX Centinela", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) { e.Cancel = true; return; }
            _cts?.Cancel();
        }
        SaveSettings();
    }

    /// <summary>Ejecuta en el hilo de la UI; ignora si la ventana ya se está cerrando.</summary>
    private void Ui(Action a)
    {
        try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); }
        catch (InvalidOperationException) { } // incluye ObjectDisposedException
    }

    // ---------- Estado / ajustes ----------

    private void SetStatus(SessionState st, string text)
    {
        _status.Dot = st switch
        {
            SessionState.Protected => Theme.Ok,
            SessionState.Error => Theme.Bad,
            SessionState.Reconnecting or SessionState.Checking or SessionState.Starting => Theme.Warn,
            _ => Theme.Faint,
        };
        _status.Heading = st switch
        {
            SessionState.Protected => "PROTEGIDO",
            SessionState.Error => "NO SE PUDO ENTRAR",
            SessionState.Reconnecting => "RECONECTANDO",
            SessionState.Checking => "REVISANDO ARCHIVOS",
            SessionState.Starting => "ABRIENDO SESIÓN",
            SessionState.Stopped => "SESIÓN CERRADA",
            _ => "LISTO PARA JUGAR",
        };
        _status.Detail = text;
        _connect.Text = st switch
        {
            SessionState.Protected => "PROTEGIDO ✔",
            SessionState.Checking or SessionState.Starting => "REVISANDO…",
            _ => "JUGAR CON CENTINELA",
        };
        _connect.Kind = st == SessionState.Protected ? BtnKind.Success : BtnKind.Primary;
        _connect.Invalidate();
        if (st == SessionState.Protected) SetFooter(Theme.Ok, "Protección activa");
    }

    private void SetFooter(Color dot, string text)
    {
        _footDot.ForeColor = dot;
        _footText.Text = text;
    }

    private void AppendLog(string line)
    {
        if (_log.TextLength > 20000) _log.Text = _log.Text[^10000..];
        _log.AppendText(line + Environment.NewLine);
    }

    private void SetInputsEnabled(bool on)
    {
        foreach (var c in new Control[] { _gamePath, _server, _serverPass, _nick, _userId, _apiKey }) c.Enabled = on;
        _connect.Enabled = on;
    }

    private void LoadSettings()
    {
        _gamePath.Value = _settings.GamePath;
        _server.Value = _settings.ServerAddress;
        _serverPass.Value = _settings.ServerPassword;
        _nick.Value = _settings.Nickname;
        _userId.Value = _settings.UserId;
        _apiKey.Value = _settings.ApiKey;
    }

    private void SaveSettings()
    {
        try
        {
            _settings.GamePath = _gamePath.Value.Trim();
            _settings.ServerAddress = _server.Value.Trim();
            _settings.ServerPassword = _serverPass.Value;
            _settings.Nickname = _nick.Value.Trim();
            _settings.UserId = _userId.Value.Trim();
            _settings.ApiKey = _apiKey.Value.Trim();
            _settings.Save();
        }
        catch (Exception ex) { AppendLog("No se pudo guardar la configuración: " + ex.Message); }
    }

    private static bool VersionGte(string a, string b)
    {
        return Version.TryParse(a, out var va) && Version.TryParse(b, out var vb) ? va >= vb : true;
    }
}
