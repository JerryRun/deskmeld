using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class AgentApproval
{
    internal readonly Dictionary<string, object> Raw;
    internal AgentApproval(Dictionary<string, object> raw) { Raw = raw ?? new Dictionary<string, object>(); }
    internal string Id { get { return Value("id"); } }
    internal string Method { get { return Value("method"); } }
    internal Dictionary<string, object> Params { get { return ObjectValue("params"); } }
    internal string ThreadId { get { return Value("threadId"); } }
    internal bool IsQuestion { get { return Method == "item/tool/requestUserInput"; } }
    internal bool IsClaude { get { return Method == "claude/tool/requestPermission"; } }
    internal bool IsSupported { get { return IsQuestion || IsClaude || Method == "item/commandExecution/requestApproval" || Method == "item/fileChange/requestApproval"; } }
    internal string Value(string key) { object value; return Raw.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : ""; }
    internal Dictionary<string, object> ObjectValue(string key)
    {
        object value; var map = Raw.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        return map ?? new Dictionary<string, object>();
    }
    internal static List<Dictionary<string, object>> Objects(object value)
    {
        var list = value as object[]; if (list == null) return new List<Dictionary<string, object>>();
        return list.OfType<Dictionary<string, object>>().ToList();
    }
}

internal sealed class AgentApprovalService : IDisposable
{
    private readonly SynchronizationContext context;
    private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
    private readonly object gate = new object();
    private readonly List<AgentApproval> approvals = new List<AgentApproval>();
    private CancellationTokenSource workerStop;
    private bool disposed;
    private string endpoint = "";
    private string token = "";
    private string connectionStatus = "未连接";
    private int workerGeneration;
    internal event Action Changed;
    internal IList<AgentApproval> Approvals { get { lock (gate) return approvals.ToArray(); } }
    internal string Endpoint { get { lock (gate) return endpoint; } }
    internal string Token { get { lock (gate) return token; } }
    internal string ProtectedToken
    {
        get
        {
            var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(Token), null, DataProtectionScope.CurrentUser);
            return "dpapi:" + Convert.ToBase64String(bytes);
        }
    }
    internal bool Configured { get { lock (gate) return !String.IsNullOrWhiteSpace(endpoint) && !String.IsNullOrWhiteSpace(token); } }
    internal string ConnectionStatus { get { lock (gate) return connectionStatus; } }

    internal AgentApprovalService()
    {
        context = SynchronizationContext.Current;
    }

    internal void Configure(string newEndpoint, string newToken)
    {
        Uri uri;
        if (!TryEndpoint(newEndpoint, out uri)) throw new InvalidOperationException("请输入完整 HTTP 或 HTTPS 网关地址");
        if (String.IsNullOrWhiteSpace(newToken)) throw new InvalidOperationException("请输入网关设备令牌");
        lock (gate)
        {
            StopWorker();
            endpoint = uri.ToString().TrimEnd('/'); token = newToken.Trim();
            StartWorker();
        }
        NotifyChanged();
    }

    internal void ClearConfiguration()
    {
        lock (gate) { StopWorker(); endpoint = token = ""; }
        NotifyChanged();
    }

    internal void LoadConfiguration(IEnumerable<string> values)
    {
        string address = "", credential = "";
        foreach (var line in values ?? new string[0])
        {
            if (line.StartsWith("gatewayEndpoint=", StringComparison.Ordinal)) address = line.Substring("gatewayEndpoint=".Length);
            else if (line.StartsWith("gatewayToken=", StringComparison.Ordinal))
            {
                credential = line.Substring("gatewayToken=".Length);
                if (credential.StartsWith("dpapi:", StringComparison.Ordinal))
                {
                    try { credential = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(credential.Substring("dpapi:".Length)), null, DataProtectionScope.CurrentUser)); }
                    catch (CryptographicException) { credential = ""; }
                    catch (FormatException) { credential = ""; }
                }
            }
        }
        if (!String.IsNullOrWhiteSpace(address) && !String.IsNullOrWhiteSpace(credential))
        {
            Uri ignored;
            if (TryEndpoint(address, out ignored)) { lock (gate) { endpoint = ignored.ToString().TrimEnd('/'); token = credential; } }
        }
    }

    internal void Start()
    {
        lock (gate)
        {
            if (disposed || workerStop != null || !Configured) return;
            StartWorker();
        }
        NotifyChanged();
    }

    private void StartWorker()
    {
        if (disposed) return;
        var cancellation = new CancellationTokenSource();
        workerStop = cancellation;
        connectionStatus = "正在连接";
        var address = endpoint;
        var credential = token;
        var generation = ++workerGeneration;
        Task.Run(() => RunAsync(address, credential, cancellation.Token, generation)).ContinueWith(task =>
        {
            if (task.IsFaulted) TraceError(task.Exception);
            lock (gate)
            {
                if (workerStop == cancellation) workerStop = null;
                cancellation.Dispose();
            }
        }, TaskScheduler.Default);
    }

    private void StopWorker()
    {
        var cancellation = workerStop;
        workerStop = null;
        ++workerGeneration;
        connectionStatus = "未连接";
        approvals.Clear();
        if (cancellation != null) cancellation.Cancel();
    }

    internal async Task RespondAsync(AgentApproval approval, Dictionary<string, object> body)
    {
        if (approval == null) return;
        string address, credential;
        int generation;
        lock (gate) { address = endpoint; credential = token; generation = workerGeneration; }
        if (String.IsNullOrWhiteSpace(address) || String.IsNullOrWhiteSpace(credential)) throw new InvalidOperationException("尚未配置网关");
        var request = (HttpWebRequest)WebRequest.Create(address + "/v1/approvals/" + Uri.EscapeDataString(approval.Id) + "/respond");
        request.Method = "POST"; request.ContentType = "application/json"; request.Timeout = 15000;
        request.Headers[HttpRequestHeader.Authorization] = "Bearer " + credential;
        request.Headers["Idempotency-Key"] = Guid.NewGuid().ToString("N");
        var bytes = Encoding.UTF8.GetBytes(json.Serialize(body)); request.ContentLength = bytes.Length;
        using (var stream = await request.GetRequestStreamAsync()) await stream.WriteAsync(bytes, 0, bytes.Length);
        using (var response = (HttpWebResponse)await request.GetResponseAsync())
        using (var reader = new StreamReader(response.GetResponseStream())) await reader.ReadToEndAsync();
        UpdateFromWorker(generation, () => approvals.RemoveAll(item => item.Id == approval.Id));
    }

    private async Task RunAsync(string address, string credential, CancellationToken cancellation, int generation)
    {
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                try { await RefreshAsync(address, credential, cancellation, generation); }
                catch (Exception error)
                {
                    if (cancellation.IsCancellationRequested) break;
                    UpdateFromWorker(generation, () => connectionStatus = "连接失败");
                    TraceError(error);
                }
                try
                {
                    await SubscribeAsync(address, credential, cancellation, generation);
                    UpdateFromWorker(generation, () => connectionStatus = "连接已断开，正在重连");
                }
                catch (Exception error)
                {
                    if (cancellation.IsCancellationRequested) break;
                    UpdateFromWorker(generation, () => connectionStatus = "连接失败，正在重连");
                    TraceError(error);
                }
                await Task.Delay(1500, cancellation);
            }
        }
        catch (OperationCanceledException) { if (!cancellation.IsCancellationRequested) throw; }
    }

    private async Task RefreshAsync(string address, string credential, CancellationToken cancellation, int generation)
    {
        var result = await GetAsync(address, credential, "/v1/approvals?includeClaude=1", cancellation);
        var next = new List<AgentApproval>();
        object data; if (result.TryGetValue("data", out data))
            foreach (var item in AgentApproval.Objects(data)) { var approval = new AgentApproval(item); if (approval.IsSupported) next.Add(approval); }
        UpdateFromWorker(generation, () => ReplaceApprovals(next));
    }

    private async Task SubscribeAsync(string address, string credential, CancellationToken cancellation, int generation)
    {
        var uri = new Uri(address.Replace("https://", "wss://").Replace("http://", "ws://") + "/v1/ws?includeClaude=1");
        using (var client = new ClientWebSocket())
        {
            client.Options.SetRequestHeader("Authorization", "Bearer " + credential);
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                timeout.CancelAfter(15000);
                await client.ConnectAsync(uri, timeout.Token);
            }
            UpdateFromWorker(generation, () => connectionStatus = "已连接");
            var buffer = new byte[64 * 1024];
            while (client.State == WebSocketState.Open && !cancellation.IsCancellationRequested)
            {
                using (var output = new MemoryStream())
                {
                    WebSocketReceiveResult received;
                    do
                    {
                        received = await client.ReceiveAsync(new ArraySegment<byte>(buffer), cancellation);
                        if (received.MessageType == WebSocketMessageType.Close) return;
                        output.Write(buffer, 0, received.Count);
                    } while (!received.EndOfMessage);
                    ApplyMessage(generation, Encoding.UTF8.GetString(output.ToArray()));
                }
            }
        }
    }

    private async Task<Dictionary<string, object>> GetAsync(string address, string credential, string path, CancellationToken cancellation)
    {
        var request = (HttpWebRequest)WebRequest.Create(address + path); request.Method = "GET";
        request.Headers[HttpRequestHeader.Authorization] = "Bearer " + credential;
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
        {
            timeout.CancelAfter(15000);
            using (timeout.Token.Register(request.Abort))
            using (var response = (HttpWebResponse)await request.GetResponseAsync())
            using (var reader = new StreamReader(response.GetResponseStream()))
                return json.DeserializeObject(await reader.ReadToEndAsync()) as Dictionary<string, object> ?? new Dictionary<string, object>();
        }
    }

    private void ApplyMessage(int generation, string text)
    {
        Dictionary<string, object> packet;
        try { packet = json.DeserializeObject(text) as Dictionary<string, object>; } catch { return; }
        if (packet == null) return;
        object data;
        if (Convert.ToString(packet.ContainsKey("type") ? packet["type"] : "") == "snapshot" && packet.TryGetValue("data", out data))
        {
            var snapshot = data as Dictionary<string, object>; var next = new List<AgentApproval>();
            if (snapshot != null && snapshot.TryGetValue("approvals", out data)) foreach (var item in AgentApproval.Objects(data)) { var approval = new AgentApproval(item); if (approval.IsSupported) next.Add(approval); }
            UpdateFromWorker(generation, () => ReplaceApprovals(next));
            return;
        }
        var eventObject = packet.ContainsKey("event") ? packet["event"] as Dictionary<string, object> : packet;
        if (eventObject == null) return;
        var method = Convert.ToString(eventObject.ContainsKey("method") ? eventObject["method"] : "");
        var eventData = eventObject.ContainsKey("data") ? eventObject["data"] as Dictionary<string, object> : null;
        if (eventData == null) return;
        if (method == "gateway/approval/requested")
        {
            var approval = new AgentApproval(eventData);
            if (!approval.IsSupported) return;
            UpdateFromWorker(generation, () => { approvals.RemoveAll(item => item.Id == approval.Id); approvals.Add(approval); });
        }
        else if (method == "gateway/approval/responded" || method == "gateway/approval/resolved")
        {
            object id;
            if (eventData.TryGetValue("id", out id)) UpdateFromWorker(generation, () => approvals.RemoveAll(item => item.Id == Convert.ToString(id)));
        }
        else if (method == "serverRequest/resolved")
        {
            object requestId;
            if (eventData.TryGetValue("requestId", out requestId)) UpdateFromWorker(generation, () => approvals.RemoveAll(item => item.Value("requestId") == Convert.ToString(requestId)));
        }
        else if (method == "turn/completed" || method == "thread/closed")
        {
            var threadId = Convert.ToString(eventObject.ContainsKey("threadId") ? eventObject["threadId"] : "");
            var turnId = Convert.ToString(eventObject.ContainsKey("turnId") ? eventObject["turnId"] : "");
            UpdateFromWorker(generation, () => approvals.RemoveAll(item => item.ThreadId == threadId && (method == "thread/closed" || String.IsNullOrEmpty(turnId) || item.Value("turnId") == turnId)));
        }
        else if (method == "gateway/codex/disconnected") UpdateFromWorker(generation, approvals.Clear);
    }

    private void ReplaceApprovals(List<AgentApproval> next) { approvals.Clear(); approvals.AddRange(next); }
    private void UpdateFromWorker(int generation, Action update)
    {
        lock (gate)
        {
            if (workerGeneration != generation) return;
            update();
        }
        NotifyChanged();
    }
    private void NotifyChanged()
    {
        var handler = Changed; if (handler == null) return;
        if (context != null) context.Post(delegate { handler(); }, null); else handler();
    }

    private static bool TryEndpoint(string value, out Uri uri)
    {
        uri = null; if (!Uri.TryCreate((value ?? "").Trim(), UriKind.Absolute, out uri)) return false;
        return (uri.Scheme == "http" || uri.Scheme == "https") && String.IsNullOrEmpty(uri.Query) && String.IsNullOrEmpty(uri.Fragment) && String.IsNullOrEmpty(uri.UserInfo) && (uri.AbsolutePath == "/" || uri.AbsolutePath == "");
    }
    private static void TraceError(Exception error) { System.Diagnostics.Trace.WriteLine(error); }
    public void Dispose() { lock (gate) { disposed = true; StopWorker(); } }
}

