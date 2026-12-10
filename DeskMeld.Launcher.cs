using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class ToolChoiceButton : Button
{
    public bool Selected;
    public bool IsTerminal;
    public bool Compact;
    private bool hovered;
    public ToolChoiceButton()
    {
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        ForeColor = Color.Gainsboro; Font = new Font("Segoe UI", 10);
        UseVisualStyleBackColor = false; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        MouseEnter += delegate { hovered = true; Invalidate(); }; MouseLeave += delegate { hovered = false; Invalidate(); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent.BackColor); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Rounded(0.5f, 0.5f, Width - 1, Height - 1, 8))
        using (var fill = new SolidBrush(Selected ? Color.FromArgb(25, 46, 60) : hovered ? Color.FromArgb(43, 43, 43) : Color.FromArgb(32, 32, 32)))
        using (var pen = new Pen(Selected || Focused ? Color.FromArgb(101, 177, 232) : Color.FromArgb(62, 62, 62)))
        {
            e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(pen, path);
        }
        using (var pen = new Pen(Selected ? Color.FromArgb(125, 195, 240) : Color.FromArgb(174, 180, 187), 1.4f))
        {
            e.Graphics.DrawRectangle(pen, 14, 14, 20, 17);
            if (IsTerminal) { e.Graphics.DrawLines(pen, new[] { new Point(18, 19), new Point(22, 23), new Point(18, 27) }); e.Graphics.DrawLine(pen, 25, 27, 30, 27); }
            else { e.Graphics.DrawLine(pen, 14, 20, 34, 20); e.Graphics.DrawLine(pen, 18, 17, 20, 17); }
        }
        TextRenderer.DrawText(e.Graphics, Text, Font, Compact ? new Rectangle(46, 0, Width - 76, Height) : new Rectangle(12, 41, Width - 24, 22), Enabled ? Color.Gainsboro : Color.Gray, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Selected) using (var pen = new Pen(Color.FromArgb(125, 195, 240), 1.5f)) e.Graphics.DrawLines(pen, new[] { new Point(Width - 25, 19), new Point(Width - 22, 22), new Point(Width - 17, 16) });
    }
    internal static GraphicsPath Rounded(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath(); float d = radius * 2;
        path.AddArc(x, y, d, d, 180, 90); path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90); path.AddArc(x, y + height - d, d, d, 90, 90); path.CloseFigure(); return path;
    }
}

internal sealed class PrivacyToggle : CheckBox
{
    public PrivacyToggle()
    {
        Text = "隐私浏览"; AccessibleName = "隐私浏览"; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent.BackColor); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = ToolChoiceButton.Rounded(1, (Height - 20) / 2, 36, 20, 10))
        using (var fill = new SolidBrush(Checked ? Color.FromArgb(101, 177, 232) : Color.FromArgb(70, 70, 70))) e.Graphics.FillPath(fill, path);
        using (var fill = new SolidBrush(Checked ? Color.FromArgb(20, 27, 32) : Color.FromArgb(221, 221, 221))) e.Graphics.FillEllipse(fill, Checked ? 20 : 4, (Height - 14) / 2, 14, 14);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(48, 0, Width - 48, Height), Color.Gainsboro, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(44, 2, Math.Max(0, Width - 46), Height - 4));
    }
    protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
}


internal sealed class LoadingIndicator : Control
{
    private readonly Timer timer = new Timer { Interval = 55 };
    private float angle;
    public LoadingIndicator()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent; timer.Tick += delegate { angle = (angle + 18) % 360; Invalidate(); };
        VisibleChanged += delegate { if (Visible) timer.Start(); else timer.Stop(); };
        Disposed += delegate { timer.Dispose(); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF((Width - 20) / 2f, (Height - 20) / 2f, 20, 20);
        using (var track = new Pen(Color.FromArgb(65, 65, 65), 2.4f))
        using (var arc = new Pen(Color.FromArgb(125, 195, 240), 2.4f))
        {
            e.Graphics.DrawEllipse(track, rect); e.Graphics.DrawArc(arc, rect, angle, 95);
        }
    }
}

