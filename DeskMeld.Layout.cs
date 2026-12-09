using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

public enum PaneSplitDirection { LeftRight, TopBottom }

public sealed class PaneBookmark
{
    public string Browser { get; set; }
    public string Url { get; set; }
    public bool Launcher { get; set; }
    public bool PrivateMode { get; set; }
    public string Kind { get; set; }
    public string WorkingDirectory { get; set; }
    public string WslDistribution { get; set; }
}

public sealed class PaneLayoutBookmark
{
    public int PaneIndex { get; set; }
    public PaneSplitDirection Direction { get; set; }
    public double Ratio { get; set; }
    public PaneLayoutBookmark First { get; set; }
    public PaneLayoutBookmark Second { get; set; }
    public PaneLayoutBookmark() { PaneIndex = -1; Ratio = 0.5; }
}

public sealed class WorkspaceBookmark
{
    public string Id { get; set; }
    public string Name { get; set; }
    public List<PaneBookmark> Panes { get; set; }
    public PaneLayoutBookmark Layout { get; set; }
    [DefaultValue(true)]
    public bool IsFavorite { get; set; }
    [DefaultValue(true)]
    public bool OpenOnStartup { get; set; }
    public WorkspaceBookmark() { Panes = new List<PaneBookmark>(); IsFavorite = true; OpenOnStartup = true; }
}

internal sealed class Workspace : Panel
{
    public bool NeedsAttention { get; set; }
    public string AttentionMessage { get; set; }
    public bool TitleLocked { get; set; }
    public WorkspaceTabIcon TabIcon { get; set; }

