using System;
using System.Collections.Generic;
using System.Text;

internal sealed class TerminalNotification
{
    public string Title { get; private set; }
    public string Message { get; private set; }
    public bool IsBell { get; private set; }

    public TerminalNotification(string title, string message, bool isBell)
    {
        Title = title ?? ""; Message = message ?? ""; IsBell = isBell;
    }
}

// Observe terminal output for the notification conventions used by Codex and
// common shells. The renderer still receives the original stream unchanged.
internal sealed class TerminalNotificationParser
{
    private enum State { Ground, Escape, Csi, String, StringEscape, Osc, OscEscape }
    private State state = State.Ground;
    private readonly StringBuilder osc = new StringBuilder();
    private bool oscOverflow;

    public List<TerminalNotification> Feed(string text)
    {
        var notifications = new List<TerminalNotification>();
        if (String.IsNullOrEmpty(text)) return notifications;
        foreach (var character in text)
        {
            switch (state)
            {
                case State.Ground:
                    if (character == '\a') notifications.Add(new TerminalNotification("", "终端响铃", true));
                    else if (character == '\x1b') state = State.Escape;
                    break;
                case State.Escape:
                    if (character == ']') { osc.Clear(); oscOverflow = false; state = State.Osc; }
                    else if (character == '[') state = State.Csi;
                    else if (character == 'P' || character == '^' || character == '_') state = State.String;
                    else state = State.Ground;
                    break;
                case State.Csi:
                    if (character >= '\x40' && character <= '\x7e') state = State.Ground;
                    break;
                case State.String:
                    if (character == '\x1b') state = State.StringEscape;
                    break;
                case State.StringEscape:
                    state = character == '\\' ? State.Ground : State.String;
                    break;
                case State.Osc:
                    if (character == '\a') { AddOsc(notifications); state = State.Ground; }
                    else if (character == '\x1b') state = State.OscEscape;
                    else AppendOsc(character);
                    break;
                case State.OscEscape:
                    if (character == '\\') { AddOsc(notifications); state = State.Ground; }
                    else
                    {
                        AppendOsc('\x1b'); AppendOsc(character); state = State.Osc;
                    }
                    break;
            }
        }
        return notifications;
    }

    private void AppendOsc(char character)
    {
        if (oscOverflow) return;
        if (osc.Length >= 16384) { oscOverflow = true; osc.Clear(); return; }
        osc.Append(character);
    }

    private void AddOsc(List<TerminalNotification> notifications)
    {
        if (oscOverflow || osc.Length == 0) { osc.Clear(); oscOverflow = false; return; }
        var body = osc.ToString(); osc.Clear();
        var separator = body.IndexOf(';');
        var code = separator < 0 ? body : body.Substring(0, separator);
        var rest = separator < 0 ? "" : body.Substring(separator + 1);
        if (code == "777")
        {
            var parts = rest.Split(new[] { ';' }, 4);
            if (parts.Length >= 2 && String.Equals(parts[0], "notify", StringComparison.OrdinalIgnoreCase))
            {
                var title = parts.Length >= 2 ? parts[1].Trim() : "";
                var message = parts.Length >= 3 ? parts[2].Trim() : "";
                if (parts.Length >= 4) message = (message + ";" + parts[3]).Trim(';', ' ');
                notifications.Add(new TerminalNotification(title, message.Length == 0 ? "终端收到新消息" : message, false));
            }
        }
        else if (code == "9")
        {
            // OSC 9 is a notification in Windows Terminal/iTerm2. The 9;4 form is
            // a taskbar progress sequence and should not ring the tab.
            if (!rest.StartsWith("4;", StringComparison.Ordinal)) notifications.Add(new TerminalNotification("", rest.Length == 0 ? "终端收到新消息" : rest, false));
        }
        else if (code == "99")
        {
            notifications.Add(new TerminalNotification("", "终端收到新消息", false));
        }
    }
}
