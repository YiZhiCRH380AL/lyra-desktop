using System.Runtime.InteropServices;
using System.Diagnostics;

namespace Lyra;

// Local WASAPI loopback. Audio is reduced to a low-frequency envelope in
// memory and immediately discarded. Nothing is written or transmitted.
internal sealed class AudioPulse(Action<double> changed) : IDisposable
{
    private const int Loopback = 0x20000;
    private const int EventCallback = 0x40000;
    private const uint Silent = 2;
    private readonly AutoResetEvent _wake = new(false);
    private Thread? _worker;
    private volatile bool _playing, _disposed;

    public void SetPlaying(bool playing)
    {
        if (_disposed || _playing == playing) return;
        _playing = playing;
        if (_worker == null)
        {
            _worker = new Thread(Run) { IsBackground = true, Name = "Lyra · Audio pulse" };
            _worker.Start();
        }
        _wake.Set();
    }

    private void Run()
    {
        try
        {
            while (!_disposed)
            {
                if (!_playing) { _wake.WaitOne(); continue; }
                try { Capture(); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Trace.WriteLine(ex);
                    if (!_disposed && _playing) _wake.WaitOne(2000);
                }
            }
        }
        finally { _wake.Dispose(); }
    }

    private void Capture()
    {
        using var ready = new AutoResetEvent(false);
        WaitHandle[] events = [_wake, ready];
        object? enumeratorObject = null, deviceObject = null, clientObject = null, captureObject = null;
        nint formatPtr = 0;
        try
        {
            var enumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), true)!;
            enumeratorObject = Activator.CreateInstance(enumeratorType)!;
            var enumerator = (IMMDeviceEnumerator)enumeratorObject;
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var device));
            deviceObject = device;
            Guid audioClientId = typeof(IAudioClient).GUID;
            Marshal.ThrowExceptionForHR(device.Activate(ref audioClientId, 23, 0, out var client));
            clientObject = client;
            var audio = (IAudioClient)client;
            Marshal.ThrowExceptionForHR(audio.GetMixFormat(out formatPtr));
            var format = Marshal.PtrToStructure<WaveFormat>(formatPtr);
            int channels = format.Channels;
            int stride = format.BlockAlign;
            int encoding = format.Encoding;
            if (encoding == 0xFFFE && format.ExtraSize >= 22)
            {
                var subtype = Marshal.PtrToStructure<Guid>(formatPtr + 24);
                encoding = subtype == new Guid("00000003-0000-0010-8000-00AA00389B71") ? 3 :
                    subtype == new Guid("00000001-0000-0010-8000-00AA00389B71") ? 1 : 0;
            }
            bool floating = encoding == 3;
            int bytes = format.Bits / 8;
            if (channels is < 1 or > 32 || format.SamplesPerSecond < 8000 || stride < channels * bytes ||
                (floating ? format.Bits != 32 : encoding != 1 || format.Bits is not (16 or 24 or 32)))
                throw new InvalidDataException("Unsupported Windows audio format.");
            Marshal.ThrowExceptionForHR(audio.Initialize(0, Loopback | EventCallback, 0, 0, formatPtr, 0));
            Marshal.ThrowExceptionForHR(audio.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle()));
            Guid captureClientId = typeof(IAudioCaptureClient).GUID;
            Marshal.ThrowExceptionForHR(audio.GetService(ref captureClientId, out var capture));
            captureObject = capture;
            var input = (IAudioCaptureClient)capture;
            Marshal.ThrowExceptionForHR(audio.Start());
            try
            {
                double coefficient = 1 - Math.Exp(-2 * Math.PI * 155 / format.SamplesPerSecond);
                double low = 0, fast = 0, baseline = 0, previous = 0;
                long lastBeat = 0, checkDevice = Environment.TickCount64;
                int window = (int)format.SamplesPerSecond / 100;
                int samples = 0;
                double square = 0;
                while (_playing && !_disposed)
                {
                    if (Environment.TickCount64 - checkDevice >= 2500)
                    {
                        checkDevice = Environment.TickCount64;
                        Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var current));
                        try
                        {
                            Marshal.ThrowExceptionForHR(device.GetId(out string id));
                            Marshal.ThrowExceptionForHR(current.GetId(out string next));
                            if (id != next) return;
                        }
                        finally { Marshal.ReleaseComObject(current); }
                    }
                    Marshal.ThrowExceptionForHR(input.GetNextPacketSize(out uint packet));
                    if (packet == 0) { WaitHandle.WaitAny(events, 1000); continue; }
                    Marshal.ThrowExceptionForHR(input.GetBuffer(out nint data, out uint frames, out uint flags, out _, out _));
                    try
                    {
                        for (int frame = 0; frame < frames; frame++)
                        {
                            double mono = 0;
                            if ((flags & Silent) == 0 && data != 0)
                            {
                                var p = data + frame * stride;
                                mono = ReadSample(p, format.Bits, floating);
                                if (channels > 1) mono = .5 * (mono + ReadSample(p + bytes, format.Bits, floating));
                            }
                            low += coefficient * (mono - low);
                            square += low * low;
                            if (++samples < window) continue;
                            // Compare the 10 ms bass envelope with the last
                            // half-second. Trigger once per attack, even on
                            // a sustained note, and reject quiet noise.
                            double level = Math.Sqrt(square / samples);
                            square = 0;
                            samples = 0;
                            fast += .56 * (level - fast);
                            baseline += .024 * (fast - baseline);
                            double floor = Math.Max(.0025, baseline);
                            long now = Stopwatch.GetTimestamp();
                            if (fast > 1.32 * floor && fast - previous > .16 * floor &&
                                (lastBeat == 0 || Stopwatch.GetElapsedTime(lastBeat, now).TotalMilliseconds >= 185))
                            {
                                changed(Math.Clamp(.32 + (fast - floor) / (floor * 3), .4, 1));
                                lastBeat = now;
                            }
                            previous = fast;
                        }
                    }
                    finally { Marshal.ThrowExceptionForHR(input.ReleaseBuffer(frames)); }
                }
            }
            finally { audio.Stop(); }
        }
        finally
        {
            if (formatPtr != 0) Marshal.FreeCoTaskMem(formatPtr);
            Release(captureObject);
            Release(clientObject);
            Release(deviceObject);
            Release(enumeratorObject);
        }
    }

    private static unsafe double ReadSample(nint source, ushort bits, bool floating)
    {
        if (floating)
        {
            float value = *(float*)source;
            return float.IsFinite(value) ? Math.Clamp(value, -1, 1) : 0;
        }
        if (bits == 16) return Marshal.ReadInt16(source) / 32768d;
        if (bits == 24)
        {
            int value = Marshal.ReadByte(source) | Marshal.ReadByte(source, 1) << 8 | Marshal.ReadByte(source, 2) << 16;
            if ((value & 0x800000) != 0) value |= unchecked((int)0xFF000000);
            return value / 8388608d;
        }
        return Marshal.ReadInt32(source) / 2147483648d;
    }

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _playing = false;
        if (_worker == null) { _disposed = true; _wake.Dispose(); return; }
        _disposed = true;
        try { _wake.Set(); } catch (ObjectDisposedException) { }
    }

    private enum DataFlow { Render = 0 }
    private enum Role { Multimedia = 1 }
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public ushort Encoding, Channels;
        public uint SamplesPerSecond, AverageBytesPerSecond;
        public ushort BlockAlign, Bits, ExtraSize;
    }
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(DataFlow flow, uint state, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(DataFlow flow, Role role, out IMMDevice device);
    }
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        [PreserveSig] int OpenPropertyStore(uint mode, out nint properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint flags, long duration, long periodicity, nint format, nint session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int mode, nint format, out nint closest);
        [PreserveSig] int GetMixFormat(out nint format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(nint handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
    private interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out nint data, out uint frames, out uint flags, out ulong position, out ulong qpc);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }
}
