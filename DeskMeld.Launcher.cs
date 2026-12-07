using System;
using System.Drawing;
using System.Drawing.Drawing2D;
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

internal sealed class BrowserLauncherTile : Panel
{
    private readonly RoundedCard card;
    private readonly ToolChoiceButton[] choices;
    private readonly TextBox url;
    private readonly PrivacyToggle privacy;
    private readonly Label title, hint, fieldLabel, status, modeHint;
    private readonly RoundedInput input;
    private readonly RoundedActionButton open;
    private readonly LoadingIndicator loader;
    private readonly Label loadingText;
    private bool startupLoading;
    public bool IsStartupLoading { get { return startupLoading; } }
    private bool layingOut;
    private string kind = "msedge", browserUrl = "https://www.bing.com/", terminalDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public event Action<BrowserLauncherTile, string, string> Submit;
    public event Action<BrowserLauncherTile> Cancel;
    public bool Busy { get; private set; }
    public bool PrivateMode { get { return privacy.Checked && kind != "powershell"; } }
    public string BrowserKind { get { return kind; } }
    public string Url { get { return url.Text.Trim(); } }
    public BrowserLauncherTile()
    {
        BackColor = Color.FromArgb(12, 12, 12); Margin = Padding.Empty; AutoScroll = true;
        card = new RoundedCard { Size = new Size(520, 428), BackColor = Color.FromArgb(24, 24, 24), BorderColor = Color.FromArgb(48, 48, 48), Radius = 14 };
        title = Label("新建窗格", 21, Color.FromArgb(241, 243, 245));
        hint = Label("选择常用工具，放进当前工作区", 10, Color.FromArgb(156, 162, 170));
        choices = new ToolChoiceButton[3];
        var names = new[] { "Microsoft Edge", "Google Chrome", "PowerShell" }; var kinds = new[] { "msedge", "chrome", "powershell" };
        for (int i = 0; i < choices.Length; i++)
        {
            var value = kinds[i]; choices[i] = new ToolChoiceButton { Text = names[i], AccessibleName = names[i], IsTerminal = i == 2, Selected = i == 0 };
            choices[i].Click += delegate { SelectTool(value); }; card.Controls.Add(choices[i]);
        }
        fieldLabel = Label("网页地址", 10, Color.FromArgb(211, 215, 221));
        url = new TextBox { Text = browserUrl, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 11), AccessibleName = "网页地址", TabIndex = 3 };
        input = new RoundedInput(url) { Dock = DockStyle.None };
        privacy = new PrivacyToggle { Font = new Font("Segoe UI", 10), TabIndex = 4 };
        modeHint = Label("使用浏览器现有的登录状态", 9, Color.FromArgb(143, 150, 159));
        privacy.CheckedChanged += delegate { UpdateModeHint(); };
        open = new RoundedActionButton { Text = "打开网页  →", CornerRadius = 7, FillColor = Color.FromArgb(101, 177, 232), HoverColor = Color.FromArgb(129, 195, 241), DisabledColor = Color.FromArgb(57, 65, 73), TextColor = Color.FromArgb(13, 23, 30), Font = new Font("Segoe UI", 10), TabStop = true, TabIndex = 5, AccessibleName = "打开所选工具" };
        status = Label("", 9, Color.FromArgb(244, 154, 145));
        loader = new LoadingIndicator { Visible = false };
        loadingText = Label("正在恢复工作区…", 10, Color.FromArgb(185, 191, 198), ContentAlignment.MiddleLeft);
        card.Controls.AddRange(new Control[] { title, hint, fieldLabel, input, privacy, modeHint, open, status, loader, loadingText }); Controls.Add(card);
        Resize += delegate { LayoutCard(); };
        open.Click += delegate { SubmitValue(); };
        url.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SubmitValue(); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; if (!Busy && Cancel != null) Cancel(this); }
        };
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
            card.Size = new Size(Math.Min(360, Math.Max(220, ClientSize.Width - 32)), 104);
            card.Location = new Point(Math.Max(0, (ClientSize.Width - card.Width) / 2), Math.Max(16, (ClientSize.Height - card.Height) / 2));
            title.Visible = false; hint.Visible = false; fieldLabel.Visible = false; input.Visible = false; privacy.Visible = false; modeHint.Visible = false; open.Visible = false; status.Visible = false;
            foreach (var choice in choices) choice.Visible = false;
            loadingText.Visible = loader.Visible = true; loadingText.SetBounds(30, 0, card.Width - 60, card.Height); loader.SetBounds(4, (card.Height - 24) / 2, 24, 24);
            AutoScroll = false; AutoScrollMinSize = Size.Empty; return;
        }
        title.Visible = hint.Visible = fieldLabel.Visible = input.Visible = open.Visible = true; status.Visible = status.Text.Length > 0;
        foreach (var choice in choices) choice.Visible = true;
        privacy.Visible = kind != "powershell"; modeHint.Visible = kind != "powershell";
        loadingText.Visible = loader.Visible = false;
        int width = Math.Max(196, Math.Min(520, ClientSize.Width - 32)); bool compact = width < 380;
        int inset = compact ? 20 : 28, inner = width - inset * 2;
        int choicesTop = compact ? 104 : 110, rowHeight = compact ? 42 : 76;
        int choiceBottom = choicesTop + (compact ? rowHeight * 3 + 16 : rowHeight);
        card.Size = new Size(width, choiceBottom + 248);
        card.Location = new Point(Math.Max(0, (ClientSize.Width - width) / 2), Math.Max(16, (ClientSize.Height - card.Height) / 2));
        title.SetBounds(inset, 24, inner, 38); hint.SetBounds(inset, 67, inner, 24);
        for (int i = 0; i < choices.Length; i++)
        {
            int choiceWidth = (inner - 16) / 3;
            choices[i].SetBounds(compact ? inset : inset + (choiceWidth + 8) * i, compact ? choicesTop + (rowHeight + 8) * i : choicesTop, compact ? inner : (i == 2 ? inner - 2 * (choiceWidth + 8) : choiceWidth), rowHeight);
            choices[i].Compact = compact;
        }
        fieldLabel.SetBounds(inset, choiceBottom + 22, inner, 22); input.SetBounds(inset, choiceBottom + 49, inner, 44);
        privacy.SetBounds(inset, choiceBottom + 107, inner, 28); modeHint.SetBounds(inset, choiceBottom + 140, inner, 24);
        open.SetBounds(inset, choiceBottom + 180, inner, 40); status.SetBounds(inset, choiceBottom + 226, inner, status.Text.Length > 0 ? 44 : 0);
        if (status.Text.Length > 0) card.Height += 56;
        bool overflow = card.Height + 32 > ClientSize.Height || card.Width + 32 > ClientSize.Width;
        AutoScroll = overflow;
        if (overflow) AutoScrollMinSize = new Size(card.Width + 32, card.Height + 32);
        }
        finally { ResumeLayout(true); layingOut = false; }
    }
    private void SelectTool(string value)
    {
        if (Busy || kind == value) return;
        if (kind == "powershell") terminalDirectory = url.Text; else browserUrl = url.Text;
        kind = value; bool terminal = value == "powershell";
        url.Text = terminal ? terminalDirectory : browserUrl;
        fieldLabel.Text = terminal ? "工作目录" : "网页地址"; url.AccessibleName = fieldLabel.Text;
        privacy.Visible = !terminal; open.Text = terminal ? "启动 PowerShell  →" : "打开网页  →";
        for (int i = 0; i < choices.Length; i++) { choices[i].Selected = i == (terminal ? 2 : kind == "chrome" ? 1 : 0); choices[i].Invalidate(); }
        status.Text = ""; UpdateModeHint(); LayoutCard();
    }
    private void UpdateModeHint() { modeHint.Text = kind == "powershell" ? "在所选目录中启动独立终端会话" : privacy.Checked ? "不使用普通会话的登录状态" : "使用浏览器现有的登录状态"; }
    private void SubmitValue() { if (!Busy && Submit != null) Submit(this, kind, Url); }
    public void SetStartupLoading(string message)
    {
        Busy = true; startupLoading = true; loadingText.Text = message; LayoutCard();
    }
    public void SetBusy(string message) { Busy = true; SetEnabled(false); if (startupLoading) loadingText.Text = message; else { status.ForeColor = Color.Silver; status.Text = message; } LayoutCard(); }
    public void SetError(string message) { Busy = false; startupLoading = false; SetEnabled(true); status.ForeColor = Color.FromArgb(244, 154, 145); status.Text = message; status.Visible = true; LayoutCard(); url.Focus(); }
    private void SetEnabled(bool value) { url.Enabled = privacy.Enabled = open.Enabled = value; foreach (var choice in choices) choice.Enabled = value; }
    public void FocusBrowser() { url.Focus(); }
    public void SetUrl(string value) { url.Text = value; }
    public void SetBrowser(string value) { SelectTool(value); }
    public void SetPrivateMode(bool value) { privacy.Checked = value; }
}
