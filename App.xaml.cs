using System.Threading;
using Forms = System.Windows.Forms;
namespace Lyra;

public partial class App : Application
{
    private readonly Mutex _instance = new(false, @"Local\Lyra.Desktop.Singleton");
    private readonly EventWaitHandle _wake = new(false, EventResetMode.AutoReset, @"Local\Lyra.Desktop.Wake");
    private RegisteredWaitHandle? _listener;
    private Forms.NotifyIcon? _tray;
    private DockWindow? _dock;
    private Studio? _studio;
    private bool _owned;
    private bool _closing;
    internal DockModel Model { get; private set; } = null!;
    internal static App Host => (App)Current;
    internal bool Exiting => _closing;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try { _owned = _instance.WaitOne(0); }
        catch (AbandonedMutexException) { _owned = true; }
        if (!_owned)
        {
            _wake.Set();
            Shutdown();
            return;
        }
        Model = new DockModel();
        _listener = ThreadPool.RegisterWaitForSingleObject(_wake,
            (_, _) => Dispatcher.InvokeAsync(() => ShowStudio()), null, Timeout.Infinite, false);
        _dock = new DockWindow(Model);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开 Lyra", null, (_, _) => ShowStudio());
        var toggle = menu.Items.Add("显示 Dock", null, (_, _) => Model.SetVisible(!Model.State.Enabled));
        menu.Opening += (_, _) => toggle.Text = Model.State.Enabled ? "隐藏 Dock" : "显示 Dock";
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 Lyra", null, (_, _) => Quit());
        using var stream = GetResourceStream(new Uri("Assets/Lyra.ico", UriKind.Relative))!.Stream;
        _tray = new Forms.NotifyIcon {
            Text = "Lyra · 天琴座", Icon = new System.Drawing.Icon(stream, 32, 32),
            ContextMenuStrip = menu, Visible = true
        };
        _tray.MouseClick += (_, ev) => { if (ev.Button == Forms.MouseButtons.Left) ShowStudio(); };
        ShowStudio(home: true);
        _dock.Sync(Change.Visibility);
    }

    internal void ShowStudio(bool home = false, Entry? folder = null, bool apps = false)
    {
        if (_closing) return;
        if (_studio is null)
        {
            _studio = new Studio(Model);
            MainWindow = _studio;
            _studio.Closed += (_, _) => _studio = null;
            if (!home) _studio.Edit();
            _studio.Show();
        }
        if (apps || folder != null) _studio.Organize(folder);
        if (_studio.WindowState == WindowState.Minimized) _studio.WindowState = WindowState.Normal;
        _studio.Activate();
    }

    internal void Quit()
    {
        _closing = true;
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (!e.Cancel) _closing = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _closing = true;
        _listener?.Unregister(null);
        _wake.Dispose();
        if (_owned)
        {
            Model?.Flush();
            if (_tray is not null)
            {
                _tray.Visible = false;
                _tray.Icon?.Dispose();
                _tray.ContextMenuStrip?.Dispose();
                _tray.Dispose();
            }
            _instance.ReleaseMutex();
        }
        _instance.Dispose();
        base.OnExit(e);
    }
}