internal sealed class DarkSelectRenderer : ToolStripProfessionalRenderer
{
    public DarkSelectRenderer() : base(new TabMenuColors()) { RoundedEdges = false; }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs args)
    {
        var font = args.TextFont ?? args.Item.Font;
        var color = !args.Item.Enabled ? Color.Gray : args.Item.Selected ? Color.White : Color.Gainsboro;
        var bounds = new Rectangle(14, 0, Math.Max(1, args.Item.Width - 26), args.Item.Height);
        TextRenderer.DrawText(args.Graphics, args.Text, font, bounds, color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        if (args.Item.Tag is bool && (bool)args.Item.Tag)
        {
            using (var brush = new SolidBrush(Color.FromArgb(101, 177, 232)))
                args.Graphics.FillRectangle(brush, 6, Math.Max(5, args.Item.Height / 2 - 6), 2, 12);
        }
    }
}

internal sealed class DarkSelect : Control
{
    private readonly List<string> items = new List<string>();
    private readonly ContextMenuStrip menu;
    private int selectedIndex = -1;
    private bool hovered, opened;

    public event EventHandler SelectedIndexChanged;

    public DarkSelect()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Color.FromArgb(38, 38, 38); ForeColor = Color.Gainsboro;
        Font = new Font("Segoe UI", 10);
        Height = 32; TabStop = true; Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.ComboBox;
        menu = new ContextMenuStrip
        {
            Renderer = new DarkSelectRenderer(),
            Font = Font,
            ShowImageMargin = false,
            ShowCheckMargin = false,
            Padding = new Padding(0, 4, 0, 4),
            BackColor = Color.FromArgb(30, 30, 30),
            ForeColor = Color.Gainsboro,
        };
        menu.Closed += delegate { opened = false; Invalidate(); };
        MouseEnter += delegate { hovered = true; Invalidate(); };
        MouseLeave += delegate { hovered = false; Invalidate(); };
        Disposed += delegate { menu.Dispose(); };
    }

    public List<string> Items { get { return items; } }
    public int PreferredHeight { get { return 32; } }
    public string SelectedItem { get { return selectedIndex >= 0 && selectedIndex < items.Count ? items[selectedIndex] : null; } }
    public int SelectedIndex
    {
        get { return selectedIndex; }
        set
        {
            var next = value >= 0 && value < items.Count ? value : -1;
            if (next == selectedIndex) return;
            selectedIndex = next; Text = SelectedItem ?? "";
            var handler = SelectedIndexChanged;
            if (handler != null) handler(this, EventArgs.Empty);
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        args.Graphics.Clear(Parent == null ? Color.FromArgb(24, 24, 24) : Parent.BackColor);
        if (Width < 12 || Height < 12) return;
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var active = Enabled && (hovered || Focused || opened);
        var border = !Enabled ? Color.FromArgb(58, 58, 58) : active ? Color.FromArgb(140, 190, 220) : Color.FromArgb(82, 82, 82);
        using (var path = ToolChoiceButton.Rounded(0.5f, 0.5f, Width - 1, Height - 1, 6))
        using (var fill = new SolidBrush(Enabled ? Color.FromArgb(38, 38, 38) : Color.FromArgb(32, 32, 32)))
        using (var pen = new Pen(border))
        {
            args.Graphics.FillPath(fill, path); args.Graphics.DrawPath(pen, path);
        }
        var text = SelectedItem ?? "";
        TextRenderer.DrawText(args.Graphics, text, Font, new Rectangle(12, 0, Math.Max(1, Width - 44), Height),
            Enabled ? ForeColor : Color.FromArgb(125, 125, 125), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        var centerX = Width - 19; var centerY = Height / 2;
        using (var pen = new Pen(Enabled ? Color.FromArgb(180, 188, 198) : Color.FromArgb(100, 100, 100), 1.5f))
            args.Graphics.DrawLines(pen, new[] { new Point(centerX - 4, centerY - 2), new Point(centerX, centerY + 2), new Point(centerX + 4, centerY - 2) });
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(args.Graphics, new Rectangle(3, 3, Math.Max(1, Width - 6), Height - 6), Color.Gainsboro, BackColor);
    }

    protected override void OnGotFocus(EventArgs args) { base.OnGotFocus(args); Invalidate(); }
    protected override void OnLostFocus(EventArgs args) { base.OnLostFocus(args); Invalidate(); }
    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        return key == Keys.Up || key == Keys.Down || key == Keys.Enter || key == Keys.Space || base.IsInputKey(keyData);
    }
    protected override void OnKeyDown(KeyEventArgs args)
    {
        base.OnKeyDown(args);
        if (!Enabled || items.Count == 0) return;
        if (args.Alt && args.KeyCode == Keys.Down) { OpenMenu(); args.Handled = true; args.SuppressKeyPress = true; return; }
        if (args.KeyCode == Keys.Down) { SelectedIndex = Math.Min(items.Count - 1, selectedIndex + 1); args.Handled = args.SuppressKeyPress = true; }
        else if (args.KeyCode == Keys.Up) { SelectedIndex = Math.Max(0, selectedIndex - 1); args.Handled = args.SuppressKeyPress = true; }
        else if (args.KeyCode == Keys.Enter || args.KeyCode == Keys.Space) { OpenMenu(); args.Handled = args.SuppressKeyPress = true; }
    }
    protected override void OnMouseDown(MouseEventArgs args)
    {
        base.OnMouseDown(args);
        if (args.Button != MouseButtons.Left || !Enabled) return;
        Focus();
        OpenMenu();
    }

    private void OpenMenu()
    {
        if (!Enabled || items.Count == 0) return;
        if (menu.Visible) { menu.Close(); return; }
        menu.SuspendLayout();
        menu.Items.Clear();
        for (var index = 0; index < items.Count; index++)
        {
            var item = new ToolStripMenuItem(items[index])
            {
                AutoSize = false,
                Width = Math.Max(120, Width - 2),
                Height = 32,
                Padding = new Padding(12, 0, 12, 0),
                Margin = Padding.Empty,
                Font = Font,
                ForeColor = Color.Gainsboro,
                Tag = index == selectedIndex,
                AccessibleName = items[index],
            };
            var selected = index;
            item.Click += delegate { SelectedIndex = selected; };
            menu.Items.Add(item);
        }
        menu.MinimumSize = new Size(Width, 0);
        menu.ResumeLayout();
        opened = true;
        menu.Show(this, new Point(0, Height + 2), ToolStripDropDownDirection.BelowRight);
        Invalidate();
    }
}

