using System.Runtime.InteropServices;
using Microsoft.Win32;
using PixelPoint = System.Drawing.Point;

namespace Lyra;

public partial class App : Application
{
    internal static Preferences State { get; private set; } = new();
    private readonly Mutex _instance = new(false, @"Local\Lyra.M.Widgets");
    private Tray? _tray;
    private readonly TaskbarStyler _taskbar = new();
    private NowPlaying? _media;
    private GlassWindow? _player, _shelf, _dock;
    private Library? _library;
    private SettingsWindow? _settings;
    private Track _track = Track.Idle;
    private bool _quitting, _ownsInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try { _ownsInstance = _instance.WaitOne(0); }
        catch (AbandonedMutexException) { _ownsInstance = true; }
        if (!_ownsInstance) { Shutdown(); return; }

        State = Preferences.Load();
        State.LiveGlassChanged += LiveGlass.ConfigureAll;
        var area = Forms.Screen.PrimaryScreen!.WorkingArea;
        double dpi = GetDpiForSystem() / 96d;
        int Px(double dips) => (int)Math.Round(dips * dpi);
        MigrateLayout();
        if (State.Record.X == null && State.Shelf.X == null && State.Dock.X == null)
        {
            double fit = area.Height >= Px(650) ? 1 : area.Height >= Px(540) ? .85 : .70;
            State.Record.Scale = State.Shelf.Scale = State.Dock.Scale = fit;
        }
        var turntable = new Turntable();
        _library = new();
        _player = new GlassWindow(300, 300, turntable, State.Record);
        _shelf = new GlassWindow(Library.PanelWidth, Library.PanelHeight, _library, State.Shelf);
        int dockWidth = Dock.WidthFor(area.Width, dpi, State.Dock.Scale);
        _dock = new GlassWindow(dockWidth, Dock.PanelHeight, new Dock(), State.Dock);
        MainWindow = _player;
        _player.Moving += _library.CloseFolder;
        _shelf.Moving += _library.CloseFolder;
        _dock.Moving += _library.CloseFolder;
        _player.Closed += (_, _) => RequestQuit();
        _shelf.Closed += (_, _) => RequestQuit();
        _dock.Closed += (_, _) => RequestQuit();

        double size = State.Record.Scale;
        int top = area.Top + Math.Max(0, (area.Height - Px(Library.PanelHeight * size)) / 2);
        int left = area.Right - Px(44 + (300 + 18 + Library.PanelWidth) * size);
        _player.ShowWidget(new PixelPoint(left, top + Px((Library.PanelHeight - 300) * size / 2)));
        _shelf.ShowWidget(default, delay: 95, beside: _player);
        _dock.ShowWidget(new PixelPoint(area.Left + (area.Width - Px(dockWidth * State.Dock.Scale)) / 2,
            area.Bottom - Px(32 + Dock.PanelHeight * State.Dock.Scale)), delay: 150);

        _tray = new(OpenSettings, Quit);
        _taskbar.Select(State.Taskbar);
        _media = new(track => Dispatcher.InvokeAsync(() =>
        {
            _track = track;
            turntable.ShowTrack(track);
            _settings?.ShowTrack(track);
        }));
        _media.Start();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    internal static void Notify(string text)
    {
        if (Current is not App app) return;
        if (app.Dispatcher.CheckAccess() && app._settings is { IsActive: true } settings)
            settings.ShowNotice(text);
        else
            app._tray?.Notify(text);
    }

    private void OpenSettings()
    {
        if (_quitting || _player == null || _shelf == null || _dock == null) return;
        _library?.CloseFolder();
        if (_settings == null)
        {
            var window = new SettingsWindow(_player, _shelf, _dock, _taskbar);
            _settings = window;
            window.Closed += (_, _) => _settings = null;
            window.ShowTrack(_track);
            window.Show();
        }
        else if (_settings.WindowState == WindowState.Minimized)
            _settings.WindowState = WindowState.Normal;
        _settings.Activate();
    }

    private static void MigrateLayout()
    {
        // Only reflow the old horizontal shelf. ShowWidget saves its new
        // position once, then later launches honour manual dragging.
        if (State.LayoutVersion >= 2) return;
        State.LayoutVersion = 2;
        State.Shelf.X = State.Shelf.Y = null;
        State.Shelf.Scale = State.Record.Scale;
        State.Dock.Scale = State.Record.Scale;
    }

    private void OnDisplayChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.HasShutdownStarted) return;
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_quitting) return;
            _library?.CloseFolder();
            _player?.Constrain();
            _shelf?.Constrain();
            _dock?.Constrain();
            _player?.RefreshGlass(true);
            _shelf?.RefreshGlass(true);
            _dock?.RefreshGlass(true);
            _taskbar.Refresh();
        });
    }

    private void RequestQuit()
    {
        if (!_quitting) Dispatcher.InvokeAsync(Quit);
    }

    private void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        _library?.CloseFolder();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _quitting = true;
        if (_ownsInstance)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            State.LiveGlassChanged -= LiveGlass.ConfigureAll;
            _taskbar.Dispose();
            ScreenSampler.Shutdown();
            _media?.Dispose();
            _tray?.Close();
            _instance.ReleaseMutex();
        }
        _instance.Dispose();
        base.OnExit(e);
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();
}
