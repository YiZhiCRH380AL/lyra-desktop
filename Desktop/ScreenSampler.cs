using System.Runtime.InteropServices;
using Bounds = System.Drawing.Rectangle;

namespace Lyra;

// Only our local magnifier filters Lyra. Other applications see all windows.
// Run the synchronous image callback on a single STA, shared by all lenses.
internal static class ScreenSampler
{
    private static readonly TaskCompletionSource<Dispatcher?> Ready =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static readonly ScalingCallback Callback = Receive;
    private static readonly Guid Rgba = new("f5c7ad2d-6a8d-43dd-a7a8-a29935261ae9");
    private static readonly Guid Bgra = new("6fddc324-4e03-4bfe-b185-3d77768dc90f");
    private static readonly Guid Pbgra = new("6fddc324-4e03-4bfe-b185-3d77768dc910");
    private static int _started;
    private static nint _host;
    private static readonly Dictionary<Backdrop, Lens> Lenses = [];
    private sealed record Lens(nint Handle, System.Drawing.Size Size) { public nint[]? Applied; }
    private static Bounds _area;
    private static Backdrop? _destination;
    private static Backdrop.Result _result;
    private static volatile bool _stopped;

    public static async Task<Backdrop.Result> Read(Backdrop dest, Bounds area, nint[] excluded)
    {
        if (Interlocked.Exchange(ref _started, 1) == 0)
        {
            var worker = new Thread(Run) { IsBackground = true, Name = "Lyra · Optical sampling" };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }
        var dispatcher = await Ready.Task.ConfigureAwait(false);
        if (dispatcher == null || _stopped) return Backdrop.Result.Failed;
        return await dispatcher.InvokeAsync(() => Capture(dest, area, excluded)).Task.ConfigureAwait(false);
    }

    private static void Run()
    {
        bool initialized = false;
        try
        {
            if (!(initialized = MagInitialize())) return;
            _host = CreateWindowExW(0x080800A0, "Static", "", 0x82000000, 0, 0, 1, 1, 0, 0, 0, 0);
            if (_host == 0) return;
            Ready.TrySetResult(Dispatcher.CurrentDispatcher);
            if (!_stopped) Dispatcher.Run();
        }
        catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex); }
        finally
        {
            Ready.TrySetResult(null);
            if (_host != 0) DestroyWindow(_host);
            if (initialized) MagUninitialize();
        }
    }

    private static Backdrop.Result Capture(Backdrop dest, Bounds area, nint[] excluded)
    {
        if (!Lenses.TryGetValue(dest, out var lens) || area.Size != lens.Size)
        {
            Release(dest);
            var handle = CreateWindowExW(0, "Magnifier", "", 0x50000000, 0, 0, area.Width, area.Height, _host, 0, 0, 0);
            if (handle == 0) return Backdrop.Result.Failed;
            if (!MagSetImageScalingCallback(handle, Callback))
            {
                DestroyWindow(handle);
                return Backdrop.Result.Failed;
            }
            Lenses.Add(dest, lens = new(handle, area.Size));
        }
        if (lens.Applied != excluded)
        {
            if (!MagSetWindowFilterList(lens.Handle, 0, excluded.Length, excluded)) return Backdrop.Result.Failed;
            lens.Applied = excluded;
        }
        _area = area;
        _destination = dest;
        _result = Backdrop.Result.Failed;
        try
        {
            return MagSetWindowSource(lens.Handle, new NativeRect(area)) ? _result : Backdrop.Result.Failed;
        }
        finally { _destination = null; }
    }

    private static bool Receive(nint hwnd, nint pixels, Header header, nint output, Header target,
        NativeRect unclipped, NativeRect clipped, nint dirty)
    {
        // Windows may pass a different HWND here. Only the synchronous
        // MagSetWindowSource call on our STA owns a destination buffer.
        if (_destination == null || pixels == 0 || header.Width != _area.Width || header.Height != _area.Height ||
            header.Stride < header.Width * 4 || header.Stride > int.MaxValue ||
            (ulong)header.Offset + (ulong)header.Stride * header.Height > header.Bytes ||
            (header.Format != Rgba && header.Format != Bgra && header.Format != Pbgra)) return true;
        // The Magnifier desktop callback supplies B,G,R,X bytes on Windows
        // even with the RGBA format identifier. They already match WPF Bgr32.
        try { _result = _destination.Copy(_area, pixels + (int)header.Offset, (int)header.Stride); }
        catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex); }
        return true;
    }

    public static void Release(Backdrop dest)
    {
        if (!Ready.Task.IsCompletedSuccessfully || Ready.Task.Result is not { } dispatcher || _stopped) return;
        if (!dispatcher.CheckAccess()) { dispatcher.InvokeAsync(() => Release(dest)); return; }
        if (Lenses.Remove(dest, out var lens)) DestroyWindow(lens.Handle);
    }

    public static void Shutdown()
    {
        _stopped = true;
        if (Ready.Task.IsCompletedSuccessfully)
            Ready.Task.Result?.BeginInvokeShutdown(DispatcherPriority.Send);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect(Bounds rect)
    {
        public int Left = rect.Left, Top = rect.Top, Right = rect.Right, Bottom = rect.Bottom;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public uint Width, Height;
        public Guid Format;
        public uint Stride, Offset;
        public nuint Bytes;
    }
    private delegate bool ScalingCallback(nint hwnd, nint pixels, Header header, nint output,
        Header target, NativeRect unclipped, NativeRect clipped, nint dirty);

    [DllImport("Magnification.dll")] private static extern bool MagInitialize();
    [DllImport("Magnification.dll")] private static extern bool MagUninitialize();
    [DllImport("Magnification.dll")] private static extern bool MagSetImageScalingCallback(nint hwnd, ScalingCallback callback);
    [DllImport("Magnification.dll")] private static extern bool MagSetWindowFilterList(nint hwnd, int mode, int count, nint[] list);
    [DllImport("Magnification.dll")] private static extern bool MagSetWindowSource(nint hwnd, NativeRect area);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateWindowExW(uint ex, string type, string title, uint style, int x, int y,
        int w, int h, nint parent, nint menu, nint instance, nint arg);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
}
