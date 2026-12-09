using System;
using System.Drawing;
using System.Drawing.Drawing2D;

internal enum WorkspaceTabIcon
{
    None,
    Edge,
    Chrome,
    PowerShell,
    PowerShellAdmin,
    Wsl,
    Floe
}

internal static class WorkspaceTabIconRenderer
{
    internal static void Draw(Graphics graphics, WorkspaceTabIcon kind, Rectangle bounds)
    {
        if (graphics == null || kind == WorkspaceTabIcon.None || bounds.Width < 8 || bounds.Height < 8) return;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var scale = Math.Min(bounds.Width, bounds.Height) / 16f;
        var x = bounds.X + (bounds.Width - 16f * scale) / 2f;
        var y = bounds.Y + (bounds.Height - 16f * scale) / 2f;
        if (kind == WorkspaceTabIcon.PowerShellAdmin)
        {
            DrawPowerShell(graphics, x, y, scale);
            DrawShield(graphics, x + 9.2f * scale, y + 9.2f * scale, 6.7f * scale);
            return;
        }
        if (kind == WorkspaceTabIcon.PowerShell) DrawPowerShell(graphics, x, y, scale);
        else if (kind == WorkspaceTabIcon.Edge) DrawEdge(graphics, x, y, scale);
        else if (kind == WorkspaceTabIcon.Chrome) DrawChrome(graphics, x, y, scale);
        else if (kind == WorkspaceTabIcon.Wsl) DrawWsl(graphics, x, y, scale);
        else if (kind == WorkspaceTabIcon.Floe) DrawFloe(graphics, x, y, scale);
    }

