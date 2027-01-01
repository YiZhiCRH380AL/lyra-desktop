using System.Runtime.InteropServices;
using Microsoft.Win32;
using PixelPoint = System.Drawing.Point;

namespace Lyra;

public partial class App : Application
{
    internal static Preferences State { get; private set; } = new();
    private readonly Mutex _instance = new(false, @"Local\Lyra.M.Widgets");
    private Tray? _tray;
    private NowPlaying? _media;
    private GlassWindow? _player, _shelf;
    private Library? _library;
    private bool _quitting, _ownsInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try { _ownsInstance = _instance.WaitOne(0); }
        catch (AbandonedMutexException) { _ownsInstance = true; }
        if (!_ownsInstance) { Shutdown(); return; }

        State = Preferences.Load();
        var area = Forms.Screen.PrimaryScreen!.WorkingArea;
        double dpi = GetDpiForSystem() / 96d;
        int Px(double dips) => (int)Math.Round(dips * dpi);
        if (State.Record.X == null && State.Shelf.X == null)
        {
            double fit = area.Height >= Px(600) ? 1 : area.Height >= Px(490) ? .85 : .70;
            State.Record.Scale = State.Shelf.Scale = fit;
        }
        MigrateAlignedShelf();
        var turntable = new Turntable();
        _library = new();
        _player = new GlassWindow(Library.PanelWidth, Library.PanelWidth, turntable, State.Record);
        _shelf = new GlassWindow(Library.PanelWidth, Library.PanelHeight, _library, State.Shelf);
        MainWindow = _player;
        _player.Moving += _library.CloseFolder;
        _shelf.Moving += _library.CloseFolder;
        _player.Closed += (_, _) => RequestQuit();
        _shelf.Closed += (_, _) => RequestQuit();

        double size = State.Record.Scale;
        int y = area.Top + Math.Clamp((area.Height - Px(560 * size)) / 2, 0, Px(82));
        int left = area.Right - Px(44 + Library.PanelWidth * size);
        _player.ShowWidget(new PixelPoint(left, y));
        _shelf.ShowWidget(new PixelPoint(left, y + Px((Library.PanelWidth + 22) * size)), delay: 95);

        _tray = new(_player, _shelf, Quit);
        _media = new(track => Dispatcher.InvokeAsync(() => turntable.ShowTrack(track)));
        _media.Start();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    internal static void Notify(string text) => (Current as App)?._tray?.Notify(text);

    private static void MigrateAlignedShelf()
    {
        if (State.LayoutVersion >= 1) return;
        State.LayoutVersion = 1;
        // Older shelves were 44 DIPs wider. Only migrate a vertical stack,
        // leaving side-by-side and separate-monitor layouts where they were.
        if (State.Record is { X: int x, Y: int y } && State.Shelf is { X: int sx, Y: int sy })
        {
            var display = Forms.Screen.FromPoint(new PixelPoint(x, y));
            if (display.Bounds.Contains(sx, sy) && Math.Abs(sx - x) < Math.Abs(sy - y))
            {
                State.Shelf.X = x;
                State.Shelf.Scale = State.Record.Scale;
            }
        }
        State.Save();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => RefreshDesktop(true);
    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.Desktop or UserPreferenceCategory.General or UserPreferenceCategory.Color)
            RefreshDesktop(false);
    }

    private async void RefreshDesktop(bool reposition)
    {
        await Task.Run(Wallpaper.Invalidate).ConfigureAwait(false);
        if (Dispatcher.HasShutdownStarted) return;
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_quitting) return;
            if (reposition)
            {
                _library?.CloseFolder();
                _player?.Constrain();
                _shelf?.Constrain();
            }
            _player?.RefreshGlass(true);
            _shelf?.RefreshGlass(true);
            _library?.RefreshGlass();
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
            SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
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
