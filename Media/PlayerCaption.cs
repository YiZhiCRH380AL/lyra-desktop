using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Lyra;

// Some Windows players publish only a title. Inspect just active output
// sessions on the default multimedia endpoint, never audio samples.
internal static class PlayerCaption
{
    private static readonly Dictionary<string, bool> ArtistFirst = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cloudmusic"] = false, ["QQMusic"] = false, ["KuGou"] = true,
        ["KwMusic"] = false, ["KuwoMusic"] = false, ["Spotify"] = true,
        ["AIMP"] = true, ["foobar2000"] = true, ["MusicBee"] = true
    };
    private static readonly string[] Brands =
        ["网易云音乐", "QQ音乐", "酷狗音乐", "酷我音乐", "Spotify", "AIMP", "foobar2000", "MusicBee"];

    public static Track? Find()
    {
        try
        {
            using var devices = new ScopedCom<IDeviceEnumerator>((IDeviceEnumerator)
                Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), true)!)!);
            using var speakers = new ScopedCom<IDevice>(devices.Value.GetDefaultAudioEndpoint(0, 1));
            Guid iid = typeof(ISessionManager).GUID;
            using var manager = new ScopedCom<ISessionManager>(speakers.Value.Activate(ref iid, 23, 0));
            using var sessions = new ScopedCom<ISessions>(manager.Value.GetSessionEnumerator());
            int count = sessions.Value.GetCount();
            for (int i = 0; i < count; i++)
            {
                try
                {
                    using var session = new ScopedCom<object>(sessions.Value.GetSession(i));
                    if (session.Value is not IControl control || control.GetState() != 1) continue;
                    int pid = control.GetProcessId();
                    if (pid <= 0) continue;
                    using var player = Process.GetProcessById(pid);
                    if (!ArtistFirst.TryGetValue(player.ProcessName, out bool reversed)) continue;
                    var track = Parse(player.MainWindowTitle, reversed);
                    if (track != null) return track;
                }
                catch (Exception e) when (e is COMException or ArgumentException or InvalidOperationException
                    or System.ComponentModel.Win32Exception or InvalidCastException) { }
            }
        }
        catch (Exception e) { Trace.WriteLine(e); }
        return null;
    }

    private static Track? Parse(string caption, bool reversed)
    {
        if (string.IsNullOrWhiteSpace(caption)) return null;
        var parts = caption.Split([" - ", " – ", " — ", " | "], StringSplitOptions.TrimEntries)
            .Where(p => !Brands.Contains(p, StringComparer.OrdinalIgnoreCase)).ToArray();
        if (parts.Length != 2 || parts.Any(string.IsNullOrWhiteSpace)) return null;
        return new(parts[reversed ? 1 : 0], parts[reversed ? 0 : 1], null, true);
    }

    private sealed class ScopedCom<T>(T value) : IDisposable where T : class
    {
        public T Value { get; } = value;
        public void Dispose() => Marshal.ReleaseComObject(Value);
    }

    // The unused entries keep the original Windows Core Audio vtable order.
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        void EnumAudioEndpoints();
        [return: MarshalAs(UnmanagedType.Interface)] IDevice GetDefaultAudioEndpoint(int flow, int role);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [return: MarshalAs(UnmanagedType.Interface)] ISessionManager Activate(ref Guid iid, int context, nint activation);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionManager
    {
        void GetAudioSessionControl();
        void GetSimpleAudioVolume();
        [return: MarshalAs(UnmanagedType.Interface)] ISessions GetSessionEnumerator();
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessions
    {
        int GetCount();
        [return: MarshalAs(UnmanagedType.IUnknown)] object GetSession(int index);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IControl
    {
        int GetState();
        void GetDisplayName();
        void SetDisplayName();
        void GetIconPath();
        void SetIconPath();
        void GetGroupingParam();
        void SetGroupingParam();
        void RegisterAudioSessionNotification();
        void UnregisterAudioSessionNotification();
        void GetSessionIdentifier();
        void GetSessionInstanceIdentifier();
        int GetProcessId();
    }
}