    private static GraphicsPath RoundRect(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void DrawPowerShell(Graphics g, float x, float y, float s)
    {
        using (var path = RoundRect(x + .5f * s, y + .5f * s, 15f * s, 15f * s, 3.2f * s))
        using (var fill = new LinearGradientBrush(new PointF(x, y), new PointF(x + 16 * s, y + 16 * s), Color.FromArgb(23, 68, 118), Color.FromArgb(12, 31, 55)))
        using (var border = new Pen(Color.FromArgb(104, 198, 240), 1.15f * s))
        {
            g.FillPath(fill, path); g.DrawPath(border, path);
        }
        using (var pen = new Pen(Color.White, 1.7f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLines(pen, new[] { new PointF(x + 4.2f * s, y + 5.2f * s), new PointF(x + 7.8f * s, y + 8.1f * s), new PointF(x + 4.2f * s, y + 11f * s) });
            g.DrawLine(pen, x + 8.7f * s, y + 11.2f * s, x + 12.1f * s, y + 11.2f * s);
        }
    }

    private static void DrawShield(Graphics g, float x, float y, float s)
    {
        using (var fill = new SolidBrush(Color.FromArgb(245, 184, 65)))
        using (var pen = new Pen(Color.FromArgb(48, 38, 20), Math.Max(1f, s * .55f)))
        using (var path = new GraphicsPath())
        {
            path.AddPolygon(new[] {
                new PointF(x + s * .5f, y), new PointF(x + s, y + s * .18f),
                new PointF(x + s * .88f, y + s * .65f), new PointF(x + s * .5f, y + s),
                new PointF(x + s * .12f, y + s * .65f), new PointF(x, y + s * .18f)
            });
            g.FillPath(fill, path); g.DrawPath(pen, path);
        }
    }

    private static void DrawEdge(Graphics g, float x, float y, float s)
    {
        using (var fill = new LinearGradientBrush(new PointF(x, y), new PointF(x + 16 * s, y + 16 * s), Color.FromArgb(45, 198, 205), Color.FromArgb(32, 105, 220)))
            g.FillEllipse(fill, x + .7f * s, y + .7f * s, 14.6f * s, 14.6f * s);
        using (var pen = new Pen(Color.FromArgb(238, 253, 255), 1.35f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawArc(pen, x + 2.2f * s, y + 3.5f * s, 11.4f * s, 8.8f * s, 192, 245);
            g.DrawLine(pen, x + 5.1f * s, y + 8.2f * s, x + 11.2f * s, y + 8.2f * s);
        }
    }

    private static void DrawChrome(Graphics g, float x, float y, float s)
    {
        var rect = new RectangleF(x + .6f * s, y + .6f * s, 14.8f * s, 14.8f * s);
        using (var red = new SolidBrush(Color.FromArgb(229, 72, 59)))
        using (var yellow = new SolidBrush(Color.FromArgb(242, 185, 52)))
        using (var green = new SolidBrush(Color.FromArgb(55, 166, 87)))
        {
            g.FillPie(red, rect.X, rect.Y, rect.Width, rect.Height, 210, 120);
            g.FillPie(yellow, rect.X, rect.Y, rect.Width, rect.Height, 330, 120);
            g.FillPie(green, rect.X, rect.Y, rect.Width, rect.Height, 90, 120);
        }
        using (var center = new SolidBrush(Color.FromArgb(39, 112, 206)))
        using (var ring = new Pen(Color.FromArgb(232, 244, 255), 1f * s))
        {
            g.FillEllipse(center, x + 5.15f * s, y + 5.15f * s, 5.7f * s, 5.7f * s);
            g.DrawEllipse(ring, x + 5.15f * s, y + 5.15f * s, 5.7f * s, 5.7f * s);
        }
    }

    private static void DrawWsl(Graphics g, float x, float y, float s)
    {
        using (var fill = new SolidBrush(Color.FromArgb(20, 24, 33)))
        using (var border = new Pen(Color.FromArgb(88, 101, 126), 1f * s))
        {
            g.FillEllipse(fill, x + .6f * s, y + .6f * s, 14.8f * s, 14.8f * s);
            g.DrawEllipse(border, x + .6f * s, y + .6f * s, 14.8f * s, 14.8f * s);
        }
        using (var body = new SolidBrush(Color.FromArgb(242, 246, 250)))
        {
            g.FillEllipse(body, x + 5.1f * s, y + 3.2f * s, 5.8f * s, 6.3f * s);
            g.FillEllipse(body, x + 3.5f * s, y + 7.4f * s, 9f * s, 6.2f * s);
        }
        using (var eye = new SolidBrush(Color.FromArgb(20, 24, 33)))
        {
            g.FillEllipse(eye, x + 6.4f * s, y + 5.3f * s, 1.1f * s, 1.1f * s);
            g.FillEllipse(eye, x + 8.6f * s, y + 5.3f * s, 1.1f * s, 1.1f * s);
        }
        using (var beak = new SolidBrush(Color.FromArgb(244, 165, 63)))
            g.FillPolygon(beak, new[] { new PointF(x + 7.2f * s, y + 7f * s), new PointF(x + 8.8f * s, y + 7f * s), new PointF(x + 8f * s, y + 8.3f * s) });
    }

    private static void DrawFloe(Graphics g, float x, float y, float s)
    {
        using (var path = RoundRect(x + .5f * s, y + .5f * s, 15f * s, 15f * s, 4f * s))
        using (var fill = new LinearGradientBrush(new PointF(x, y + 16 * s), new PointF(x + 16 * s, y), Color.FromArgb(28, 83, 142), Color.FromArgb(38, 188, 167)))
            g.FillPath(fill, path);
        using (var pen = new Pen(Color.White, 1.5f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(pen, x + 4.2f * s, y + 4.1f * s, x + 11.4f * s, y + 4.1f * s);
            g.DrawLine(pen, x + 4.2f * s, y + 4.1f * s, x + 4.2f * s, y + 11.5f * s);
            g.DrawLine(pen, x + 4.2f * s, y + 7.7f * s, x + 9.3f * s, y + 7.7f * s);
        }
        using (var wave = new Pen(Color.FromArgb(208, 244, 241), 1.1f * s))
            g.DrawArc(wave, x + 7.1f * s, y + 8.4f * s, 6.4f * s, 4.2f * s, 198, 148);
    }
}