internal sealed class BrowserLauncherTile : Panel
{
    private static readonly string[] ToolKinds = { "msedge", "chrome", "powershell", WslShell.Kind };
    private readonly RoundedCard card;
    private readonly ToolChoiceButton[] choices;
    private readonly TextBox url;
    private readonly DarkSelect distributions;
    private readonly PrivacyToggle privacy;
    private readonly Label title, hint, fieldLabel, status, modeHint, distributionLabel;
    private readonly RoundedInput input;
    private readonly RoundedActionButton open;
    private readonly LoadingIndicator loader;
    private readonly Label loadingText;
    private readonly RoundedCard bookmarkCard;
    private readonly Label bookmarkTitle, bookmarkHint;
    private readonly LinkLabel floeHint;
    private readonly BookmarkTree bookmarks;
    private readonly List<BrowserBookmarkNode> bookmarkRoots = new List<BrowserBookmarkNode>();
    private readonly List<FloeSshSession> sshSessions = new List<FloeSshSession>();
    private Task<List<BrowserBookmarkNode>> bookmarkTask;
    private Task<FloeSshSessionResult> sshTask;
    private string bookmarkTaskKind;
    private int bookmarkLoadVersion, bookmarkAppliedVersion = -1;
    private int sshLoadVersion, sshAppliedVersion = -1;
    private bool startupLoading;
    public bool IsStartupLoading { get { return startupLoading; } }
    private bool layingOut;
    private bool scrollLayoutReady, scrollLayoutScheduled;
    private string kind = "msedge", browserUrl = "https://www.bing.com/", terminalDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private string wslDirectory = WslShell.Home;
    private readonly Task<string[]> distributionTask;
    public event Action<BrowserLauncherTile, string, string> Submit;
    public event Action<BrowserLauncherTile> Cancel;
    public event Action<BrowserLauncherTile, FloeSshSession> SshSelected;
    public event Action<BrowserLauncherTile> ModeChanged;
    public bool Busy { get; private set; }
    public bool PrivateMode { get { return privacy.Checked && !IsTerminal; } }
    public bool IsTerminal { get { return kind == "powershell" || kind == WslShell.Kind; } }
    public bool IsPowerShell { get { return kind == "powershell"; } }
    public string BrowserKind { get { return kind; } }
    public string FloeDataDirectory { get; private set; }
    public string Url { get { return url.Text.Trim(); } }
    public string WslDistribution { get { return (string)distributions.SelectedItem; } }
    public string SavedWslDistribution { get; set; }
    public BrowserLauncherTile(Task<string[]> distributionTask, string floeDataDirectory = null)
    {
        this.distributionTask = distributionTask;
        FloeDataDirectory = String.IsNullOrWhiteSpace(floeDataDirectory) ? FloeSshSessions.DefaultDirectory : floeDataDirectory;
        BackColor = Color.FromArgb(12, 12, 12); Margin = Padding.Empty; AutoScroll = false;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        card = new RoundedCard { Size = new Size(520, 428), BackColor = Color.FromArgb(24, 24, 24), BorderColor = Color.FromArgb(48, 48, 48), Radius = 14 };
        title = Label("新建窗格", 21, Color.FromArgb(241, 243, 245));
        hint = Label("选择常用工具，放进当前工作区", 10, Color.FromArgb(156, 162, 170));
        choices = new ToolChoiceButton[ToolKinds.Length];
        var names = new[] { "Microsoft Edge", "Google Chrome", "PowerShell", "WSL" };
        for (int i = 0; i < choices.Length; i++)
        {
            var value = ToolKinds[i]; choices[i] = new ToolChoiceButton { Text = names[i], AccessibleName = names[i], IsTerminal = i >= 2, Selected = i == 0, TabIndex = i };
            choices[i].Click += delegate { SelectTool(value); }; card.Controls.Add(choices[i]);
        }
        fieldLabel = Label("网页地址", 10, Color.FromArgb(211, 215, 221));
        url = new TextBox { Text = browserUrl, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 11), AccessibleName = "网页地址" };
        url.GotFocus += delegate { ClearAddressSelection(); };
        input = new RoundedInput(url) { Dock = DockStyle.None, TabIndex = 5 };
        distributionLabel = Label("WSL 发行版", 10, Color.FromArgb(211, 215, 221));
        distributions = new DarkSelect
        {
            AccessibleName = "WSL 发行版", TabIndex = 4, Enabled = false
        };
        privacy = new PrivacyToggle { Font = new Font("Segoe UI", 10), TabIndex = 6 };
        modeHint = Label("使用浏览器现有的登录状态", 9, Color.FromArgb(143, 150, 159));
        privacy.CheckedChanged += delegate { UpdateModeHint(); };
        open = new RoundedActionButton { Text = "打开网页  →", CornerRadius = 7, FillColor = Color.FromArgb(101, 177, 232), HoverColor = Color.FromArgb(129, 195, 241), DisabledColor = Color.FromArgb(57, 65, 73), TextColor = Color.FromArgb(13, 23, 30), Font = new Font("Segoe UI", 10), TabStop = true, TabIndex = 5, AccessibleName = "打开所选工具" };
        status = Label("", 9, Color.FromArgb(244, 154, 145));
        const string floeRepository = "https://github.com/JerryRun/floe";
        floeHint = new LinkLabel
        {
            Text = "Floe 软件来源：" + floeRepository,
            AutoSize = false, AutoEllipsis = true, Font = new Font("Segoe UI", 9),
            BackColor = Color.Transparent, ForeColor = Color.FromArgb(143, 150, 159), TextAlign = ContentAlignment.MiddleCenter,
            LinkColor = Color.FromArgb(125, 195, 240), ActiveLinkColor = Color.White,
            VisitedLinkColor = Color.FromArgb(125, 195, 240), LinkBehavior = LinkBehavior.HoverUnderline,
            AccessibleName = "Floe 软件来源（GitHub）", TabStop = true,
        };
        floeHint.LinkArea = new LinkArea("Floe 软件来源：".Length, floeRepository.Length);
        floeHint.LinkClicked += delegate
        {
            try { using (Process.Start(new ProcessStartInfo(floeRepository) { UseShellExecute = true })) { } }
            catch (Exception error) { MessageBox.Show(this, "无法打开 Floe GitHub 仓库：" + error.Message, "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        open.TabIndex = 7;
        loader = new LoadingIndicator { Visible = false };
        loadingText = Label("正在恢复工作区…", 10, Color.FromArgb(185, 191, 198), ContentAlignment.MiddleLeft);
        bookmarkCard = new RoundedCard { BackColor = Color.FromArgb(20, 20, 20), BorderColor = Color.FromArgb(48, 48, 48), Radius = 10, Visible = false };
        bookmarkTitle = Label("浏览器收藏夹", 10, Color.FromArgb(211, 215, 221));
        bookmarkHint = Label("", 9, Color.FromArgb(143, 150, 159));
        bookmarks = new BookmarkTree { TabIndex = 0 };
        bookmarks.ItemActivated += BookmarkActivated;
        bookmarkCard.Controls.Add(bookmarkTitle); bookmarkCard.Controls.Add(bookmarkHint); bookmarkCard.Controls.Add(bookmarks);
        card.Controls.AddRange(new Control[] { title, hint, distributionLabel, distributions, fieldLabel, input, privacy, modeHint, open, status, loader, loadingText, bookmarkCard }); Controls.Add(card); Controls.Add(floeHint);
        Resize += delegate { LayoutCard(); };
        open.Click += delegate { SubmitValue(); };
        url.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SubmitValue(); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; if (!Busy && Cancel != null) Cancel(this); }
        };
        ReloadBookmarks();
        LayoutCard();
    }
    private static Label Label(string text, float size, Color color, ContentAlignment align = ContentAlignment.MiddleLeft) { return new Label { Text = text, AutoSize = false, Font = new Font("Segoe UI", size), ForeColor = color, TextAlign = align, AutoEllipsis = true }; }
    private void LayoutCard()
    {
        if (layingOut || IsDisposed) return;
        layingOut = true;
        SuspendLayout();
        try
        {
        // Recompute overflow from the new viewport, not a stale auto-scroll display rectangle.
        AutoScroll = false; AutoScrollMinSize = Size.Empty;
        if (startupLoading)
        {
            card.BackColor = BackColor; card.BorderColor = BackColor;
            card.Size = new Size(Math.Min(360, Math.Max(220, ClientSize.Width - 32)), 104);
            card.Location = new Point(Math.Max(0, (ClientSize.Width - card.Width) / 2), Math.Max(16, (ClientSize.Height - card.Height) / 2));
            title.Visible = false; hint.Visible = false; fieldLabel.Visible = false; input.Visible = false; privacy.Visible = false; modeHint.Visible = false; open.Visible = false; status.Visible = false;
            distributionLabel.Visible = distributions.Visible = floeHint.Visible = false;
            bookmarkCard.Visible = false;
            foreach (var choice in choices) choice.Visible = false;
            loadingText.Visible = loader.Visible = true; loadingText.SetBounds(30, 0, card.Width - 60, card.Height); loader.SetBounds(4, (card.Height - 24) / 2, 24, 24);
            AutoScroll = false; AutoScrollMinSize = Size.Empty; return;
        }
        card.BackColor = Color.FromArgb(24, 24, 24); card.BorderColor = Color.FromArgb(48, 48, 48);
        title.Visible = hint.Visible = fieldLabel.Visible = input.Visible = open.Visible = true; status.Visible = status.Text.Length > 0;
        foreach (var choice in choices) choice.Visible = true;
        var wsl = kind == WslShell.Kind;
        privacy.Visible = !IsTerminal;
        modeHint.Visible = !IsTerminal || wsl;
        distributionLabel.Visible = distributions.Visible = wsl;
        floeHint.Visible = kind == "powershell";
        loadingText.Visible = loader.Visible = false;
        int available = Math.Max(96, ClientSize.Width - 16);
        const int bookmarkWidth = 196, bookmarkGap = 12;
        bool withBookmarks = (kind == "powershell" || !IsTerminal) && available >= 560;
        int formWidth = withBookmarks ? Math.Min(520, available - 48 - bookmarkWidth - bookmarkGap) : Math.Min(520, available);
        if (withBookmarks && formWidth < 320) withBookmarks = false;
        if (!withBookmarks) formWidth = Math.Min(520, available);
        bool compact = formWidth < (withBookmarks ? 336 : 380);
        int inset = compact ? 20 : 28, inner = formWidth - inset * 2;
        int formLeft = withBookmarks ? inset + bookmarkWidth + bookmarkGap : 0;
        int width = withBookmarks ? formLeft + formWidth : formWidth;
        int choicesTop = compact ? 104 : 110, rowHeight = compact ? 42 : 76;
        int columns = compact ? 1 : 2;
        int rows = (choices.Length + columns - 1) / columns;
        int choiceBottom = choicesTop + (rowHeight + 8) * rows - 8;
        int fieldTop = choiceBottom + (wsl ? 64 : 0);
        card.Size = new Size(width, choiceBottom + 248);
        card.Location = new Point(Math.Max(0, (ClientSize.Width - width) / 2), Math.Max(16, (ClientSize.Height - card.Height) / 2));
        title.SetBounds(formLeft + inset, 24, inner, 38); hint.SetBounds(formLeft + inset, 67, inner, 24);
        for (int i = 0; i < choices.Length; i++)
        {
            int column = i % columns;
            int choiceWidth = (inner - 8 * (columns - 1)) / columns;
            choices[i].SetBounds(formLeft + inset + (choiceWidth + 8) * column, choicesTop + (rowHeight + 8) * (i / columns),
                column == columns - 1 ? inner - column * (choiceWidth + 8) : choiceWidth, rowHeight);
            choices[i].Compact = compact;
        }
        distributionLabel.SetBounds(formLeft + inset, choiceBottom + 16, inner, 22);
        distributions.SetBounds(formLeft + inset, choiceBottom + 42, inner, distributions.PreferredHeight);
        fieldLabel.SetBounds(formLeft + inset, fieldTop + 22, inner, 22); input.SetBounds(formLeft + inset, fieldTop + 49, inner, 44);
        privacy.SetBounds(formLeft + inset, choiceBottom + 107, inner, 28); modeHint.SetBounds(formLeft + inset, wsl ? fieldTop + 103 : choiceBottom + 140, inner, 24);
        open.SetBounds(formLeft + inset, choiceBottom + 180, inner, 40); status.SetBounds(formLeft + inset, choiceBottom + 226, inner, status.Text.Length > 0 ? 44 : 0);
        if (wsl) { open.Top += 22; status.Top += 22; card.Height += 22; }
        if (status.Text.Length > 0) card.Height += 56;
        bookmarkCard.Visible = withBookmarks;
        if (withBookmarks)
        {
            bookmarkCard.SetBounds(inset, 24, bookmarkWidth, Math.Max(160, card.Height - 48));
            bookmarkTitle.SetBounds(16, 12, bookmarkWidth - 32, 22);
            bookmarkHint.SetBounds(16, 36, bookmarkWidth - 32, 20);
            bookmarks.SetBounds(8, 62, bookmarkWidth - 16, Math.Max(40, bookmarkCard.Height - 74));
        }
        if (floeHint.Visible)
        {
            var footerWidth = Math.Min(card.Width, available);
            var footerLeft = Math.Max(0, (ClientSize.Width - footerWidth) / 2);
            floeHint.SetBounds(footerLeft, card.Bottom + 10, footerWidth, 24);
        }
        var contentBottom = floeHint.Visible ? floeHint.Bottom : card.Bottom;
        // Native scroll bars are never useful before the pane has received its
        // first real size. Enabling them here made a new tab briefly show a
        // tiny control with both scroll bars in the upper-left corner.
        bool overflow = scrollLayoutReady && contentBottom + 16 > ClientSize.Height;
        AutoScroll = overflow;
        if (overflow)
        {
            // Use a vertical-only viewport. The card is already fitted to the
            // available width, so a horizontal scrollbar would only be noise.
            AutoScrollMinSize = new Size(0, contentBottom + 32);
            HorizontalScroll.Enabled = false;
            HorizontalScroll.Visible = false;
        }
        }
        finally { ResumeLayout(true); layingOut = false; }
    }

