using System.IO;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

namespace Mothership.App;

public sealed record MediaTrackSnapshot(
    bool HasSession,
    string Title,
    string Artist,
    bool IsPlaying,
    BitmapImage? Thumbnail);

/// <summary>
/// Native Windows SMTC (System Media Transport Controls) observer.
/// Works out of the box with Spotify, YouTube, Apple Music, VLC, & Media Player with zero API keys.
/// </summary>
public sealed class MediaNowPlayingService : IDisposable
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _currentSession;
    private bool _disposed;

    public MediaTrackSnapshot Current { get; private set; } = new(false, "", "", false, null);
    public event EventHandler<MediaTrackSnapshot>? TrackChanged;

    public async Task InitializeAsync()
    {
        if (_disposed) return;
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (_disposed || _manager is null) return;

            _manager.CurrentSessionChanged += Manager_CurrentSessionChanged;
            AttachSession(_manager.GetCurrentSession());
            await RefreshTrackAsync();
        }
        catch
        {
            // Graceful no-op on systems without media sessions
        }
    }

    private void Manager_CurrentSessionChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        CurrentSessionChangedEventArgs args)
    {
        if (_disposed) return;
        AttachSession(sender.GetCurrentSession());
        _ = RefreshTrackAsync();
    }

    private void AttachSession(GlobalSystemMediaTransportControlsSession? session)
    {
        if (_currentSession is not null)
        {
            try
            {
                _currentSession.MediaPropertiesChanged -= Session_MediaPropertiesChanged;
                _currentSession.PlaybackInfoChanged -= Session_PlaybackInfoChanged;
            }
            catch { }
        }

        _currentSession = session;
        if (_currentSession is not null)
        {
            try
            {
                _currentSession.MediaPropertiesChanged += Session_MediaPropertiesChanged;
                _currentSession.PlaybackInfoChanged += Session_PlaybackInfoChanged;
            }
            catch { }
        }
    }

    private void Session_MediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args)
    {
        if (!_disposed) _ = RefreshTrackAsync();
    }

    private void Session_PlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
    {
        if (!_disposed) _ = RefreshTrackAsync();
    }

    public async Task RefreshTrackAsync()
    {
        if (_disposed) return;
        var session = _currentSession;
        if (session is null)
        {
            Current = new MediaTrackSnapshot(false, "", "", false, null);
            TrackChanged?.Invoke(this, Current);
            return;
        }

        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            var info = session.GetPlaybackInfo();
            bool playing = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var title = props?.Title?.Trim() ?? "";
            var artist = props?.Artist?.Trim() ?? "";

            BitmapImage? thumb = null;
            if (props?.Thumbnail is not null)
            {
                try
                {
                    using var ras = await props.Thumbnail.OpenReadAsync();
                    using var stream = ras.AsStreamForRead();
                    using var ms = new MemoryStream();
                    await stream.CopyToAsync(ms);
                    ms.Position = 0;

                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 40;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    thumb = bmp;
                }
                catch { }
            }

            Current = new MediaTrackSnapshot(!string.IsNullOrWhiteSpace(title), title, artist, playing, thumb);
            TrackChanged?.Invoke(this, Current);
        }
        catch
        {
            Current = new MediaTrackSnapshot(false, "", "", false, null);
            TrackChanged?.Invoke(this, Current);
        }
    }

    public async Task TogglePlayPauseAsync()
    {
        try
        {
            if (_currentSession is not null)
                await _currentSession.TryTogglePlayPauseAsync();
        }
        catch { }
    }

    public async Task NextTrackAsync()
    {
        try
        {
            if (_currentSession is not null)
                await _currentSession.TrySkipNextAsync();
        }
        catch { }
    }

    public async Task PreviousTrackAsync()
    {
        try
        {
            if (_currentSession is not null)
                await _currentSession.TrySkipPreviousAsync();
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        AttachSession(null);
        if (_manager is not null)
        {
            try { _manager.CurrentSessionChanged -= Manager_CurrentSessionChanged; } catch { }
            _manager = null;
        }
    }
}
