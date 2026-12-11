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
    Floe,
    EdgePrivate,
    ChromePrivate,
    AgentApproval
}

// All artwork is converted from the open-source SVG files in third-party/tab-icons
// by tools/tab-icons.py into bezier data inside a 16 x 16 box.
internal static class WorkspaceTabIconRenderer
{
    internal static void Draw(Graphics graphics, WorkspaceTabIcon kind, Rectangle bounds)
    {
        if (graphics == null || kind == WorkspaceTabIcon.None || bounds.Width < 8 || bounds.Height < 8) return;
        TabIconShape[] shapes;
        switch (kind)
        {
            case WorkspaceTabIcon.Edge: shapes = WorkspaceTabIconPaths.Edge; break;
            case WorkspaceTabIcon.EdgePrivate: shapes = WorkspaceTabIconPaths.EdgePrivate; break;
            case WorkspaceTabIcon.Chrome: shapes = WorkspaceTabIconPaths.Chrome; break;
            case WorkspaceTabIcon.ChromePrivate: shapes = WorkspaceTabIconPaths.ChromePrivate; break;
            case WorkspaceTabIcon.PowerShell: shapes = WorkspaceTabIconPaths.PowerShell; break;
            case WorkspaceTabIcon.PowerShellAdmin: shapes = WorkspaceTabIconPaths.PowerShellAdmin; break;
            case WorkspaceTabIcon.Wsl: shapes = WorkspaceTabIconPaths.Wsl; break;
            case WorkspaceTabIcon.Floe: shapes = WorkspaceTabIconPaths.Floe; break;
            case WorkspaceTabIcon.AgentApproval: shapes = WorkspaceTabIconPaths.AgentApproval; break;
            default: return;
        }
        DrawShapes(graphics, shapes, bounds);
    }

    internal static void DrawBell(Graphics graphics, Rectangle bounds)
    {
        if (graphics == null || bounds.Width < 8 || bounds.Height < 8) return;
        DrawShapes(graphics, WorkspaceTabIconPaths.Bell, bounds);
    }

    private static void DrawShapes(Graphics graphics, TabIconShape[] shapes, Rectangle bounds)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var scale = Math.Min(bounds.Width, bounds.Height) / 16f;
        var x = bounds.X + (bounds.Width - 16f * scale) / 2f;
        var y = bounds.Y + (bounds.Height - 16f * scale) / 2f;
        using (var path = new GraphicsPath())
            foreach (var shape in shapes)
            {
                path.Reset();
                path.FillMode = shape.EvenOdd ? FillMode.Alternate : FillMode.Winding;
                foreach (var subpath in shape.Subpaths)
                {
                    var points = new PointF[subpath.Length / 2];
                    for (var index = 0; index < points.Length; index++)
                        points[index] = new PointF(x + subpath[2 * index] * scale, y + subpath[2 * index + 1] * scale);
                    path.StartFigure();
                    path.AddBeziers(points);
                    path.CloseFigure();
                }
                // The stroke is centred on the outline, so filling afterwards keeps its outer half.
                if (!shape.Outline.IsEmpty)
                    using (var pen = new Pen(shape.Outline, scale)) graphics.DrawPath(pen, path);
                if (shape.Fill2.IsEmpty)
                {
                    using (var fill = new SolidBrush(shape.Fill)) graphics.FillPath(fill, path);
                }
                else
                {
                    var from = new PointF(x + shape.GradientFrom.X * scale, y + shape.GradientFrom.Y * scale);
                    var to = new PointF(x + shape.GradientTo.X * scale, y + shape.GradientTo.Y * scale);
                    using (var fill = new LinearGradientBrush(from, to, shape.Fill, shape.Fill2))
                        graphics.FillPath(fill, path);
                }
            }
    }
}
