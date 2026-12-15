using Centinela.Core;

namespace Centinela;

/// <summary>Ventana única del launcher. Toda la lógica vive en Centinela.Core (GameSession).</summary>
public sealed class MainForm : Form
{
    private static readonly Color Bg = Color.FromArgb(15, 17, 19);
    private static readonly Color Panel = Color.FromArgb(23, 26, 29);
    private static readonly Color Line = Color.FromArgb(38, 42, 47);
    private static readonly Color Fg = Color.FromArgb(230, 228, 223);
    private static readonly Color Muted = Color.FromArgb(139, 143, 148);
    private static readonly Color Accent = Color.FromArgb(201, 162, 39);
    private static readonly Color Ok = Color.FromArgb(76, 175, 122);
    private static readonly Color Warn = Color.FromArgb(217, 164, 59);
    private static readonly Color Bad = Color.FromArgb(214, 90, 74);

    private readonly TextBox _gamePath = Input();
    private readonly TextBox _server = Input();
    private readonly TextBox _serverPass = Input(password: true);
    private readonly TextBox _nick = Input();
    private readonly TextBox _userId = Input();
    private readonly TextBox _apiKey = Input(password: true);
    private readonly Button _connect = new();
    private readonly Label _status = new();
    private readonly TextBox _log = new();

    private readonly Settings _settings = Settings.Load();
    private CancellationTokenSource? _cts;
    private Task? _running;

