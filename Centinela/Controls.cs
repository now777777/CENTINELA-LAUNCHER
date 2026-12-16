using System.Drawing.Drawing2D;

namespace Centinela;

/// <summary>Panel con esquinas redondeadas, relleno y borde.</summary>
internal class RoundedPanel : Panel
{
    public int Radius { get; set; } = 12;
    public Color Fill { get; set; } = Theme.Card;
    public Color Edge { get; set; } = Theme.Border;

    public RoundedPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius);
        using (var fill = new SolidBrush(Fill)) g.FillPath(fill, path);
        using (var pen = new Pen(Edge, 1f)) g.DrawPath(pen, path);
        base.OnPaint(e);
    }
}

/// <summary>Campo de texto con borde redondeado; opcionalmente oculta el contenido con un botón VER.</summary>
internal sealed class InputBox : RoundedPanel
{
    public TextBox Box { get; } = new();
    private readonly Label? _eye;

    public string Value
    {
        get => Box.Text;
        set => Box.Text = value ?? "";
    }

    public InputBox(bool secret = false, string placeholder = "")
    {
        Fill = Theme.Field;
        Radius = 10;
        Height = 44;

        Box.BorderStyle = BorderStyle.None;
        Box.BackColor = Theme.Field;
        Box.ForeColor = Theme.Text;
        Box.Font = Theme.Body;
        Box.PlaceholderText = placeholder;
        Box.UseSystemPasswordChar = secret;
        Controls.Add(Box);

        Box.GotFocus += (_, _) => { Edge = Theme.Accent; Invalidate(); };
        Box.LostFocus += (_, _) => { Edge = Theme.Border; Invalidate(); };
        Click += (_, _) => Box.Focus();

        if (secret)
        {
            _eye = new Label
            {
                Text = "VER",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Theme.Faint,
                BackColor = Theme.Field,
                Font = Theme.Caption,
                Cursor = Cursors.Hand,
            };
            _eye.Click += (_, _) =>
            {
                Box.UseSystemPasswordChar = !Box.UseSystemPasswordChar;
                _eye.Text = Box.UseSystemPasswordChar ? "VER" : "OCULTAR";
            };
            _eye.MouseEnter += (_, _) => _eye.ForeColor = Theme.Text;
            _eye.MouseLeave += (_, _) => _eye.ForeColor = Theme.Faint;
            Controls.Add(_eye);
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int right = 12;
        if (_eye != null)
        {
            _eye.SetBounds(Width - 68, 5, 62, Math.Max(10, Height - 10));
            right = 72;
        }
        Box.Width = Math.Max(10, Width - 14 - right);
        Box.Location = new Point(14, Math.Max(0, (Height - Box.Height) / 2));
    }
}

internal enum BtnKind { Primary, Ghost, Success }

/// <summary>Botón plano propio: degradado, esquinas redondeadas y estados hover/presionado.</summary>
internal sealed class FlatButton : Button
{
    public BtnKind Kind { get; set; } = BtnKind.Primary;
    public int Radius { get; set; } = 12;
    private bool _hot, _down;

    public FlatButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        BackColor = Theme.Bg;
        Cursor = Cursors.Hand;
        Font = Theme.ButtonText;
    }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Bg);
        using var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius);
        Color textColor;

        if (!Enabled && Kind != BtnKind.Success)
        {
            using var b = new SolidBrush(Theme.CardAlt);
            g.FillPath(b, path);
            textColor = Theme.Faint;
        }
        else if (Kind == BtnKind.Ghost)
        {
            using (var b = new SolidBrush(_hot ? Theme.CardAlt : Theme.Card)) g.FillPath(b, path);
            using (var pen = new Pen(_hot ? Theme.BorderHi : Theme.Border)) g.DrawPath(pen, path);
            textColor = Theme.Text;
        }
        else
        {
            Color c1 = Kind == BtnKind.Success ? Theme.Ok : Theme.AccentHi;
            Color c2 = Kind == BtnKind.Success ? Color.FromArgb(30, 160, 108) : Theme.AccentLo;
            if (_down) { c1 = ControlPaint.Dark(c1, 0.1f); c2 = ControlPaint.Dark(c2, 0.1f); }
            else if (_hot) { c1 = ControlPaint.Light(c1, 0.15f); c2 = ControlPaint.Light(c2, 0.15f); }
            using (var lg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)), c1, c2, LinearGradientMode.Vertical))
                g.FillPath(lg, path);
            textColor = Kind == BtnKind.Success ? Color.FromArgb(4, 38, 26) : Color.White;
        }

        TextRenderer.DrawText(g, Text, Font, ClientRectangle, textColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>Botones de la barra superior (minimizar / cerrar).</summary>
internal sealed class GlyphButton : Control
{
    public bool IsClose { get; set; }
    private bool _hot;

    public GlyphButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 10);
        Color fill = _hot ? (IsClose ? Color.FromArgb(150, Theme.Accent) : Theme.CardAlt) : Theme.Card;
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, path);

        float cx = Width / 2f, cy = Height / 2f, r = Width * 0.16f;
        using var gp = new Pen(_hot ? Color.White : Theme.Dim, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        if (IsClose)
        {
            g.DrawLine(gp, cx - r, cy - r, cx + r, cy + r);
            g.DrawLine(gp, cx + r, cy - r, cx - r, cy + r);
        }
        else
        {
            g.DrawLine(gp, cx - r, cy + r * 0.6f, cx + r, cy + r * 0.6f);
        }
    }
}

/// <summary>Etiqueta tipo "píldora" (por ejemplo ANTICHEAT).</summary>
internal sealed class Pill : Control
{
    public Color Tone { get; set; } = Theme.AccentHi;

    public Pill(string text)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = Theme.Caption;
        Text = text;
        TabStop = false;
        var sz = TextRenderer.MeasureText(text, Font);
        Size = new Size(sz.Width + 14, sz.Height + 5);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Height / 2f);
        using (var b = new SolidBrush(Color.FromArgb(34, Tone))) g.FillPath(b, path);
        using (var pen = new Pen(Color.FromArgb(130, Tone))) g.DrawPath(pen, path);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Tone,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
}

/// <summary>Tarjeta de estado: punto de color, título y detalle.</summary>
internal sealed class StatusCard : RoundedPanel
{
    private Color _dot = Theme.Faint;
    private string _heading = "";
    private string _detail = "";

    public Color Dot { get => _dot; set { _dot = value; Invalidate(); } }
    public string Heading { get => _heading; set { _heading = value; Invalidate(); } }
    public string Detail { get => _detail; set { _detail = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var glow = new SolidBrush(Color.FromArgb(55, _dot))) g.FillEllipse(glow, 14, 14, 20, 20);
        using (var b = new SolidBrush(_dot)) g.FillEllipse(b, 20, 20, 8, 8);
        TextRenderer.DrawText(g, _heading, Theme.BodyBold, new Rectangle(46, 10, Math.Max(10, Width - 58), 24), Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _detail, Theme.Small, new Rectangle(46, 34, Math.Max(10, Width - 58), Math.Max(10, Height - 40)), Theme.Dim,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
    }
}
