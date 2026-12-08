using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class BookmarkTree : Control
{
    private const int RowHeight = 26;
    private const int IndentWidth = 14;
    private const int ScrollbarWidth = 8;
    private const int ScrollbarMargin = 5;
    private const int WheelRows = 2;
    private sealed class Row
    {
        public BrowserBookmarkNode Node;
        public int Depth;
    }
    private readonly List<Row> rows = new List<Row>();
    private readonly HashSet<BrowserBookmarkNode> expanded = new HashSet<BrowserBookmarkNode>();
    private readonly ToolTip tooltip = new ToolTip();
    private List<BrowserBookmarkNode> roots = new List<BrowserBookmarkNode>();
    private BrowserBookmarkNode selected, hovered;
    private int scrollRow, wheelDelta;
    private bool draggingThumb, hoveringScrollbar;
    private int dragOffset;
    private string tooltipText;
    public event Action<BrowserBookmarkNode> ItemActivated;

    public BookmarkTree()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Color.FromArgb(20, 20, 20); ForeColor = Color.Gainsboro;
        Font = CreateListFont(); TabStop = true; Cursor = Cursors.Default;
        AccessibleRole = AccessibleRole.List; AccessibleName = "浏览器收藏夹";
    }

    private static Font CreateListFont()
    {
        foreach (var name in new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" })
        {
            try { return new Font(name, 9f); }
            catch (ArgumentException) { }
        }
        return new Font(FontFamily.GenericSansSerif, 9f);
    }

    public void SetRoots(List<BrowserBookmarkNode> value)
    {
        roots = value ?? new List<BrowserBookmarkNode>();
        expanded.Clear();
        foreach (var root in roots) expanded.Add(root);
        selected = null; hovered = null; scrollRow = 0; wheelDelta = 0; draggingThumb = false;
        RebuildRows();
        Invalidate();
    }

    private int VisibleRows { get { return Math.Max(1, Height / RowHeight); } }
    private int MaxScroll { get { return Math.Max(0, rows.Count - VisibleRows); } }
    private bool NeedsScrollbar { get { return rows.Count > VisibleRows; } }
    private int ContentRight { get { return Width - (NeedsScrollbar ? ScrollbarWidth + ScrollbarMargin * 2 + 2 : 0); } }

    private void RebuildRows()
    {
        rows.Clear();
        foreach (var root in roots) AddRows(root, 0);
        scrollRow = Math.Max(0, Math.Min(MaxScroll, scrollRow));
    }

    private void AddRows(BrowserBookmarkNode node, int depth)
    {
        rows.Add(new Row { Node = node, Depth = depth });
        if (!node.IsFolder || !expanded.Contains(node)) return;
        foreach (var child in node.Children) AddRows(child, depth + 1);
    }

    private void ScrollBy(int rowsToMove)
    {
        var next = Math.Max(0, Math.Min(MaxScroll, scrollRow + rowsToMove));
        if (next == scrollRow) return;
        scrollRow = next; Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        scrollRow = Math.Max(0, Math.Min(MaxScroll, scrollRow));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(BackColor);
        if (rows.Count == 0) return;

        var first = scrollRow; var last = Math.Min(rows.Count, first + VisibleRows);
        for (var index = first; index < last; index++)
        {
            var row = rows[index]; var y = (index - first) * RowHeight;
            var rowBounds = new Rectangle(0, y, Math.Max(0, ContentRight), RowHeight);
            if (row.Node == selected) using (var fill = new SolidBrush(Color.FromArgb(29, 57, 76))) e.Graphics.FillRectangle(fill, rowBounds);
            else if (row.Node == hovered) using (var fill = new SolidBrush(Color.FromArgb(37, 37, 37))) e.Graphics.FillRectangle(fill, rowBounds);

            var left = 8 + row.Depth * IndentWidth;
            if (row.Node.IsFolder) DrawChevron(e.Graphics, left, y + (RowHeight - 12) / 2, expanded.Contains(row.Node));
            else DrawBookmarkDot(e.Graphics, left + 3, y + (RowHeight - 6) / 2);

            var textLeft = left + 16;
            var textWidth = Math.Max(1, ContentRight - textLeft - 5);
            var color = row.Node == selected ? Color.White : row.Node.IsFolder ? Color.FromArgb(218, 224, 232) : Color.Gainsboro;
            TextRenderer.DrawText(e.Graphics, row.Node.Name, Font, new Rectangle(textLeft, y, textWidth, RowHeight), color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        if (NeedsScrollbar) DrawScrollbar(e.Graphics);
        if (Focused && ShowFocusCues && selected != null)
        {
            var index = rows.FindIndex(row => row.Node == selected);
            if (index >= scrollRow && index < Math.Min(rows.Count, scrollRow + VisibleRows))
            {
                var bounds = new Rectangle(1, (index - scrollRow) * RowHeight + 1, Math.Max(1, ContentRight - 2), RowHeight - 2);
                ControlPaint.DrawFocusRectangle(e.Graphics, bounds, Color.Gainsboro, BackColor);
            }
        }
    }

    private static void DrawChevron(Graphics graphics, int x, int y, bool open)
    {
        using (var brush = new SolidBrush(Color.FromArgb(150, 158, 168)))
        {
            if (open) graphics.FillPolygon(brush, new[] { new Point(x + 2, y + 4), new Point(x + 10, y + 4), new Point(x + 6, y + 9) });
            else graphics.FillPolygon(brush, new[] { new Point(x + 4, y + 2), new Point(x + 9, y + 6), new Point(x + 4, y + 10) });
        }
    }

    private static void DrawBookmarkDot(Graphics graphics, int x, int y)
    {
        using (var brush = new SolidBrush(Color.FromArgb(101, 177, 232))) graphics.FillEllipse(brush, x, y, 3, 3);
    }

    private Rectangle ScrollTrackRect { get { return new Rectangle(Width - ScrollbarWidth - ScrollbarMargin, 3, ScrollbarWidth, Math.Max(8, Height - 6)); } }

    private Rectangle ScrollThumbRect(Rectangle track)
    {
        var height = Math.Max(28, (int)Math.Round(track.Height * (double)VisibleRows / Math.Max(1, rows.Count)));
        height = Math.Min(track.Height, height);
        var travel = Math.Max(0, track.Height - height);
        var offset = MaxScroll == 0 ? 0 : (int)Math.Round(travel * (double)scrollRow / MaxScroll);
        return new Rectangle(track.X, track.Y + offset, track.Width, height);
    }

    private void DrawScrollbar(Graphics graphics)
    {
        var track = ScrollTrackRect;
        using (var path = Rounded(track.X, track.Y, track.Width, track.Height, 4))
        using (var fill = new SolidBrush(Color.FromArgb(29, 29, 29))) graphics.FillPath(fill, path);
        var thumb = ScrollThumbRect(track);
        using (var path = Rounded(thumb.X, thumb.Y, thumb.Width, thumb.Height, 4))
        using (var fill = new SolidBrush(draggingThumb || hoveringScrollbar ? Color.FromArgb(129, 195, 241) : Color.FromArgb(92, 99, 108))) graphics.FillPath(fill, path);
    }

    private static GraphicsPath Rounded(int x, int y, int width, int height, int radius)
    {
        var path = new GraphicsPath(); var diameter = radius * 2;
        path.AddArc(x, y, diameter, diameter, 180, 90); path.AddArc(x + width - diameter, y, diameter, diameter, 270, 90);
        path.AddArc(x + width - diameter, y + height - diameter, diameter, diameter, 0, 90); path.AddArc(x, y + height - diameter, diameter, diameter, 90, 90);
        path.CloseFigure(); return path;
    }

    private int RowIndexAt(int y)
    {
        if (y < 0 || y >= Height) return -1;
        var index = scrollRow + y / RowHeight;
        return index >= 0 && index < rows.Count ? index : -1;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        var handled = e as HandledMouseEventArgs;
        if (handled != null) handled.Handled = true;
        if (rows.Count == 0) return;
        wheelDelta += e.Delta;
        var notches = wheelDelta / 120;
        if (notches == 0) return;
        wheelDelta -= notches * 120;
        ScrollBy(-notches * WheelRows);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        if (NeedsScrollbar && ScrollTrackRect.Contains(e.Location))
        {
            var thumb = ScrollThumbRect(ScrollTrackRect);
            if (thumb.Contains(e.Location)) { draggingThumb = true; dragOffset = e.Y - thumb.Top; }
            else ScrollBy(e.Y < thumb.Top ? -VisibleRows : VisibleRows);
            Invalidate(); return;
        }
        var index = RowIndexAt(e.Y);
        if (index < 0) return;
        var node = rows[index].Node; selected = node;
        if (node.IsFolder)
        {
            if (expanded.Contains(node)) expanded.Remove(node); else expanded.Add(node);
            RebuildRows(); EnsureNodeVisible(node);
        }
        else Activate(node);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var scrollHover = NeedsScrollbar && ScrollTrackRect.Contains(e.Location);
        if (scrollHover != hoveringScrollbar) { hoveringScrollbar = scrollHover; Invalidate(); }
        if (draggingThumb && e.Button == MouseButtons.Left)
        {
            var track = ScrollTrackRect; var thumb = ScrollThumbRect(track);
            var travel = Math.Max(1, track.Height - thumb.Height);
            var ratio = Math.Max(0d, Math.Min(1d, (double)(e.Y - track.Top - dragOffset) / travel));
            scrollRow = (int)Math.Round(ratio * MaxScroll); Invalidate(); return;
        }
        var index = scrollHover ? -1 : RowIndexAt(e.Y);
        var next = index < 0 ? null : rows[index].Node;
        if (next != hovered)
        {
            hovered = next; Invalidate();
            var text = hovered == null ? null : hovered.IsFolder ? hovered.Name : hovered.Url;
            if (text != tooltipText) { tooltipText = text; tooltip.SetToolTip(this, text); }
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (draggingThumb) { draggingThumb = false; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hovered != null || hoveringScrollbar) { hovered = null; hoveringScrollbar = false; tooltipText = null; tooltip.SetToolTip(this, null); Invalidate(); }
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right:
            case Keys.PageUp: case Keys.PageDown: case Keys.Home: case Keys.End:
            case Keys.Enter: case Keys.Space:
                return true;
            default: return base.IsInputKey(keyData);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (rows.Count == 0) return;
        var index = selected == null ? -1 : rows.FindIndex(row => row.Node == selected);
        if (index < 0) index = 0;
        switch (e.KeyCode)
        {
            case Keys.Up: SelectIndex(index - 1); e.Handled = true; break;
            case Keys.Down: SelectIndex(index + 1); e.Handled = true; break;
            case Keys.PageUp: SelectIndex(index - VisibleRows); e.Handled = true; break;
            case Keys.PageDown: SelectIndex(index + VisibleRows); e.Handled = true; break;
            case Keys.Home: SelectIndex(0); e.Handled = true; break;
            case Keys.End: SelectIndex(rows.Count - 1); e.Handled = true; break;
            case Keys.Right: SelectIndex(index); ToggleOrChild(index); e.Handled = true; break;
            case Keys.Left: SelectIndex(index); CollapseOrParent(index); e.Handled = true; break;
            case Keys.Enter: case Keys.Space: ToggleOrSelect(index); e.Handled = true; break;
        }
    }

    private void SelectIndex(int index)
    {
        if (rows.Count == 0) return;
        index = Math.Max(0, Math.Min(rows.Count - 1, index));
        selected = rows[index].Node; EnsureVisible(index); Invalidate();
    }

    private void EnsureVisible(int index)
    {
        if (index < scrollRow) scrollRow = index;
        else if (index >= scrollRow + VisibleRows) scrollRow = index - VisibleRows + 1;
        scrollRow = Math.Max(0, Math.Min(MaxScroll, scrollRow));
    }

    private void EnsureNodeVisible(BrowserBookmarkNode node)
    {
        var index = rows.FindIndex(row => row.Node == node);
        if (index >= 0) EnsureVisible(index);
        scrollRow = Math.Max(0, Math.Min(MaxScroll, scrollRow));
    }

    private void ToggleOrSelect(int index)
    {
        var node = rows[index].Node;
        if (node.IsFolder) ToggleSelected(node);
        else Activate(node);
    }

    private void ToggleOrChild(int index)
    {
        var node = rows[index].Node;
        if (!node.IsFolder) return;
        if (!expanded.Contains(node)) { expanded.Add(node); RebuildRows(); EnsureNodeVisible(node); }
        else if (node.Children.Count > 0) SelectIndex(index + 1);
        Invalidate();
    }

    private void CollapseOrParent(int index)
    {
        var row = rows[index]; var node = row.Node;
        if (node.IsFolder && expanded.Contains(node)) { expanded.Remove(node); RebuildRows(); EnsureNodeVisible(node); Invalidate(); return; }
        for (var previous = index - 1; previous >= 0; previous--) if (rows[previous].Depth < row.Depth) { SelectIndex(previous); return; }
    }

    private void ToggleSelected(BrowserBookmarkNode node)
    {
        if (expanded.Contains(node)) expanded.Remove(node); else expanded.Add(node);
        RebuildRows(); EnsureNodeVisible(node); Invalidate();
    }

    private void Activate(BrowserBookmarkNode node)
    {
        var handler = ItemActivated;
        if (handler != null && !node.IsFolder) handler(node);
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tooltip.Dispose();
        base.Dispose(disposing);
    }
}
