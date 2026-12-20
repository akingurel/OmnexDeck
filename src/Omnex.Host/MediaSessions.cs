using Windows.Media.Control;

namespace Omnex.Host;

public sealed record MediaSnapshot(string? Title, string? Artist, string? Application, bool Playing, bool Available, string? Error);

/// <summary>
/// Reads the current Windows media session (GSMTC) and sends transport commands to it.
/// Available is true only when Windows reports a current session; Playing is true only when
/// that session reports PlaybackStatus.Playing. Requests are serialized by a SemaphoreSlim.
/// </summary>
/// <remarks>
/// Requires the WinRT projection (target framework net10.0-windows10.0.19041.0 or later).
/// Apps that do not integrate with System Media Transport Controls never appear here; in that
/// case ReadAsync returns an empty snapshot and CommandAsync returns false so the caller can
/// fall back to media keys.
/// </remarks>
public sealed class MediaSessions : IDisposable
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

    // Not disposed in Dispose(): disposing a SemaphoreSlim while another thread is waiting on or
    // releasing it can throw. It owns no unmanaged handle unless AvailableWaitHandle is used.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private GlobalSystemMediaTransportControlsSessionManager? _manager; // guarded by _gate
    private int _disposed;

    public async Task<MediaSnapshot> ReadAsync()
    {
        ThrowIfDisposed();
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            GlobalSystemMediaTransportControlsSessionManager manager;
            try
            {
                manager = await GetManagerAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not ObjectDisposedException)
            {
                return new MediaSnapshot(null, null, null, false, false, "Media sessions unsupported: " + ex.Message);
            }

            GlobalSystemMediaTransportControlsSession? session;
            try
            {
                session = manager.GetCurrentSession();
            }
            catch (Exception ex)
            {
                return new MediaSnapshot(null, null, null, false, false, "Media session read failed: " + ex.Message);
            }
            if (session is null)
                return new MediaSnapshot(null, null, null, false, false, null);

            string? application = null;
            bool playing = false;
            var errors = new List<string>();
            try
            {
                application = Blank(session.SourceAppUserModelId);
                var playback = session.GetPlaybackInfo();
                playing = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            }
            catch (Exception ex) { errors.Add("Playback: " + ex.Message); }

            string? title = null, artist = null;
            try
            {
                var props = await session.TryGetMediaPropertiesAsync().AsTask().WaitAsync(CallTimeout).ConfigureAwait(false);
                if (props is not null)
                {
                    title = Blank(props.Title);
                    artist = Blank(props.Artist);
                }
            }
            catch (Exception ex) { errors.Add("Properties: " + ex.Message); }

            return new MediaSnapshot(title, artist, application, playing, true, errors.Count == 0 ? null : string.Join("; ", errors));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Sends "playPause", "next" or "previous" (case-insensitive) to the current session.
    /// Returns false when GSMTC is unavailable, there is no current session, or the session
    /// declines the command. Throws on unknown commands, on timeout and on WinRT failures,
    /// because the command may already have reached the app and a media-key fallback could
    /// then act twice.
    /// </summary>
    public async Task<bool> CommandAsync(string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> op = command.ToLowerInvariant() switch
        {
            "playpause" => s => s.TryTogglePlayPauseAsync(),
            "next" => s => s.TrySkipNextAsync(),
            "previous" => s => s.TrySkipPreviousAsync(),
            _ => throw new ArgumentException($"Unknown media command '{command}'.", nameof(command)),
        };

        ThrowIfDisposed();
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            GlobalSystemMediaTransportControlsSessionManager manager;
            try
            {
                manager = await GetManagerAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not ObjectDisposedException)
            {
                return false; // GSMTC unsupported/unavailable: nothing was sent.
            }

            var session = manager.GetCurrentSession();
            if (session is null) return false;

            return await op(session).AsTask().WaitAsync(CallTimeout).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        // Idempotent and lock-free: in-flight calls finish normally (they hold the gate and release it
        // in finally); calls that start or acquire the gate afterwards throw ObjectDisposedException.
        Interlocked.Exchange(ref _disposed, 1);
    }

    /// <summary>Must be called while holding _gate. Failures are not cached, so a later call retries.</summary>
    private async Task<GlobalSystemMediaTransportControlsSessionManager> GetManagerAsync()
    {
        if (_manager is not null) return _manager;
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync()
            .AsTask().WaitAsync(CallTimeout).ConfigureAwait(false);
        _manager = manager ?? throw new InvalidOperationException("Windows returned no media session manager.");
        return _manager;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
