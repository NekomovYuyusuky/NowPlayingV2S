using System;
using System.Threading;
using System.Threading.Tasks;
using NowPlayingCore.NowPlaying;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace NowPlayingV2.Spotify
{
    /// <summary>
    /// Reads the Spotify desktop app's playback state via Windows SMTC
    /// (GlobalSystemMediaTransportControlsSessionManager).
    /// Emits candidates only; arbitration/dedupe lives in SpotifyCoordinator.
    /// </summary>
    public class SmtcSpotifySource : IDisposable
    {
        /// <summary>(song, isPlaying). song is null when paused/stopped/absent.</summary>
        public event Action<SongInfo?, bool>? Candidate;
        public event Action<string>? StatusChanged;

        private GlobalSystemMediaTransportControlsSessionManager? manager;
        private GlobalSystemMediaTransportControlsSession? session;
        private Timer? heartbeat;
        private readonly SemaphoreSlim publishGate = new SemaphoreSlim(1, 1);
        private volatile bool running;

        public async Task StartAsync()
        {
            if (running) return;
            running = true;
            try
            {
                manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                manager.SessionsChanged += OnSessionsChanged;
                RefreshSession();
                // Periodic re-check: refreshes the arbitrator's SMTC-active
                // timestamp and recovers from any missed event.
                heartbeat = new Timer(_ => { _ = PublishCurrentAsync(); }, null,
                    TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
                await PublishCurrentAsync();
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"SMTC初期化エラー: {ex.Message}");
            }
        }

        public void Stop()
        {
            running = false;
            heartbeat?.Dispose();
            heartbeat = null;
            if (manager != null)
            {
                manager.SessionsChanged -= OnSessionsChanged;
                manager = null;
            }
            DetachSession();
        }

        public void Dispose() => Stop();

        private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
        {
            RefreshSession();
            _ = PublishCurrentAsync();
        }

        private void RefreshSession()
        {
            GlobalSystemMediaTransportControlsSession? found = null;
            try
            {
                if (manager != null)
                {
                    foreach (var s in manager.GetSessions())
                    {
                        if (s.SourceAppUserModelId != null &&
                            s.SourceAppUserModelId.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            found = s;
                            break;
                        }
                    }
                }
            }
            catch
            {
                found = null;
            }

            if (ReferenceEquals(found, session)) return;
            DetachSession();
            session = found;
            if (session != null)
            {
                session.MediaPropertiesChanged += OnSessionChanged;
                session.PlaybackInfoChanged += OnSessionChanged;
            }
        }

        private void DetachSession()
        {
            if (session == null) return;
            try
            {
                session.MediaPropertiesChanged -= OnSessionChanged;
                session.PlaybackInfoChanged -= OnSessionChanged;
            }
            catch
            {
                // Session may already be gone; nothing to clean up.
            }
            session = null;
        }

        private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args)
        {
            _ = PublishCurrentAsync();
        }

        private async Task PublishCurrentAsync()
        {
            if (!running) return;
            if (!await publishGate.WaitAsync(0)) return;
            try
            {
                RefreshSession();
                var current = session;
                if (current == null)
                {
                    Candidate?.Invoke(null, false);
                    return;
                }

                var playback = current.GetPlaybackInfo();
                if (playback == null ||
                    playback.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    Candidate?.Invoke(null, false);
                    return;
                }

                var propsTask = current.TryGetMediaPropertiesAsync().AsTask();
                if (await Task.WhenAny(propsTask, Task.Delay(TimeSpan.FromSeconds(5))) != propsTask)
                    return;
                var props = await propsTask;
                if (props == null || string.IsNullOrWhiteSpace(props.Title))
                {
                    Candidate?.Invoke(null, false);
                    return;
                }

                var albumArtBase64 = await ReadThumbnailBase64Async(props.Thumbnail);
                var song = new SongInfo(
                    props.Title,
                    props.Artist,
                    props.AlbumTitle,
                    props.AlbumArtist,
                    albumArtBase64,
                    "");
                Candidate?.Invoke(song, true);
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"SMTC取得エラー: {ex.Message}");
                Candidate?.Invoke(null, false);
            }
            finally
            {
                publishGate.Release();
            }
        }

        private static async Task<string> ReadThumbnailBase64Async(IRandomAccessStreamReference? thumbnail)
        {
            if (thumbnail == null) return "";
            try
            {
                var openTask = thumbnail.OpenReadAsync().AsTask();
                if (await Task.WhenAny(openTask, Task.Delay(TimeSpan.FromSeconds(5))) != openTask)
                    return "";
                using var stream = await openTask;
                if (stream == null || stream.Size == 0 || stream.Size > 5 * 1024 * 1024) return "";
                var reader = new DataReader(stream.GetInputStreamAt(0));
                await reader.LoadAsync((uint)stream.Size);
                var bytes = new byte[stream.Size];
                reader.ReadBytes(bytes);
                return Convert.ToBase64String(bytes);
            }
            catch
            {
                return "";
            }
        }
    }
}