    public MainForm()
    {
        Text = $"{AppInfo.Name} {AppInfo.Version}";
        BackColor = Bg;
        ForeColor = Fg;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(520, 640);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22), ColumnCount = 1, BackColor = Bg, AutoScroll = true };
        Controls.Add(layout);

        var title = new Label { Text = "CENTINELA", Font = new Font("Segoe UI", 18f, FontStyle.Bold), ForeColor = Fg, AutoSize = true, Margin = new Padding(0, 0, 0, 0) };
        var subtitle = new Label { Text = "MOHAAX · Anticheat para OpenMoHAA", ForeColor = Muted, AutoSize = true, Margin = new Padding(2, 0, 0, 14) };
        layout.Controls.Add(title);
        layout.Controls.Add(subtitle);

        layout.Controls.Add(Section("JUEGO"));
        var browse = SmallButton("Buscar...");
        browse.Click += (_, _) => BrowseGame();
        layout.Controls.Add(Field("Ruta de openmohaa.exe", _gamePath, browse));

        layout.Controls.Add(Section("SERVIDOR"));
        layout.Controls.Add(Field("Dirección (ip:puerto)", _server));
        layout.Controls.Add(Field("Contraseña del servidor (si tiene)", _serverPass));
        layout.Controls.Add(Field("Nickname", _nick));

        layout.Controls.Add(Section("CUENTA ANTICHEAT"));
        layout.Controls.Add(Field("User ID", _userId));
        layout.Controls.Add(Field("API key", _apiKey));

        _connect.Text = "CONECTAR";
        _connect.Height = 42;
        _connect.Dock = DockStyle.Top;
        _connect.FlatStyle = FlatStyle.Flat;
        _connect.FlatAppearance.BorderSize = 0;
        _connect.BackColor = Accent;
        _connect.ForeColor = Color.FromArgb(17, 17, 17);
        _connect.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        _connect.Margin = new Padding(0, 14, 0, 8);
        _connect.Cursor = Cursors.Hand;
        _connect.Click += async (_, _) => await ConnectAsync();
        layout.Controls.Add(_connect);

        _status.AutoSize = false;
        _status.Height = 40;
        _status.Dock = DockStyle.Top;
        _status.ForeColor = Muted;
        _status.Text = "Listo para conectar.";
        layout.Controls.Add(_status);

        _log.Multiline = true;
        _log.ReadOnly = true;
        _log.ScrollBars = ScrollBars.Vertical;
        _log.Height = 110;
        _log.Dock = DockStyle.Top;
        _log.BackColor = Panel;
        _log.ForeColor = Muted;
        _log.BorderStyle = BorderStyle.FixedSingle;
        _log.Font = new Font("Consolas", 8.5f);
        layout.Controls.Add(_log);

        LoadSettings();
        FormClosing += OnClosing;
        Shown += async (_, _) => await CheckVersionAsync();
    }

    // ---------- Acciones ----------

    private void BrowseGame()
    {
        using var dlg = new OpenFileDialog { Title = "Selecciona openmohaa.exe", Filter = "OpenMoHAA|openmohaa.exe|Ejecutables|*.exe", CheckFileExists = true };
        if (File.Exists(_gamePath.Text)) dlg.InitialDirectory = Path.GetDirectoryName(_gamePath.Text);
        if (dlg.ShowDialog(this) == DialogResult.OK) _gamePath.Text = dlg.FileName;
    }

    private async Task ConnectAsync()
    {
        if (_running is { IsCompleted: false }) return;

        var req = new ConnectRequest(_gamePath.Text.Trim(), _server.Text.Trim(), _serverPass.Text, _nick.Text.Trim(), _userId.Text.Trim(), _apiKey.Text.Trim());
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
            AppendLog("No se pudo consultar la versión: " + ex.Message);
        }
    }

    private void OfferDownload(System.Text.Json.JsonElement v)
    {
        if (!v.TryGetProperty("downloadUrl", out var u) || u.GetString() is not { Length: > 0 } url) return;
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        if (MessageBox.Show(this, "¿Abrir la página de descarga de la nueva versión?", "Actualización requerida", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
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
        catch (InvalidOperationException) { }
        catch (ObjectDisposedException) { }
    }

    // ---------- Estado / ajustes ----------

    private void SetStatus(SessionState st, string text)
    {
        _status.Text = text;
        _status.ForeColor = st switch
        {
            SessionState.Protected => Ok,
            SessionState.Error => Bad,
            SessionState.Reconnecting or SessionState.Checking or SessionState.Starting => Warn,
            _ => Muted,
        };
        _connect.Text = st == SessionState.Protected ? "PROTEGIDO ✔" : "CONECTAR";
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
        _gamePath.Text = _settings.GamePath;
        _server.Text = _settings.ServerAddress;
        _serverPass.Text = _settings.ServerPassword;
        _nick.Text = _settings.Nickname;
        _userId.Text = _settings.UserId;
        _apiKey.Text = _settings.ApiKey;
    }

    private void SaveSettings()
    {
        try
        {
            _settings.GamePath = _gamePath.Text.Trim();
            _settings.ServerAddress = _server.Text.Trim();
            _settings.ServerPassword = _serverPass.Text;
            _settings.Nickname = _nick.Text.Trim();
            _settings.UserId = _userId.Text.Trim();
            _settings.ApiKey = _apiKey.Text.Trim();
            _settings.Save();
        }
        catch (Exception ex) { AppendLog("No se pudo guardar la configuración: " + ex.Message); }
    }

    private static bool VersionGte(string a, string b)
    {
        return Version.TryParse(a, out var va) && Version.TryParse(b, out var vb) ? va >= vb : true;
    }

    // ---------- Helpers de UI ----------

    private static TextBox Input(bool password = false) => new()
    {
        BackColor = Color.FromArgb(12, 14, 16),
        ForeColor = Fg,
        BorderStyle = BorderStyle.FixedSingle,
        Dock = DockStyle.Fill,
        UseSystemPasswordChar = password,
    };

    private static Label Section(string text) => new()
    {
        Text = text,
        ForeColor = Accent,
        Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
        AutoSize = true,
        Margin = new Padding(0, 10, 0, 4),
    };

    private static Button SmallButton(string text)
    {
        var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, ForeColor = Fg, BackColor = Panel, Width = 90, Dock = DockStyle.Right, Cursor = Cursors.Hand };
        b.FlatAppearance.BorderColor = Line;
        return b;
    }

    private static Control Field(string label, TextBox box, Control? extra = null)
    {
        var p = new TableLayoutPanel { ColumnCount = extra == null ? 1 : 2, RowCount = 2, Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 0, 0, 6), BackColor = Bg };
        p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (extra != null) p.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        var l = new Label { Text = label, ForeColor = Muted, AutoSize = true, Margin = new Padding(0, 0, 0, 2) };
        p.Controls.Add(l, 0, 0);
        if (extra != null) p.SetColumnSpan(l, 2);
        p.Controls.Add(box, 0, 1);
        if (extra != null) { extra.Margin = new Padding(6, 0, 0, 0); extra.Height = box.Height; p.Controls.Add(extra, 1, 1); }
        return p;
    }
}
