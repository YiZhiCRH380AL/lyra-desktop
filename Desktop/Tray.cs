using System.Drawing;

namespace Lyra;

internal sealed class Tray
{
    private readonly Dispatcher _ui;
    private readonly GlassWindow _record, _library, _dock;
    private readonly Action _quit;
    private volatile Forms.ContextMenuStrip? _menu;
    private Forms.NotifyIcon? _icon;
    private volatile bool _closed;

    public Tray(GlassWindow record, GlassWindow library, GlassWindow dock, Action quit)
    {
        _ui = Dispatcher.CurrentDispatcher;
        _record = record;
        _library = library;
        _dock = dock;
        _quit = quit;
        var worker = new Thread(Run) { IsBackground = true, Name = "Lyra · Tray" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    private void Run()
    {
        using var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Finishes());
        var live = new Forms.ToolStripMenuItem("实时折射") { CheckOnClick = true, Checked = App.State.LiveGlass,
            ToolTipText = "在本机取样组件背后的屏幕区域。需要截图或录制 Lyra 时请关闭。" };
        live.Click += (_, _) =>
        {
            bool enabled = live.Checked;
            _ui.InvokeAsync(() => App.State.ChangeLiveGlass(enabled));
        };
        menu.Items.Add(live);
        menu.Items.Add(Topmost());
        menu.Items.Add(Sizes("唱片机大小", _record));
        menu.Items.Add(Sizes("应用区大小", _library));
        menu.Items.Add(Sizes("Dock 大小", _dock));
        menu.Items.Add("应用区对齐唱片机", null, (_, _) => _ui.InvokeAsync(() => _library.AlignTo(_record)));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 Lyra", null, (_, _) =>
        {
            if (_icon != null) _icon.Visible = false;
            _ui.InvokeAsync(_quit, DispatcherPriority.Send);
            Forms.Application.ExitThread();
        });
        using var image = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        using var icon = new Forms.NotifyIcon
        {
            Icon = image ?? SystemIcons.Application, Text = "Lyra M · 天琴座", ContextMenuStrip = menu
        };
        _icon = icon;
        _ = menu.Handle;
        _menu = menu;
        if (_closed) return;
        icon.Visible = true;
        Forms.Application.Run();
        icon.Visible = false;
        _menu = null;
        _icon = null;
    }

    private Forms.ToolStripMenuItem Finishes()
    {
        var group = new Forms.ToolStripMenuItem("玻璃通透度");
        foreach (var (title, finish) in new[] { ("极透", GlassFinish.Crystal), ("清透", GlassFinish.Clear), ("柔光", GlassFinish.Soft) })
        {
            var item = new Forms.ToolStripMenuItem(title) { Checked = App.State.Finish == finish };
            item.Click += (_, _) =>
            {
                foreach (Forms.ToolStripMenuItem option in group.DropDownItems) option.Checked = option == item;
                _ui.InvokeAsync(() => App.State.ChangeFinish(finish));
            };
            group.DropDownItems.Add(item);
        }
        return group;
    }

    private Forms.ToolStripMenuItem Topmost()
    {
        var item = new Forms.ToolStripMenuItem("永久置顶") { CheckOnClick = true, Checked = App.State.AlwaysOnTop };
        item.Click += (_, _) =>
        {
            bool value = item.Checked;
            _ui.InvokeAsync(() => App.State.ChangeAlwaysOnTop(value));
        };
        return item;
    }

    private Forms.ToolStripMenuItem Sizes(string title, GlassWindow widget)
    {
        var group = new Forms.ToolStripMenuItem(title);
        foreach (var percent in new[] { 70, 85, 100, 115, 130, 150 })
        {
            double factor = percent / 100d;
            var item = new Forms.ToolStripMenuItem($"{percent}%");
            group.DropDownOpening += (_, _) => item.Checked = Math.Abs(widget.Scale - factor) < .001;
            item.Click += (_, _) => _ui.InvokeAsync(() => widget.ResizeTo(factor));
            group.DropDownItems.Add(item);
        }
        return group;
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