    private sealed class Node
    {
        public Control Pane;
        public Node First, Second;
        public PaneSplitDirection Direction;
        public double Ratio = 0.5;
        public Rectangle Bounds;
        public Divider Divider;
    }
    private sealed class Divider : Control
    {
        private readonly Workspace owner;
        private readonly Node node;
        public Divider(Workspace workspace, Node split)
        {
            owner = workspace; node = split; TabStop = true;
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.FromArgb(184, 191, 203); AccessibleRole = AccessibleRole.Grip;
            AccessibleName = "调整分屏比例"; AccessibleDescription = "拖动或使用方向键调整，双击或 Home 恢复均分";
            var menu = new ContextMenuStrip();
            foreach (var ratio in new[] { 0.25, 0.5, 0.75 })
            {
                var value = ratio;
                menu.Items.Add(((int)(value * 100)).ToString() + "% / " + ((int)((1 - value) * 100)).ToString() + "%", null, delegate { Change(value); });
            }
            ContextMenuStrip = menu; Disposed += delegate { menu.Dispose(); };
        }
        private void Change(double ratio) { node.Ratio = Math.Max(0.05, Math.Min(0.95, ratio)); owner.LayoutPanes(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { owner.ReleaseInput(); Focus(); Capture = true; } }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!Capture) return;
            var point = owner.Canvas.PointToClient(PointToScreen(e.Location));
            var size = node.Direction == PaneSplitDirection.LeftRight ? node.Bounds.Width : node.Bounds.Height;
            var position = node.Direction == PaneSplitDirection.LeftRight ? point.X - node.Bounds.Left : point.Y - node.Bounds.Top;
            if (size > Thickness) Change((double)position / (size - Thickness));
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Capture = false; }
        protected override void OnDoubleClick(EventArgs e) { base.OnDoubleClick(e); Change(0.5); }
        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Home || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Home) { Change(0.5); e.Handled = true; }
            else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up) { Change(node.Ratio - 0.02); e.Handled = true; }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down) { Change(node.Ratio + 0.02); e.Handled = true; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.FromArgb(184, 191, 203));
            var active = owner.ActivePane;
            if (active == null || active.IsDisposed) return;
            var pane = active.Bounds; var divider = Bounds;
            Rectangle segment = Rectangle.Empty;
            if (node.Direction == PaneSplitDirection.LeftRight && (pane.Right == divider.Left || pane.Left == divider.Right))
            {
                int top = Math.Max(pane.Top, divider.Top), bottom = Math.Min(pane.Bottom, divider.Bottom);
                if (bottom > top) segment = new Rectangle(0, top - divider.Top, Width, bottom - top);
            }
            else if (node.Direction == PaneSplitDirection.TopBottom && (pane.Bottom == divider.Top || pane.Top == divider.Bottom))
            {
                int left = Math.Max(pane.Left, divider.Left), right = Math.Min(pane.Right, divider.Right);
                if (right > left) segment = new Rectangle(left - divider.Left, 0, right - left, Height);
            }
            if (!segment.IsEmpty) using (var fill = new SolidBrush(Color.FromArgb(76, 194, 255))) e.Graphics.FillRectangle(fill, segment);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }
    // Preserve the original two adjoining one-pixel pane edges, without a gutter.
    private const int Thickness = 2;
    private void InvalidateDividers(Node node)
    {
        if (node == null || node.Pane != null) return;
        if (node.Divider != null) node.Divider.Invalidate();
        InvalidateDividers(node.First); InvalidateDividers(node.Second);
    }
    private Node root;
    private Control activePane;
    public string FavoriteId;
    public readonly Panel Canvas = new Panel();
    public readonly List<BrowserTile> Tiles = new List<BrowserTile>();
    public readonly List<BrowserLauncherTile> Launchers = new List<BrowserLauncherTile>();
    public readonly List<Control> Panes = new List<Control>();
    public Control ActivePane
    {
        get { return activePane; }
        set
        {
            if (IsDisposed || Disposing || activePane == value || (value != null && !Panes.Contains(value))) return;
            var previous = activePane as BrowserTile; if (previous != null) previous.ReleaseInputQueue();
            activePane = value; InvalidateDividers(root);
        }
    }
    public Workspace(string name)
    {
        Text = name; Dock = DockStyle.Fill; Margin = Padding.Empty;
        Canvas.Dock = DockStyle.Fill; Canvas.BackColor = Color.FromArgb(12, 12, 12);
        Canvas.Resize += delegate { LayoutPanes(); }; Controls.Add(Canvas);
    }
    private void ReleaseInput() { foreach (var tile in Tiles) tile.ReleaseInputQueue(); }
    public void AddPane(Control pane) { AddPane(pane, PaneSplitDirection.LeftRight); }
    public void AddPane(Control pane, PaneSplitDirection direction)
    {
        var leaf = new Node { Pane = pane };
        if (root == null) root = leaf;
        else root = Insert(root, ActivePane ?? Panes.Last(), leaf, direction);
        Panes.Add(pane); TrackPane(pane); Canvas.Controls.Add(pane); ActivePane = pane; LayoutPanes();
    }
    private Node Insert(Node node, Control target, Node leaf, PaneSplitDirection direction)
    {
        if (node.Pane == target) return new Node { First = node, Second = leaf, Direction = direction };
        if (node.Pane == null) { node.First = Insert(node.First, target, leaf, direction); node.Second = Insert(node.Second, target, leaf, direction); }
        return node;
    }
    public void RemovePane(Control pane)
    {
        root = Remove(root, pane); Panes.Remove(pane);
        if (ActivePane == pane) ActivePane = Panes.LastOrDefault();
        Canvas.Controls.Remove(pane); LayoutPanes();
    }
    private Node Remove(Node node, Control target)
    {
        if (node == null || node.Pane == target) return null;
        if (node.Pane != null) return node;
        node.First = Remove(node.First, target); node.Second = Remove(node.Second, target);
        if (node.First == null || node.Second == null)
        {
            if (node.Divider != null) node.Divider.Dispose();
            return node.First ?? node.Second;
        }
        return node;
    }
    public void ReplacePane(Control previous, Control next)
    {
        var index = Panes.IndexOf(previous); if (index < 0) return;
        Replace(root, previous, next); var selected = ActivePane == previous;
        next.Bounds = previous.Bounds; next.Padding = previous.Padding; Panes[index] = next;
        TrackPane(next); Canvas.Controls.Remove(previous);
        if (next.Parent != Canvas) Canvas.Controls.Add(next);
        if (selected) ActivePane = next; LayoutPanes();
    }
    private static void Replace(Node node, Control previous, Control next)
    {
        if (node == null) return;
        if (node.Pane == previous) node.Pane = next;
        else if (node.Pane == null) { Replace(node.First, previous, next); Replace(node.Second, previous, next); }
    }
    public void LayoutPanes() { if (!IsDisposed && !Disposing && root != null) { Arrange(root, Canvas.ClientRectangle); InvalidateDividers(root); } }
    private Size Minimum(Node node)
    {
        if (node.Pane != null) return new Size(100, 64);
        var a = Minimum(node.First); var b = Minimum(node.Second);
        return node.Direction == PaneSplitDirection.LeftRight ? new Size(a.Width + b.Width + Thickness, Math.Max(a.Height, b.Height)) : new Size(Math.Max(a.Width, b.Width), a.Height + b.Height + Thickness);
    }
    private void Arrange(Node node, Rectangle bounds)
    {
        node.Bounds = bounds;
        if (node.Pane != null)
        {
            node.Pane.Padding = Padding.Empty; node.Pane.Bounds = bounds;
            var browser = node.Pane as BrowserTile; if (browser != null) browser.UpdateViewport();
            return;
        }
        if (node.Divider == null) { node.Divider = new Divider(this, node); Canvas.Controls.Add(node.Divider); }
        bool horizontal = node.Direction == PaneSplitDirection.LeftRight;
        int extent = horizontal ? bounds.Width : bounds.Height;
        int bar = Math.Min(Thickness, Math.Max(0, extent)); int available = Math.Max(0, extent - bar);
        var firstMinimum = Minimum(node.First); var secondMinimum = Minimum(node.Second);
        int minA = horizontal ? firstMinimum.Width : firstMinimum.Height;
        int minB = horizontal ? secondMinimum.Width : secondMinimum.Height;
        int first = (int)Math.Round(available * node.Ratio);
        if (available >= minA + minB) first = Math.Max(minA, Math.Min(available - minB, first));
        first = Math.Max(0, Math.Min(available, first));
        Rectangle a, b, divider;
        if (horizontal)
        {
            a = new Rectangle(bounds.X, bounds.Y, first, bounds.Height);
            divider = new Rectangle(bounds.X + first, bounds.Y, bar, bounds.Height);
            b = new Rectangle(divider.Right, bounds.Y, available - first, bounds.Height);
        }
        else
        {
            a = new Rectangle(bounds.X, bounds.Y, bounds.Width, first);
            divider = new Rectangle(bounds.X, bounds.Y + first, bounds.Width, bar);
            b = new Rectangle(bounds.X, divider.Bottom, bounds.Width, available - first);
        }
        node.Divider.Cursor = horizontal ? Cursors.VSplit : Cursors.HSplit;
        node.Divider.Bounds = divider; node.Divider.BringToFront();
        Arrange(node.First, a); Arrange(node.Second, b);
    }
    private void TrackPane(Control pane)
    {
        pane.Enter += delegate { ActivePane = pane; };
        TrackClicks(pane, pane);
    }
    private void TrackClicks(Control child, Control pane)
    {
        child.MouseDown += delegate { ActivePane = pane; };
        foreach (Control item in child.Controls) TrackClicks(item, pane);
    }
    public PaneLayoutBookmark SaveLayout() { return SaveNode(root); }
    private PaneLayoutBookmark SaveNode(Node node)
    {
        if (node == null) return null;
        if (node.Pane != null) return new PaneLayoutBookmark { PaneIndex = Panes.IndexOf(node.Pane) };
        return new PaneLayoutBookmark { Direction = node.Direction, Ratio = node.Ratio, First = SaveNode(node.First), Second = SaveNode(node.Second) };
    }
    private void DisposeDividers(Node node)
    {
        if (node == null || node.Pane != null) return;
        DisposeDividers(node.First); DisposeDividers(node.Second); if (node.Divider != null) node.Divider.Dispose();
    }
    public bool RestoreLayout(PaneLayoutBookmark bookmark)
    {
        Node restored = null; var used = new HashSet<int>();
        try { restored = RestoreNode(bookmark, used, 0); if (used.Count != Panes.Count) restored = null; } catch (ArgumentException) { restored = null; }
        DisposeDividers(root);
        root = restored ?? Linear(0); LayoutPanes(); return restored != null;
    }
    private Node RestoreNode(PaneLayoutBookmark bookmark, HashSet<int> used, int depth)
    {
        if (bookmark == null || depth > 64) throw new ArgumentException("Invalid layout");
        if (bookmark.PaneIndex >= 0)
        {
            if (bookmark.PaneIndex >= Panes.Count || !used.Add(bookmark.PaneIndex) || bookmark.First != null || bookmark.Second != null) throw new ArgumentException("Invalid pane");
            return new Node { Pane = Panes[bookmark.PaneIndex] };
        }
        if (!Enum.IsDefined(typeof(PaneSplitDirection), bookmark.Direction) || Double.IsNaN(bookmark.Ratio) || Double.IsInfinity(bookmark.Ratio) || bookmark.Ratio < 0.05 || bookmark.Ratio > 0.95) throw new ArgumentException("Invalid split");
        return new Node { Direction = bookmark.Direction, Ratio = bookmark.Ratio, First = RestoreNode(bookmark.First, used, depth + 1), Second = RestoreNode(bookmark.Second, used, depth + 1) };
    }
    private Node Linear(int index)
    {
        if (index >= Panes.Count) return null;
        if (index == Panes.Count - 1) return new Node { Pane = Panes[index] };
        return new Node { First = new Node { Pane = Panes[index] }, Second = Linear(index + 1), Ratio = 1.0 / (Panes.Count - index) };
    }
}
