using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Lyra;

internal sealed record Track(string Title, string Artist, BitmapSource? Cover, bool Playing)
{
    public static readonly Track Idle = new("暂无播放", "", null, false);
}

// A single consumer coalesces bursts of track, artwork and playback events.
// The caption fallback sleeps while a playing media session has metadata.
internal sealed class NowPlaying(Action<Track> display) : IDisposable
{
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Session> _sources = [];
    private int _version;
    private Track _last = Track.Idle;

    public void Start() => _ = Task.Run(Listen);

    private void Signal(object sender, object args)
    {
        Interlocked.Increment(ref _version);
        try { _wake.Release(); }
        catch (SemaphoreFullException) { }
    }

    private async Task Listen()
    {
        var stop = _stop.Token;
        Manager? manager = null;
        try
        {
            try
            {
                manager = await Manager.RequestAsync().AsTask(stop);
                if (manager != null)
                {
                    manager.CurrentSessionChanged += Signal;
                    manager.SessionsChanged += Signal;
                }
            }
            catch (Exception e) when (!stop.IsCancellationRequested) { System.Diagnostics.Trace.WriteLine(e); }
            Signal(this, this);
            Track native = Track.Idle;
            while (!stop.IsCancellationRequested)
            {
                var changed = await _wake.WaitAsync(native.Playing ? Timeout.Infinite : 4500, stop);
                if (!changed || manager == null)
                {
                    Present(native);
                    continue;
                }
                await Task.Delay(90, stop);
                _wake.Wait(0);
                int version = Volatile.Read(ref _version);
                try
                {
                    var current = manager.GetCurrentSession();
                    var sessions = manager.GetSessions().ToList();
                    if (current != null && !sessions.Contains(current)) sessions.Insert(0, current);
                    Subscribe(sessions);
                    var best = sessions
                        .Select(s => (session: s, state: Playback(s)))
                        .Where(p => p.state is Status.Playing or Status.Paused or Status.Opened or Status.Changing)
                        .OrderByDescending(p => p.state == Status.Playing)
                        .ThenByDescending(p => p.session == current)
                        .ToArray();
                    var track = Track.Idle;
                    foreach (var (session, state) in best)
                    {
                        try
                        {
                            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                            limit.CancelAfter(TimeSpan.FromSeconds(4));
                            var metadata = await session.TryGetMediaPropertiesAsync().AsTask(limit.Token);
                            if (metadata == null || string.IsNullOrWhiteSpace(metadata.Title)) continue;
                            string artist = string.IsNullOrWhiteSpace(metadata.Artist) ? metadata.AlbumArtist : metadata.Artist;
                            var cover = await ReadCover(metadata.Thumbnail, limit.Token);
                            track = new(metadata.Title.Trim(), artist?.Trim() ?? "", cover, state == Status.Playing);
                            break;
                        }
                        catch (Exception) when (!stop.IsCancellationRequested) { /* Player exited mid-read. */ }
                    }
                    if (version == Volatile.Read(ref _version) && !stop.IsCancellationRequested)
                    {
                        native = track;
                        Present(native);
                    }
                }
                catch (Exception) when (!stop.IsCancellationRequested) { Present(native = Track.Idle); }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { System.Diagnostics.Trace.WriteLine(e); }
        finally
        {
            if (manager != null)
            {
                manager.CurrentSessionChanged -= Signal;
                manager.SessionsChanged -= Signal;
            }
            Subscribe([]);
        }
    }

    private void Present(Track native)
    {
        var track = native.Playing ? native : PlayerCaption.Find() ?? native;
        if (track == _last || _stop.IsCancellationRequested) return;
        _last = track;
        display(track);
    }

    private void Subscribe(List<Session> sources)
    {
        foreach (var old in _sources.Except(sources).ToArray())
        {
            _sources.Remove(old);
            try
            {
                old.MediaPropertiesChanged -= Signal;
                old.PlaybackInfoChanged -= Signal;
            }
            catch (System.Runtime.InteropServices.COMException) { }
        }
        foreach (var added in sources.Except(_sources).ToArray())
        {
            _sources.Add(added);
            added.MediaPropertiesChanged += Signal;
            added.PlaybackInfoChanged += Signal;
        }
    }

    private static Status Playback(Session source)
    {
        try { return source.GetPlaybackInfo()?.PlaybackStatus ?? Status.Closed; }
        catch { return Status.Closed; }
    }

    private static async Task<BitmapSource?> ReadCover(IRandomAccessStreamReference? thumbnail, CancellationToken token)
    {
        if (thumbnail == null) return null;
        try
        {
            using var stream = await thumbnail.OpenReadAsync().AsTask(token);
            if (stream.Size is 0 or > 12 * 1024 * 1024) return null;
            using var reader = new DataReader(stream.GetInputStreamAt(0));
            var length = await reader.LoadAsync((uint)stream.Size).AsTask(token);
            var bytes = new byte[length];
            reader.ReadBytes(bytes);
            using var data = new MemoryStream(bytes);
            var cover = new BitmapImage();
            cover.BeginInit();
            cover.CacheOption = BitmapCacheOption.OnLoad;
            cover.DecodePixelWidth = 420;
            cover.StreamSource = data;
            cover.EndInit();
            cover.Freeze();
            return cover;
        }
        catch { return null; }
    }

    public void Dispose() => _stop.Cancel();
}
