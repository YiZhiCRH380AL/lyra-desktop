using System.Drawing;

namespace Lyra;

internal sealed class Tray
{
    private readonly Dispatcher _ui;
    private readonly Action _openSettings, _toggleMemo, _quit;
    private volatile Forms.ContextMenuStrip? _menu;
    private Forms.NotifyIcon? _icon;
    private volatile bool _closed;

    public Tray(Action openSettings, Action toggleMemo, Action quit)
    {
        _ui = Dispatcher.CurrentDispatcher;
        _openSettings = openSettings;
        _toggleMemo = toggleMemo;
        _quit = quit;
        var worker = new Thread(Run) { IsBackground = true, Name = "Lyra · Tray" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    private void Run()
    {
        using var menu = new Forms.ContextMenuStrip();
        using var image = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        using var icon = new Forms.NotifyIcon
        {
            Icon = image ?? SystemIcons.Application, Text = "Lyra M · 单击打开设置", ContextMenuStrip = menu
        };
        _icon = icon;
        _ = menu.Handle;
        _menu = menu;
        if (_closed) return;
        icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) _ui.InvokeAsync(_openSettings);
        };
        Populate(menu);
        icon.Visible = true;
        Forms.Application.Run();
        icon.Visible = false;
        _menu = null;
        _icon = null;
    }

    private void Populate(Forms.ContextMenuStrip menu)
    {
        menu.Items.Add("打开设置", null, (_, _) => _ui.InvokeAsync(_openSettings));
        menu.Items.Add("显示/隐藏备忘录", null, (_, _) => _ui.InvokeAsync(_toggleMemo));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 Lyra", null, (_, _) =>
        {
            if (_icon != null) _icon.Visible = false;
            _ui.InvokeAsync(_quit, DispatcherPriority.Send);
            Forms.Application.ExitThread();
        });
        MenuMotion.Attach(menu);
    }

    private void Post(Action callback)
    {
        try { _menu?.BeginInvoke(callback); }
        catch (InvalidOperationException) { }
    }

    public void Notify(string text) => Post(() => _icon?.ShowBalloonTip(4000, "Lyra", text, Forms.ToolTipIcon.Info));

    public void Close()
    {
        _closed = true;
        Post(() =>
        {
            if (_icon != null) _icon.Visible = false;
            Forms.Application.ExitThread();
        });
    }
}
