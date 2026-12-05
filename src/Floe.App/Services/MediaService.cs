using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

namespace Floe.App.Services;

public sealed record MediaInfo(string Title, string Artist, double Progress, ImageSource? Artwork)
{
    /// <summary>Where the track is and how long it runs, in seconds; 0 when the player does not say.</summary>
    public double Position { get; init; }
    public double Duration { get; init; }

    public bool Playing { get; init; }

    /// <summary>The player's app id as Windows reports it (an exe name or a package family).</summary>
    public string Source { get; init; } = string.Empty;
}

public static class MediaService
{
    // the 1 s media poll and the 1.5 s visualizer poll share one query
    private static readonly TimeSpan QueryLifetime = TimeSpan.FromMilliseconds(700);
    private static Task<MediaInfo?>? _query;
    private static DateTime _queryAt = DateTime.MinValue;

    private static GlobalSystemMediaTransportControlsSessionManager? _manager;
    private static DateTime _managerAt = DateTime.UtcNow;

    // the artwork of the current track, so the 1 s poll does not decode it again
    private static string? _artworkTitle;
    private static string? _artworkArtist;
    private static ImageSource? _artwork;
    private static bool _artworkDone;
    private static DateTime _artworkAt;

    public static Task<MediaInfo?> GetAsync()
    {
        // an in-flight query is shared, and a fresh answer is reused
        var last = _query;
        if (last is not null)
        {
            if (!last.IsCompleted)
            {
                return last;
            }

            if (last.IsCompletedSuccessfully && DateTime.UtcNow - _queryAt < QueryLifetime)
            {
                return last;
            }
        }

        var query = QueryAsync();
        _query = query;
        return query;
    }

    private static async Task<MediaInfo?> QueryAsync()
    {
        try
        {
            // every SMTC call below is synchronous WinRT; a hung player must not freeze the caller's thread
            return await Task.Run(ReadMediaAsync).ConfigureAwait(false);
        }
        finally
        {
            _queryAt = DateTime.UtcNow;
        }
    }

    private static async Task<MediaInfo?> ReadMediaAsync()
    {
        try
        {
            var session = await GetSessionAsync();
            if (session is null)
            {
                return null;
            }

            var properties = await session.TryGetMediaPropertiesAsync();
            if (properties is null)
            {
                return null;
            }

            var progress = 0.0;
            double position = 0, duration = 0;
            try
            {
                var timeline = session.GetTimelineProperties();
                var total = (timeline.EndTime - timeline.StartTime).TotalSeconds;
                if (total > 0)
                {
                    // the player reports its position only now and then; carry it on to now while it plays
                    var since = session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                        ? Math.Max(0, (DateTimeOffset.Now - timeline.LastUpdatedTime).TotalSeconds)
                        : 0;
                    if (since > total) since = 0;
                    position = Math.Clamp((timeline.Position - timeline.StartTime).TotalSeconds + since, 0, total);
                    duration = total;
                    progress = position / total;
                }
            }
            catch
            {
                // timeline may be unavailable
            }

            var title = properties.Title ?? string.Empty;
            var artist = properties.Artist ?? string.Empty;
            bool playing = false;
            var source = string.Empty;
            try
            {
                source = session.SourceAppUserModelId ?? string.Empty;
            }
            catch
            {
                // the id may be unavailable
            }

            try
            {
                playing = session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            }
            catch
            {
                // playback info may be unavailable
            }

            return new MediaInfo(
                title,
                artist,
                progress,
                await ReadArtworkAsync(properties, title, artist))
            {
                Position = position,
                Duration = duration,
                Playing = playing,
                Source = source,
            };
        }
        catch
        {
            return null;
        }
    }

    private static async Task<ImageSource?> ReadArtworkAsync(
        GlobalSystemMediaTransportControlsSessionMediaProperties properties,
        string title,
        string artist)
    {
        // a track without art is remembered too, so its thumbnail is not opened again every second; but players
        // often hand the thumbnail over a moment after the title, so a missing one is asked for again every 3 s
        if (_artworkDone && title == _artworkTitle && artist == _artworkArtist
            && (_artwork is not null || DateTime.UtcNow - _artworkAt < TimeSpan.FromSeconds(3)))
        {
            return _artwork;
        }

        // runs inside the background query, so the decode never touches the UI thread
        var artwork = await DecodeArtworkAsync(properties);
        _artworkTitle = title;
        _artworkArtist = artist;
        _artwork = artwork;
        _artworkDone = true;
        _artworkAt = DateTime.UtcNow;
        return artwork;
    }

    private static async Task<ImageSource?> DecodeArtworkAsync(GlobalSystemMediaTransportControlsSessionMediaProperties properties)
    {
        try
        {
            if (properties.Thumbnail is null)
            {
                return null;
            }

            using var stream = await properties.Thumbnail.OpenReadAsync();
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream.AsStreamForRead();
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    public static async Task TogglePlayPauseAsync()
    {
        await RunSessionCommandAsync(async session => await session.TryTogglePlayPauseAsync());
        InvalidateQuery();
    }

    public static async Task PreviousAsync()
    {
        await RunSessionCommandAsync(async session => await session.TrySkipPreviousAsync());
        InvalidateQuery();
    }

    public static async Task NextAsync()
    {
        await RunSessionCommandAsync(async session => await session.TrySkipNextAsync());
        InvalidateQuery();
    }

    private static async Task RunSessionCommandAsync(Func<GlobalSystemMediaTransportControlsSession, Task> command)
    {
        try
        {
            // the session lookup is synchronous WinRT; it must not run on the caller's (UI) thread
            await Task.Run(async () =>
            {
                var session = await GetSessionAsync().ConfigureAwait(false);
                if (session is not null)
                {
                    await command(session).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
        }
        catch
        {
            // ignore
        }
    }

    // the player changed state, so the next read asks again instead of reusing the old answer
    private static void InvalidateQuery() => _queryAt = DateTime.MinValue;

    /// <summary>True when the current SMTC session reports Playing. Never throws.</summary>
    public static async Task<bool> IsPlayingAsync()
    {
        try
        {
            var media = await GetAsync();
            return media?.Playing == true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<GlobalSystemMediaTransportControlsSession?> GetSessionAsync()
    {
        if (_manager is null)
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        }

        try
        {
            if (_manager is null)
            {
                return null;
            }

            // a long-lived manager can keep a paused tab as "current" while another app plays
            foreach (var session in _manager.GetSessions())
            {
                if (session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    return session;
                }
            }

            // nothing reports Playing: a long-lived manager can also go stale and stop seeing a player that paused and
            // resumed (Spotify does this), so while nothing plays it is asked for afresh every few seconds
            if (DateTime.UtcNow - _managerAt > TimeSpan.FromSeconds(4))
            {
                _managerAt = DateTime.UtcNow;
                _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                foreach (var session in _manager.GetSessions())
                {
                    if (session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    {
                        return session;
                    }
                }
            }

            return _manager.GetCurrentSession();
        }
        catch
        {
            // a dead manager is re-requested on the next call
            _manager = null;
            return null;
        }
    }
}