    protected override void OnVisibleChanged(EventArgs args)
    {
        base.OnVisibleChanged(args);
        if (Visible) ScheduleScrollLayout();
    }

    private void ScheduleScrollLayout()
    {
        if (scrollLayoutScheduled || !IsHandleCreated || IsDisposed) return;
        scrollLayoutScheduled = true;
        BeginInvoke((Action)delegate
        {
            scrollLayoutScheduled = false;
            if (IsDisposed || Disposing) return;
            scrollLayoutReady = true;
            LayoutCard();
        });
    }
    private void SelectTool(string value)
    {
        if (Busy || kind == value) return;
        if (kind == WslShell.Kind) wslDirectory = url.Text;
        else if (IsTerminal) terminalDirectory = url.Text;
        else browserUrl = url.Text;
        kind = value;
        var wsl = kind == WslShell.Kind;
        url.Text = wsl ? wslDirectory : IsTerminal ? terminalDirectory : browserUrl;
        fieldLabel.Text = wsl ? "Linux 工作目录" : IsTerminal ? "工作目录" : "网页地址"; url.AccessibleName = fieldLabel.Text;
        open.Text = wsl ? "启动 WSL  →" : IsTerminal ? "启动 PowerShell  →" : "打开网页  →";
        for (int i = 0; i < choices.Length; i++) { choices[i].Selected = ToolKinds[i] == kind; choices[i].Invalidate(); }
        status.Text = ""; UpdateLaunchAvailability(); UpdateModeHint(); ReloadBookmarks(); LayoutCard();
        if (wsl && IsHandleCreated) PopulateDistributions();
    }
    private void ReloadBookmarks()
    {
        sshLoadVersion++;
        if (kind == "powershell") { ReloadSshSessions(); return; }
        var version = ++bookmarkLoadVersion;
        bookmarkRoots.Clear();
        bookmarkTask = null; bookmarkTaskKind = null;
        bookmarkTitle.Text = kind == "chrome" ? "Chrome 收藏夹" : "Edge 收藏夹";
        bookmarks.AccessibleName = bookmarkTitle.Text;
        if (IsTerminal) { bookmarks.SetRoots(bookmarkRoots); bookmarkHint.Text = ""; return; }
        var cached = BrowserBookmarks.TryGetCached(kind);
        if (cached != null)
        {
            bookmarkRoots.AddRange(cached);
            bookmarkAppliedVersion = version;
            bookmarks.SetRoots(bookmarkRoots);
            bookmarkHint.Text = bookmarkRoots.Count == 0 ? "未找到浏览器收藏夹" : CountBookmarks(bookmarkRoots) + " 个网址";
            return;
        }
        bookmarks.SetRoots(bookmarkRoots);
        bookmarkHint.Text = "正在读取收藏夹…";
        var requestedKind = kind;
        bookmarkTaskKind = requestedKind;
        bookmarkTask = Task.Run(() => BrowserBookmarks.Load(requestedKind));
        bookmarkTask.ContinueWith(task => ApplyBookmarkTask(task, version, requestedKind), TaskScheduler.Default);
    }
    private void ReloadSshSessions()
    {
        var version = ++sshLoadVersion;
        sshSessions.Clear();
        sshTask = null;
        bookmarkTitle.Text = "Floe 会话";
        bookmarks.AccessibleName = bookmarkTitle.Text;
        var cached = FloeSshSessions.TryGetCached(FloeDataDirectory);
        if (cached != null)
        {
            ApplySshResult(cached);
            sshAppliedVersion = version;
        }
        else
        {
            bookmarks.SetRoots(new List<BrowserBookmarkNode>());
            bookmarkHint.Text = "正在读取 Floe 会话…";
        }
        sshTask = Task.Run(() => FloeSshSessions.LoadFrom(FloeDataDirectory));
        sshTask.ContinueWith(task => ApplySshTask(task, version), TaskScheduler.Default);
    }
    private void ApplySshTask(Task<FloeSshSessionResult> task, int version)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke((Action)delegate { ShowSshTask(task, version); }); }
        catch (InvalidOperationException) { }
    }
    private void ShowSshTask(Task<FloeSshSessionResult> task, int version)
    {
        if (IsDisposed || version != sshLoadVersion || version == sshAppliedVersion || kind != "powershell") return;
        sshAppliedVersion = version;
        if (task.Status == TaskStatus.RanToCompletion) ApplySshResult(task.Result);
        else
        {
            sshSessions.Clear();
            bookmarks.SetRoots(new List<BrowserBookmarkNode>());
            bookmarkHint.Text = "无法读取 Floe 会话配置";
        }
        LayoutCard();
    }
    private void ApplySshResult(FloeSshSessionResult result)
    {
        sshSessions.Clear();
        if (result != null) sshSessions.AddRange(result.Sessions);
        bookmarks.SetRoots(FloeSshSessions.BuildTree(sshSessions));
        if (result != null && !String.IsNullOrEmpty(result.Error)) bookmarkHint.Text = "无法读取 Floe 会话配置";
        else if (result == null || !result.ConfigFound) bookmarkHint.Text = "未找到 Floe 会话配置";
        else bookmarkHint.Text = sshSessions.Count == 0 ? "未找到 Floe 会话" : sshSessions.Count + " 个 Floe 会话";
    }
    private void BookmarkActivated(BrowserBookmarkNode node)
    {
        if (node == null) return;
        if (kind == "powershell")
        {
            var session = sshSessions.Find(item => String.Equals(item.ID, node.Payload, StringComparison.Ordinal));
            var handler = SshSelected;
            if (session != null && handler != null && !Busy) handler(this, session);
            return;
        }
        if (!String.IsNullOrWhiteSpace(node.Url)) url.Text = node.Url;
    }
    private void ApplyBookmarkTask(Task<List<BrowserBookmarkNode>> task, int version, string requestedKind)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke((Action)delegate { ShowBookmarkTask(task, version, requestedKind); }); }
        catch (InvalidOperationException) { }
    }
    private void ShowBookmarkTask(Task<List<BrowserBookmarkNode>> task, int version, string requestedKind)
    {
        if (IsDisposed || version != bookmarkLoadVersion || version == bookmarkAppliedVersion || IsTerminal || kind != requestedKind) return;
        bookmarkAppliedVersion = version;
        bookmarkRoots.Clear();
        if (task.Status == TaskStatus.RanToCompletion) bookmarkRoots.AddRange(task.Result);
        bookmarks.SetRoots(bookmarkRoots);
        bookmarkHint.Text = bookmarkRoots.Count == 0 ? "未找到浏览器收藏夹" : CountBookmarks(bookmarkRoots) + " 个网址";
        LayoutCard();
    }
    private static int CountBookmarks(IEnumerable<BrowserBookmarkNode> roots)
    {
        var count = 0;
        foreach (var root in roots) count += root.IsFolder ? CountBookmarks(root.Children) : 1;
        return count;
    }
    protected override void OnHandleCreated(EventArgs args)
    {
        base.OnHandleCreated(args);
        ScheduleScrollLayout();
        if (bookmarkTask != null) ApplyBookmarkTask(bookmarkTask, bookmarkLoadVersion, bookmarkTaskKind);
        if (sshTask != null) ApplySshTask(sshTask, sshLoadVersion);
        if (kind == WslShell.Kind) PopulateDistributions();
    }
    public void WhenWslDistributionsReady(Control owner, Action<Task<string[]>> completed)
    {
        distributionTask.ContinueWith(task =>
        {
            try
            {
                if (owner.IsHandleCreated && !IsDisposed)
                    owner.BeginInvoke((Action)delegate { if (!IsDisposed) completed(task); });
            }
            catch (InvalidOperationException) { }
        }, TaskScheduler.Default);
    }
    private void PopulateDistributions()
    {
        if (distributions.Items.Count > 0) return;
        if (distributionTask.IsCompleted)
        {
            ApplyDistributions(distributionTask);
            return;
        }
        modeHint.Text = "正在读取 WSL 发行版…";
        WhenWslDistributionsReady(this, ApplyDistributions);
    }
    private void ApplyDistributions(Task<string[]> task)
    {
        if (distributions.Items.Count > 0) return;
        try
        {
            var names = task.GetAwaiter().GetResult();
            distributions.Items.AddRange(names);
            var index = Array.FindIndex(names, name => String.Equals(name, SavedWslDistribution, StringComparison.OrdinalIgnoreCase));
            distributions.SelectedIndex = Math.Max(0, index);
            UpdateLaunchAvailability();
            UpdateModeHint();
        }
        catch (Exception error) { if (kind == WslShell.Kind) modeHint.Text = error.Message; }
    }
    private void UpdateLaunchAvailability()
    {
        distributions.Enabled = !Busy && distributions.Items.Count > 0;
        open.Enabled = !Busy && (kind != WslShell.Kind || distributions.SelectedIndex >= 0);
    }
    private void UpdateModeHint()
    {
        modeHint.Text = kind == WslShell.Kind ? "~ 表示发行版的主目录" : privacy.Checked ? "不使用普通会话的登录状态" : "使用浏览器现有的登录状态";
        var changed = ModeChanged; if (changed != null) changed(this);
    }
    private void SubmitValue() { if (!Busy && open.Enabled && Submit != null) Submit(this, kind, Url); }
    public void SetStartupLoading(string message)
    {
        Busy = true; startupLoading = true; loadingText.Text = message; LayoutCard();
    }
    public void SetBusy(string message) { Busy = true; SetEnabled(false); if (startupLoading) loadingText.Text = message; else { status.ForeColor = Color.Silver; status.Text = message; } LayoutCard(); }
    public void SetError(string message) { Busy = false; startupLoading = false; SetEnabled(true); status.ForeColor = Color.FromArgb(244, 154, 145); status.Text = message; status.Visible = true; LayoutCard(); FocusAddress(); }
    private void SetEnabled(bool value) { url.Enabled = privacy.Enabled = value; foreach (var choice in choices) choice.Enabled = value; UpdateLaunchAvailability(); }
    public void FocusBrowser() { FocusAddress(); }
    private void FocusAddress() { url.Focus(); ClearAddressSelection(); }
    private void ClearAddressSelection()
    {
        if (url.TextLength > 0 && url.SelectionLength == url.TextLength) url.Select(url.TextLength, 0);
    }
    public void SetUrl(string value) { url.Text = value; }
    public void SetBrowser(string value) { SelectTool(value); }
    public void SetPrivateMode(bool value) { privacy.Checked = value; }
}