internal sealed class ApprovalIndicatorButton : Button
{
    internal int Count;
    private bool hovered;
    internal ApprovalIndicatorButton()
    {
        Width = 46; Height = 32; Margin = Padding.Empty; Padding = Padding.Empty; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; BackColor = Color.FromArgb(32, 32, 32); ForeColor = Color.Gainsboro; TabStop = false; UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        MouseEnter += delegate { hovered = true; Invalidate(); }; MouseLeave += delegate { hovered = false; Invalidate(); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(hovered ? Color.FromArgb(68, 68, 68) : BackColor);
        WorkspaceTabIconRenderer.Draw(e.Graphics, WorkspaceTabIcon.AgentApproval, new Rectangle(14, 7, 18, 18));
        if (Count > 0)
        {
            var text = Count > 99 ? "99+" : Count.ToString();
            var badgeBounds = new Rectangle(26, 0, text.Length > 2 ? 18 : 15, 15);
            using (var badge = new SolidBrush(Color.FromArgb(220, 50, 47))) e.Graphics.FillEllipse(badge, badgeBounds);
            using (var badgeFont = new Font("Segoe UI", 7, FontStyle.Bold))
                TextRenderer.DrawText(e.Graphics, text, badgeFont, badgeBounds, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}

internal sealed class AgentGatewaySettingsDialog : Form
{
    private readonly TextBox endpoint;
    private readonly TextBox token;
    internal string Endpoint { get { return endpoint.Text.Trim(); } }
    internal string Token { get { return token.Text.Trim(); } }
    internal AgentGatewaySettingsDialog(string address, string credential)
    {
        Text = "Agent 审批网关"; ClientSize = new Size(500, 360); StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.None; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; KeyPreview = true;
        BackColor = Color.FromArgb(16, 16, 16); ForeColor = Color.Gainsboro; Font = new Font("Segoe UI", 9); AutoScaleMode = AutoScaleMode.None;
        var card = new RoundedCard { Bounds = ClientRectangle, BackColor = Color.FromArgb(25, 25, 25), BorderColor = Color.FromArgb(62, 62, 62), Radius = 12 };
        Controls.Add(card);
        card.Controls.Add(new Label { Text = "Agent CLI Hub 网关连接配置", Location = new Point(24, 22), Size = new Size(440, 30), Font = new Font(Font.FontFamily, 16, FontStyle.Bold), ForeColor = Color.White });
        card.Controls.Add(new Label { Text = "ACH Gateway 转发本机 Codex 与 Claude Code 的审批请求。", Location = new Point(24, 57), Size = new Size(452, 22), Font = new Font(Font.FontFamily, 10), ForeColor = Color.FromArgb(160, 166, 173) });
        var github = new LinkLabel { Text = "ACH Gateway 项目简介与源码", Location = new Point(24, 86), Size = new Size(280, 22), Font = new Font(Font.FontFamily, 9), LinkColor = Color.FromArgb(125, 195, 240), ActiveLinkColor = Color.White, BackColor = card.BackColor, LinkBehavior = LinkBehavior.HoverUnderline };
        github.Click += delegate
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/JerryRun/ach-gateway") { UseShellExecute = true }); }
            catch (Exception error) { MessageBox.Show(this, "无法打开 GitHub 链接：" + error.Message, "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        card.Controls.Add(github);
        card.Controls.Add(new Label { Text = "网关地址", Location = new Point(24, 120), Size = new Size(440, 22), Font = new Font(Font.FontFamily, 10), ForeColor = Color.FromArgb(211, 215, 221) });
        endpoint = new TextBox { Text = String.IsNullOrWhiteSpace(address) ? "http://127.0.0.1:23456" : address, BorderStyle = BorderStyle.None, Font = new Font(Font.FontFamily, 11), AccessibleName = "网关地址" };
        var endpointInput = new RoundedInput(endpoint) { Dock = DockStyle.None, Bounds = new Rectangle(24, 143, 452, 38), BackColor = Color.FromArgb(38, 38, 38), Margin = Padding.Empty };
        card.Controls.Add(endpointInput);
        card.Controls.Add(new Label { Text = "设备令牌", Location = new Point(24, 194), Size = new Size(440, 22), Font = new Font(Font.FontFamily, 10), ForeColor = Color.FromArgb(211, 215, 221) });
        token = new TextBox { Text = credential, BorderStyle = BorderStyle.None, Font = new Font(Font.FontFamily, 11), UseSystemPasswordChar = true, AccessibleName = "设备令牌" };
        var reveal = new Button { Size = new Size(32, 28), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(38, 38, 38), ForeColor = Color.Gainsboro, AccessibleName = "显示设备令牌", UseVisualStyleBackColor = false };
        reveal.FlatAppearance.BorderSize = 0;
        var tokenTip = new ToolTip();
        tokenTip.SetToolTip(reveal, reveal.AccessibleName);
        Disposed += delegate { tokenTip.Dispose(); };
        reveal.Click += delegate
        {
            var start = token.SelectionStart;
            var length = token.SelectionLength;
            token.UseSystemPasswordChar = !token.UseSystemPasswordChar;
            token.Select(start, length);
            reveal.AccessibleName = token.UseSystemPasswordChar ? "显示设备令牌" : "隐藏设备令牌";
            tokenTip.SetToolTip(reveal, reveal.AccessibleName);
            reveal.Invalidate();
        };
        reveal.Paint += delegate(object sender, PaintEventArgs args)
        {
            args.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var eye = new System.Drawing.Drawing2D.GraphicsPath())
            using (var pen = new Pen(reveal.ForeColor, 1.5f))
            {
                eye.AddBezier(7, 14, 12, 7, 20, 7, 25, 14);
                eye.AddBezier(25, 14, 20, 21, 12, 21, 7, 14);
                eye.CloseFigure();
                args.Graphics.DrawPath(pen, eye);
                args.Graphics.DrawEllipse(pen, 13, 11, 6, 6);
                if (!token.UseSystemPasswordChar) args.Graphics.DrawLine(pen, 8, 22, 24, 6);
            }
        };
        var tokenInput = new RoundedInput(token, reveal) { Dock = DockStyle.None, Bounds = new Rectangle(24, 217, 452, 38), BackColor = Color.FromArgb(38, 38, 38), Margin = Padding.Empty };
        card.Controls.Add(tokenInput);
        var cancel = new RoundedActionButton { Text = "取消", Bounds = new Rectangle(282, 294, 92, 36), CornerRadius = 7, FillColor = Color.FromArgb(48, 48, 48), HoverColor = Color.FromArgb(62, 62, 62), DisabledColor = Color.FromArgb(40, 40, 40), TextColor = Color.Gainsboro, Font = new Font(Font.FontFamily, 10), DialogResult = DialogResult.Cancel };
        var save = new RoundedActionButton { Text = "连接", Bounds = new Rectangle(384, 294, 92, 36), CornerRadius = 7, FillColor = Color.FromArgb(101, 177, 232), HoverColor = Color.FromArgb(129, 195, 241), DisabledColor = Color.FromArgb(57, 65, 73), TextColor = Color.FromArgb(13, 23, 30), Font = new Font(Font.FontFamily, 10), DialogResult = DialogResult.OK };
        card.Controls.Add(cancel); card.Controls.Add(save); AcceptButton = save; CancelButton = cancel; ActiveControl = endpoint;
        Shown += delegate { endpoint.Focus(); endpoint.SelectionStart = endpoint.Text.Length; endpoint.SelectionLength = 0; };
        Resize += delegate { UpdateRoundedRegion(); };
        KeyDown += delegate(object sender, KeyEventArgs args) { if (args.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        UpdateRoundedRegion();
    }

    private void UpdateRoundedRegion()
    {
        if (Width < 20 || Height < 20) return;
        var path = ToolChoiceButton.Rounded(0, 0, Width, Height, 12);
        var old = Region; Region = new Region(path); path.Dispose(); if (old != null) old.Dispose();
    }
}

internal sealed class AgentApprovalDropdown : Form, IMessageFilter
{
    private readonly AgentApprovalService service;
    private readonly Func<bool> showSettings;
    private readonly Control anchor;
    private readonly FlowLayoutPanel list;
    private readonly Panel listViewport;
    private readonly ApprovalCodeScrollBar listScrollBar;
    private readonly Dictionary<string, Control> approvalCards = new Dictionary<string, Control>();
    private int listScrollOffset;
    private readonly HashSet<string> sendingApprovals = new HashSet<string>();
    private readonly Label countLabel;
    private readonly ApprovalConnectionDot connectionDot;
    private readonly ToolTip tooltips;
    private readonly RoundedCard shell;
    private bool hasDisplayedApproval;
    internal AgentApprovalDropdown(AgentApprovalService service, Func<bool> showSettings, Control anchor = null)
    {
        this.service = service; this.showSettings = showSettings; this.anchor = anchor;
        Text = "Agent 审批"; ClientSize = new Size(460, 560); StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; ShowIcon = false; MinimizeBox = false; MaximizeBox = false; AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.FromArgb(16, 16, 16); ForeColor = Color.Gainsboro; Font = new Font("Segoe UI", 9);
        shell = new RoundedCard { Bounds = ClientRectangle, BackColor = Color.FromArgb(30, 30, 30), BorderColor = Color.FromArgb(70, 70, 70), Radius = 10 };
        Controls.Add(shell);
        countLabel = new Label { Text = "待审批列表", Location = new Point(18, 18), AutoSize = true, Font = new Font(Font, FontStyle.Bold), ForeColor = Color.White };
        connectionDot = new ApprovalConnectionDot { Size = new Size(14, 14) };
        tooltips = new ToolTip();
        var settings = new Button { Text = "\uE713", Location = new Point(410, 10), Size = new Size(34, 32), FlatStyle = FlatStyle.Flat, BackColor = shell.BackColor, ForeColor = Color.Gainsboro, Font = new Font("Segoe MDL2 Assets", 12), AccessibleName = "网关设置", TabStop = false };
        tooltips.SetToolTip(settings, "网关设置");
        Disposed += delegate { tooltips.Dispose(); };
        settings.FlatAppearance.BorderSize = 0; settings.FlatAppearance.MouseOverBackColor = Color.FromArgb(54, 54, 54);
        settings.Click += delegate
        {
            Hide();
            if (showSettings()) { RefreshItems(); Show(Owner); BringToFront(); }
        };
        listViewport = new Panel { Location = new Point(8, 62), Size = new Size(430, 486), BackColor = shell.BackColor, AutoScroll = false };
        list = new FlowLayoutPanel { Location = Point.Empty, Size = new Size(430, 0), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, AutoScroll = false, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(4), BackColor = shell.BackColor };
        listScrollBar = new ApprovalCodeScrollBar { Location = new Point(442, 68), Size = new Size(8, 470), BackColor = shell.BackColor };
        listScrollBar.ScrollTo += ScrollListTo;
        listViewport.Controls.Add(list);
        shell.Controls.Add(countLabel); shell.Controls.Add(connectionDot); shell.Controls.Add(settings); shell.Controls.Add(listViewport); shell.Controls.Add(listScrollBar);
        Resize += delegate { LayoutPopup(); UpdateRoundedRegion(); };
        RefreshItems(); UpdateRoundedRegion();
        Deactivate += delegate
        {
            if (!Visible || !IsHandleCreated) return;
            BeginInvoke((Action)CloseAfterDeactivation);
        };
        Shown += delegate { Application.AddMessageFilter(this); };
        FormClosed += delegate { Application.RemoveMessageFilter(this); };
    }

    private void CloseAfterDeactivation()
    {
        if (IsDisposed || !Visible || ContainsFocus) return;
        // Activation can return to the owner before the anchor receives its second click.
        if (anchor != null && anchor.IsHandleCreated && Owner != null && NativeMethods.GetForegroundWindow() == Owner.Handle &&
            anchor.RectangleToScreen(anchor.ClientRectangle).Contains(Cursor.Position)) return;
        Close();
    }

    public bool PreFilterMessage(ref Message message)
    {
        if (message.Msg != 0x020A || !Visible) return false;
        var point = Cursor.Position;
        foreach (var editor in approvalCards.Values.SelectMany(FindCodeEditors))
        {
            if (!editor.RectangleToScreen(editor.ClientRectangle).Contains(point)) continue;
            var delta = unchecked((short)((message.WParam.ToInt64() >> 16) & 0xffff));
            editor.ScrollWheel(delta);
            return true;
        }
        return false;
    }

    private static IEnumerable<ApprovalCodeEditor> FindCodeEditors(Control parent)
    {
        var editor = parent as ApprovalCodeEditor;
        if (editor != null) yield return editor;
        foreach (Control child in parent.Controls)
            foreach (var nested in FindCodeEditors(child)) yield return nested;
    }

    internal void RefreshItems()
    {
        if (IsDisposed) return;
        var approvals = service.Approvals;
        var status = service.ConnectionStatus;
        connectionDot.Location = new Point(countLabel.Right + 5, countLabel.Top + (countLabel.Height - connectionDot.Height) / 2);
        connectionDot.Connected = status == "已连接";
        connectionDot.AccessibleName = "网关" + status;
        tooltips.SetToolTip(connectionDot, connectionDot.AccessibleName);
        connectionDot.Invalidate();
        var currentIds = new HashSet<string>(approvals.Select(approval => approval.Id), StringComparer.Ordinal);
        list.SuspendLayout();
        foreach (var id in approvalCards.Keys.Where(id => !currentIds.Contains(id)).ToArray())
        {
            var card = approvalCards[id];
            approvalCards.Remove(id);
            list.Controls.Remove(card);
            card.Dispose();
        }
        foreach (var approval in approvals)
        {
            if (approvalCards.ContainsKey(approval.Id)) continue;
            var card = BuildCard(approval);
            card.Tag = approval.Id;
            approvalCards.Add(approval.Id, card);
            list.Controls.Add(card);
            RegisterListWheel(card);
        }
        for (var index = 0; index < approvals.Count; index++)
            list.Controls.SetChildIndex(approvalCards[approvals[index].Id], index);
        list.ResumeLayout(true);
        if (approvals.Count == 0 && approvalCards.Count == 0 && Visible && hasDisplayedApproval && connectionDot.Connected)
        {
            hasDisplayedApproval = false;
            Close();
            return;
        }
        hasDisplayedApproval = approvals.Count > 0;
        list.PerformLayout();
        LayoutPopup();
    }

    private void LayoutPopup()
    {
        if (shell == null || list == null) return;
        var usedHeight = list.Controls.Count == 0
            ? 72
            : list.Controls.Cast<Control>().Sum(control => Math.Max(control.Height, control.PreferredSize.Height) + control.Margin.Vertical);
        var workingHeight = Screen.FromControl(Owner ?? this).WorkingArea.Height;
        var maximumHeight = Math.Max(190, Math.Min(760, workingHeight - 48));
        var height = Math.Min(maximumHeight, Math.Max(160, 70 + usedHeight + 12));
        if (ClientSize.Height != height) ClientSize = new Size(460, height);
        shell.Bounds = ClientRectangle;
        var viewportHeight = Math.Max(80, ClientSize.Height - 72);
        listViewport.SetBounds(8, 62, 430, viewportHeight);
        list.SetBounds(0, -listScrollOffset, listViewport.ClientSize.Width, Math.Max(viewportHeight, usedHeight));
        listScrollBar.SetBounds(442, 68, 8, Math.Max(1, viewportHeight - 12));
        listScrollBar.UpdateRange(Math.Max(viewportHeight, usedHeight), viewportHeight, listScrollOffset);
        if (listScrollOffset > Math.Max(0, usedHeight - viewportHeight)) ScrollListTo(Math.Max(0, usedHeight - viewportHeight));
    }

    private void ScrollListTo(int offset)
    {
        var maximum = Math.Max(0, list.Height - listViewport.ClientSize.Height);
        listScrollOffset = Math.Max(0, Math.Min(maximum, offset));
        list.Top = -listScrollOffset;
        listScrollBar.UpdateRange(Math.Max(list.Height, listViewport.ClientSize.Height), listViewport.ClientSize.Height, listScrollOffset);
    }

    private void RegisterListWheel(Control control)
    {
        if (control is ApprovalCodeEditor) return;
        control.MouseWheel += delegate(object sender, MouseEventArgs args) { ScrollListTo(listScrollOffset - args.Delta / 120 * 48); };
        foreach (Control child in control.Controls) RegisterListWheel(child);
    }

    private void UpdateRoundedRegion()
    {
        if (Width < 20 || Height < 20) return;
        var path = ToolChoiceButton.Rounded(0, 0, Width, Height, 10);
        var old = Region; Region = new Region(path); path.Dispose(); if (old != null) old.Dispose();
    }

    private Control BuildCard(AgentApproval approval)
    {
        var card = new RoundedCard { Width = Math.Max(330, list.ClientSize.Width - 34), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.FromArgb(39, 39, 39), BorderColor = Color.FromArgb(56, 56, 56), Radius = 7, Margin = new Padding(0, 0, 0, 12), Padding = new Padding(12) };
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.Transparent };
        card.Controls.Add(body);
        card.SizeChanged += delegate
        {
            if (card.Width < 16 || card.Height < 16) return;
            var path = ToolChoiceButton.Rounded(0, 0, card.Width, card.Height, card.Radius);
            var oldRegion = card.Region; card.Region = new Region(path); path.Dispose(); if (oldRegion != null) oldRegion.Dispose();
        };
        var title = approval.IsQuestion ? "需要回答 Ask" : approval.IsClaude ? "Claude Code · 工具权限" : approval.Method.Contains("fileChange") ? "文件审批" : "命令审批";
        body.Controls.Add(new Label { Text = title, Font = new Font(Font.FontFamily, 11, FontStyle.Bold), AutoSize = true, ForeColor = Color.White, Margin = new Padding(2, 2, 2, 8) });
        var parameters = approval.Params;
        if (parameters.ContainsKey("command")) AddCode(body, Convert.ToString(parameters["command"]));
        object changesValue;
        if (parameters.TryGetValue("changes", out changesValue))
            foreach (var change in AgentApproval.Objects(changesValue))
            {
                object path, diff; change.TryGetValue("path", out path); change.TryGetValue("diff", out diff);
                AddText(body, Convert.ToString(path), Color.Gainsboro, true);
                if (!String.IsNullOrWhiteSpace(Convert.ToString(diff))) AddCode(body, Convert.ToString(diff));
            }
        if (parameters.ContainsKey("cwd")) AddText(body, "目录：" + Convert.ToString(parameters["cwd"]), Color.Silver, true);
        if (parameters.ContainsKey("reason")) AddText(body, Convert.ToString(parameters["reason"]), Color.Gainsboro, true);
        if (approval.IsClaude)
        {
            object tool; parameters.TryGetValue("tool", out tool); AddText(body, "工具：" + Convert.ToString(tool), Color.Gainsboro, true);
            object input; if (parameters.TryGetValue("input", out input)) AddCode(body, jsonString(input));
            object sessionPermissions; parameters.TryGetValue("sessionPermissions", out sessionPermissions);
            foreach (var permission in AgentApproval.Objects(sessionPermissions)) AddText(body, SessionPermissionLabel(permission), Color.Silver, true);
        }
        var questionAnswers = new Dictionary<string, Tuple<List<ApprovalChoiceButton>, TextBox>>();
        if (approval.IsQuestion)
        {
            object questionsValue; parameters.TryGetValue("questions", out questionsValue);
            foreach (var question in AgentApproval.Objects(questionsValue)) AddQuestion(body, question, questionAnswers);
        }
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, FlowDirection = FlowDirection.LeftToRight, BackColor = card.BackColor, Margin = new Padding(0, 10, 0, 2), Padding = Padding.Empty };
        if (approval.IsQuestion)
        {
            var submit = CreateAction("提交回答", async delegate
            {
                var answers = new Dictionary<string, object>();
                foreach (var pair in questionAnswers)
                {
                    var chosen = pair.Value.Item1.Where(item => item.Selected).Select(item => item.Text).ToList();
                    if (!String.IsNullOrWhiteSpace(pair.Value.Item2.Text)) chosen.Add(pair.Value.Item2.Text.Trim());
                    if (chosen.Count == 0) { MessageBox.Show(this, "请回答所有问题。", "Agent 审批", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                    answers[pair.Key] = new Dictionary<string, object> { { "answers", chosen } };
                }
                await Submit(approval, new Dictionary<string, object> { { "answers", answers } });
            }); actions.Controls.Add(submit);
        }
        else if (approval.IsClaude)
        {
            actions.Controls.Add(CreateAction("允许", async delegate { await Submit(approval, new Dictionary<string, object> { { "decision", "accept" } }); }));
            object sessionPermissions; parameters.TryGetValue("sessionPermissions", out sessionPermissions);
            if (AgentApproval.Objects(sessionPermissions).Count > 0)
                actions.Controls.Add(CreateAction("本会话允许", async delegate { await Submit(approval, new Dictionary<string, object> { { "decision", "acceptForSession" } }); }));
            actions.Controls.Add(CreateAction("拒绝", async delegate { await Submit(approval, new Dictionary<string, object> { { "decision", "decline" } }); }));
        }
        else
        {
            object kindValue, availableValue;
            parameters.TryGetValue("kind", out kindValue);
            parameters.TryGetValue("availableDecisions", out availableValue);
            var decisions = availableValue as object[];
            actions.Controls.Add(CreateAction("允许一次", async delegate { await Submit(approval, new Dictionary<string, object> { { "decision", "accept" } }); }));
            if (!String.Equals(Convert.ToString(kindValue), "humanCommand", StringComparison.Ordinal) &&
                (decisions == null || decisions.Any(item => Convert.ToString(item) == "acceptForSession")))
                actions.Controls.Add(CreateAction("本会话允许", async delegate { await Submit(approval, new Dictionary<string, object> { { "decision", "acceptForSession" } }); }));
            actions.Controls.Add(CreateAction("拒绝", async delegate { await Submit(approval, new Dictionary<string, object> { { "decision", "decline" } }); }));
            actions.Controls.Add(CreateAction("拒绝并中断", async delegate { await Submit(approval, new Dictionary<string, object> { { "decision", "cancel" } }); }));
        }
        body.Controls.Add(actions);
        return card;
    }

    private void AddQuestion(Control parent, Dictionary<string, object> question, Dictionary<string, Tuple<List<ApprovalChoiceButton>, TextBox>> values)
    {
        object idValue, promptValue, headerValue, optionsValue, multiValue, secretValue;
        question.TryGetValue("id", out idValue); question.TryGetValue("question", out promptValue); question.TryGetValue("header", out headerValue);
        question.TryGetValue("options", out optionsValue); question.TryGetValue("multiSelect", out multiValue); question.TryGetValue("isSecret", out secretValue);
        var id = Convert.ToString(idValue); var choices = new List<ApprovalChoiceButton>();
        AddText(parent, String.IsNullOrWhiteSpace(Convert.ToString(promptValue)) ? Convert.ToString(headerValue) : Convert.ToString(promptValue), Color.White, true);
        var multiSelect = Convert.ToBoolean(multiValue ?? false);
        foreach (var option in AgentApproval.Objects(optionsValue))
        {
            object label, description; option.TryGetValue("label", out label); option.TryGetValue("description", out description);
            var choice = new ApprovalChoiceButton { Text = Convert.ToString(label), MultiSelect = multiSelect, Width = 390, Height = 38, Font = new Font(Font.FontFamily, 10), Margin = new Padding(0, 3, 0, 3) };
            choice.Click += delegate
            {
                if (multiSelect) choice.Selected = !choice.Selected;
                else
                {
                    foreach (var other in choices) other.Selected = false;
                    choice.Selected = true;
                }
            };
            choices.Add(choice); parent.Controls.Add(choice);
            if (!String.IsNullOrWhiteSpace(Convert.ToString(description))) AddText(parent, Convert.ToString(description), Color.Silver, true);
        }
        var custom = new TextBox { Width = 380, Height = 25, UseSystemPasswordChar = Convert.ToBoolean(secretValue ?? false), Font = new Font(Font.FontFamily, 11), BackColor = Color.FromArgb(38, 38, 38), ForeColor = Color.White, BorderStyle = BorderStyle.None };
        var input = new RoundedInput(custom) { Dock = DockStyle.None, Width = 390, Height = 40, BackColor = Color.FromArgb(38, 38, 38), Margin = new Padding(0, 4, 0, 10) };
        parent.Controls.Add(input); values[id] = Tuple.Create(choices, custom);
    }

    private void AddCode(Control parent, string text)
    {
        parent.Controls.Add(new ApprovalCodeEditor(text, Font) { Width = 406, Height = 72, Margin = new Padding(0, 3, 0, 8) });
    }
    private void AddText(Control parent, string text, Color color, bool wrap)
    {
        if (String.IsNullOrWhiteSpace(text)) return;
        parent.Controls.Add(new Label { Text = text, AutoSize = true, MaximumSize = wrap ? new Size(400, 0) : Size.Empty, Font = new Font(Font.FontFamily, 10), ForeColor = color, Margin = new Padding(4, 5, 4, 5) });
    }
    private static string jsonString(object value) { return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(value); }
    private static string SessionPermissionLabel(Dictionary<string, object> permission)
    {
        object type; permission.TryGetValue("type", out type);
        switch (Convert.ToString(type))
        {
            case "setMode": return "本会话权限：自动批准文件编辑和常见文件命令";
            case "addDirectories":
                object directories; permission.TryGetValue("directories", out directories);
                return "本会话权限：允许访问目录 " + String.Join("、", (directories as object[] ?? new object[0]).Select(item => Convert.ToString(item)));
            case "addRules":
                object rules; permission.TryGetValue("rules", out rules);
                return "本会话权限：" + String.Join("、", AgentApproval.Objects(rules).Select(rule => Convert.ToString(rule.ContainsKey("toolName") ? rule["toolName"] : "工具")));
            default: return "";
        }
    }
    private Button CreateAction(string text, Func<Task> action)
    {
        var button = new RoundedActionButton { Text = text, AutoSize = true, Height = 36, CornerRadius = 7, Font = new Font(Font.FontFamily, 10), FillColor = text == "提交回答" || text == "允许一次" || text == "允许" ? Color.FromArgb(101, 177, 232) : Color.FromArgb(50, 50, 50), HoverColor = Color.FromArgb(75, 75, 75), DisabledColor = Color.FromArgb(43, 48, 52), TextColor = text == "提交回答" || text == "允许一次" || text == "允许" ? Color.FromArgb(13, 23, 30) : Color.Gainsboro, Margin = new Padding(2), Padding = new Padding(12, 0, 12, 0), TabStop = true };
        button.Click += async delegate { button.Enabled = false; try { await action(); } catch (Exception error) { MessageBox.Show(this, "审批答复失败：" + error.Message, "Agent 审批", MessageBoxButtons.OK, MessageBoxIcon.Warning); } finally { if (!button.IsDisposed) button.Enabled = true; } };
        return button;
    }
    private async Task Submit(AgentApproval approval, Dictionary<string, object> body)
    {
        if (!sendingApprovals.Add(approval.Id)) return;
        try
        {
            await service.RespondAsync(approval, body);
            RefreshItems();
        }
        finally { sendingApprovals.Remove(approval.Id); }
    }
}

internal sealed class ApprovalChoiceButton : Button
{
    private bool selected;
    private bool hovered;
    internal bool MultiSelect;
    internal bool Selected
    {
        get { return selected; }
        set { if (selected == value) return; selected = value; Invalidate(); }
    }
    internal ApprovalChoiceButton()
    {
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false; TabStop = true;
        BackColor = Color.FromArgb(30, 30, 30); ForeColor = Color.Gainsboro; Font = new Font("Segoe UI", 10); TextAlign = ContentAlignment.MiddleLeft;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        MouseEnter += delegate { hovered = true; Invalidate(); }; MouseLeave += delegate { hovered = false; Invalidate(); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var background = Parent == null ? Color.FromArgb(30, 30, 30) : Parent.BackColor;
        e.Graphics.Clear(background);
        var fill = selected ? Color.FromArgb(25, 46, 60) : hovered ? Color.FromArgb(46, 46, 46) : Color.FromArgb(36, 36, 36);
        var border = selected ? Color.FromArgb(101, 177, 232) : Color.FromArgb(64, 64, 64);
        using (var path = ToolChoiceButton.Rounded(0.5f, 0.5f, Width - 1, Height - 1, 6))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(border))
        {
            e.Graphics.FillPath(brush, path); e.Graphics.DrawPath(pen, path);
        }
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(12, 0, Math.Max(1, Width - 42), Height), ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        using (var pen = new Pen(selected ? Color.FromArgb(125, 195, 240) : Color.FromArgb(150, 156, 163), 1.5f))
        {
            var mark = new Rectangle(Width - 27, (Height - 14) / 2, 14, 14);
            if (MultiSelect) e.Graphics.DrawRectangle(pen, mark);
            else e.Graphics.DrawEllipse(pen, mark);
            if (selected)
            {
                using (var brush = new SolidBrush(Color.FromArgb(125, 195, 240)))
                {
                    if (MultiSelect)
                    {
                        var check = new Pen(brush, 1.6f);
                        e.Graphics.DrawLines(check, new[] { new Point(mark.Left + 3, mark.Top + 7), new Point(mark.Left + 6, mark.Top + 10), new Point(mark.Left + 11, mark.Top + 4) });
                        check.Dispose();
                    }
                    else e.Graphics.FillEllipse(brush, Rectangle.Inflate(mark, -4, -4));
                }
            }
        }
    }
}

internal sealed class ApprovalCodeEditor : Panel
{
    private readonly string text;
    private readonly Font textFont;
    private readonly Color surface = Color.FromArgb(35, 35, 35);
    private int scrollOffset;

    internal ApprovalCodeEditor(string text, Font font)
    {
        this.text = text ?? "";
        textFont = new Font(font.FontFamily, 10);
        BackColor = Color.FromArgb(30, 30, 30);
        Margin = Padding.Empty;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = textFont;
        ForeColor = Color.FromArgb(232, 234, 237);
    }

    internal void ScrollWheel(int wheelDelta)
    {
        if (IsDisposed || wheelDelta == 0) return;
        var wheelLines = SystemInformation.MouseWheelScrollLines;
        if (wheelLines == 0) wheelLines = 3;
        var steps = Math.Max(1, Math.Abs(wheelDelta) / 120);
        var lineHeight = Math.Max(1, TextRenderer.MeasureText("Mg", textFont).Height);
        var maxOffset = Math.Max(0, MeasureTextHeight() - Math.Max(1, ClientSize.Height - 16));
        var pixelsPerNotch = wheelLines < 0 ? Math.Max(lineHeight, ClientSize.Height - 16) : wheelLines * lineHeight;
        scrollOffset = Math.Max(0, Math.Min(maxOffset, scrollOffset - (int)Math.Sign(wheelDelta) * steps * pixelsPerNotch));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var path = ToolChoiceButton.Rounded(0.5f, 0.5f, Width - 1, Height - 1, 7))
        using (var fill = new SolidBrush(surface))
        using (var border = new Pen(Color.FromArgb(57, 57, 57)))
        {
            e.Graphics.FillPath(fill, path);
            e.Graphics.DrawPath(border, path);
        }
        var textBounds = new Rectangle(9, 8 - scrollOffset, Math.Max(1, ClientSize.Width - 18), MeasureTextHeight());
        TextRenderer.DrawText(e.Graphics, text, textFont, textBounds, ForeColor,
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl);
    }

    private int MeasureTextHeight()
    {
        var bounds = TextRenderer.MeasureText(text.Length == 0 ? " " : text, textFont,
            new Size(Math.Max(1, ClientSize.Width - 18), int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl);
        return bounds.Height;
    }
}

internal sealed class ApprovalCodeScrollBar : Control
{
    private int lineCount = 1;
    private int visibleLines = 1;
    private int firstLine;
    private bool dragging;
    private int dragOffset;
    internal event Action<int> ScrollTo;
    internal ApprovalCodeScrollBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
    }
    internal void UpdateRange(int total, int visible, int first)
    {
        lineCount = Math.Max(1, total); visibleLines = Math.Max(1, visible);
        firstLine = Math.Max(0, Math.Min(Math.Max(0, lineCount - visibleLines), first));
        Visible = lineCount > visibleLines;
        Invalidate();
    }
    private Rectangle ThumbBounds
    {
        get
        {
            var trackHeight = Math.Max(1, Height - 4);
            var thumbHeight = Math.Min(trackHeight, Math.Max(14, trackHeight * visibleLines / lineCount));
            var range = Math.Max(1, lineCount - visibleLines);
            var top = 2 + (trackHeight - thumbHeight) * firstLine / range;
            return new Rectangle(2, top, Math.Max(3, Width - 4), thumbHeight);
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (lineCount <= visibleLines) return;
        using (var brush = new SolidBrush(dragging || ClientRectangle.Contains(PointToClient(Cursor.Position)) ? Color.FromArgb(183, 190, 198) : Color.FromArgb(119, 126, 134)))
        using (var path = ToolChoiceButton.Rounded(2, ThumbBounds.Top, Math.Max(3, Width - 4), ThumbBounds.Height, 3))
            e.Graphics.FillPath(brush, path);
    }
    protected override void OnMouseDown(MouseEventArgs args)
    {
        base.OnMouseDown(args);
        if (args.Button != MouseButtons.Left || lineCount <= visibleLines) return;
        var thumb = ThumbBounds;
        if (thumb.Contains(args.Location)) { dragging = true; dragOffset = args.Y - thumb.Top; Capture = true; }
        else ScrollAt(args.Y - thumb.Height / 2);
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args);
        if (dragging) ScrollAt(args.Y - dragOffset);
    }
    protected override void OnMouseUp(MouseEventArgs args)
    {
        base.OnMouseUp(args);
        if (args.Button != MouseButtons.Left) return;
        dragging = false; Capture = false; Invalidate();
    }
    private void ScrollAt(int thumbTop)
    {
        var trackHeight = Math.Max(1, Height - 4);
        var thumbHeight = ThumbBounds.Height;
        var travel = Math.Max(1, trackHeight - thumbHeight);
        var position = Math.Max(0, Math.Min(travel, thumbTop - 2));
        var target = (int)Math.Round((double)position / travel * Math.Max(0, lineCount - visibleLines));
        var handler = ScrollTo; if (handler != null) handler(target);
    }
}

internal sealed class ApprovalConnectionDot : Control
{
    internal bool Connected;
    internal ApprovalConnectionDot()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.FromArgb(30, 30, 30);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var color = Connected ? Color.FromArgb(67, 196, 112) : Color.FromArgb(226, 76, 76);
        using (var brush = new SolidBrush(color)) e.Graphics.FillEllipse(brush, 2, 2, Math.Max(1, Width - 4), Math.Max(1, Height - 4));
    }
}
