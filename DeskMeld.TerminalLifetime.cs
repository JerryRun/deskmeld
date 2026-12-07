using System;
using System.Reflection;
using System.Windows.Interop;
using Microsoft.Terminal.Wpf;

// Compatibility fix for the pinned WPF wrapper. Its MessageHook handles WM_KILLFOCUS
// with TerminalSetFocused even while DestroyTerminal is freeing the native renderer.
// Stop that hook before HwndHost teardown, rather than calling into a freed renderer.
internal sealed class TerminalNativeLifetime
{
    private readonly HwndHost container;
    private readonly HwndSourceHook messageHook;
    private bool detached;
    public TerminalNativeLifetime(TerminalControl terminal)
    {
        container = terminal.FindName("termContainer") as HwndHost;
        if (container == null) throw new InvalidOperationException("Pinned terminal HWND container was not found.");
        var method = container.GetType().GetMethod("TerminalContainer_MessageHook", BindingFlags.NonPublic | BindingFlags.Instance);
        if (method == null) throw new InvalidOperationException("Pinned terminal lifetime hook was not found.");
        messageHook = (HwndSourceHook)Delegate.CreateDelegate(typeof(HwndSourceHook), container, method);
    }
    public void Detach()
    {
        if (detached) return;
        detached = true; container.MessageHook -= messageHook;
    }
}
