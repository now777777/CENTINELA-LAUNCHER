using System.Drawing.Drawing2D;

namespace Centinela;

/// <summary>Paleta y tipografías del launcher. Mismos azules oscuros y rojo de acento del panel del ladder.</summary>
internal static class Theme
{
    public static readonly Color Bg = Color.FromArgb(6, 10, 22);        // #060a16
    public static readonly Color Card = Color.FromArgb(14, 23, 48);     // #0e1730
    public static readonly Color CardAlt = Color.FromArgb(19, 31, 61);  // #131f3d
    public static readonly Color Field = Color.FromArgb(9, 15, 33);
    public static readonly Color Border = Color.FromArgb(28, 41, 73);   // #1c2949
    public static readonly Color BorderHi = Color.FromArgb(64, 84, 138);
    public static readonly Color Text = Color.FromArgb(238, 241, 251);  // #eef1fb
    public static readonly Color Dim = Color.FromArgb(154, 163, 196);   // #9aa3c4
    public static readonly Color Faint = Color.FromArgb(98, 109, 146);  // #626d92
    public static readonly Color Accent = Color.FromArgb(225, 29, 46);  // rojo del ladder
    public static readonly Color AccentHi = Color.FromArgb(255, 74, 92);
    public static readonly Color AccentLo = Color.FromArgb(190, 20, 36);
    public static readonly Color Ok = Color.FromArgb(61, 220, 151);
    public static readonly Color Warn = Color.FromArgb(245, 165, 36);
    public static readonly Color Bad = Color.FromArgb(255, 92, 108);

    public static readonly Font Body = new("Segoe UI", 10f);
    public static readonly Font BodyBold = new("Segoe UI Semibold", 10f);
    public static readonly Font Caption = new("Segoe UI Semibold", 7.5f);
    public static readonly Font Small = new("Segoe UI", 8.5f);
    public static readonly Font Title = new("Segoe UI Semibold", 20f);
    public static readonly Font ButtonText = new("Segoe UI Semibold", 10.5f);
    public static readonly Font BigButtonText = new("Segoe UI Semibold", 12f);
    public static readonly Font Mono = new("Consolas", 8.5f);

    /// <summary>Rectángulo con esquinas redondeadas.</summary>
    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        if (d <= 0f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
