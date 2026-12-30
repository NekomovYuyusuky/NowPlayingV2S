using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using NowPlayingCore.NowPlaying;
using NowPlayingCore.Spotify;
using NowPlayingV2.Core;

namespace NowPlayingV2.Spotify
{
    /// <summary>
    /// Owns the SMTC and Web API Spotify sources, arbitrates between them
    /// (SMTC primary, Web API fills in), and emits accepted tracks through
    /// PipeListener so AutoTweet/UI behave exactly as for pipe sources.
    /// </summary>
    public static class SpotifyCoordinator
    {
        private static readonly SpotifyArbitrator Arbitrator = new SpotifyArbitrator();
        private static readonly SmtcSpotifySource Smtc = new SmtcSpotifySource();
        private static readonly SpotifyWebApiSource WebApi = new SpotifyWebApiSource();
        private static readonly HttpClient ArtHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        private static readonly object Gate = new object();

        private static bool wired;
        private static bool pipeWired;
        private static readonly Dictionary<SpotifySourceKind, (string? Key, bool Playing)> LastCandidate =
            new Dictionary<SpotifySourceKind, (string?, bool)>();
        private static bool smtcRunning;
        private static string? cachedArtUrl;
        private static string cachedArtBase64 = "";

        public static string Status { get; private set; } = "Spotify: 未起動";
        public static event Action<string>? StatusChanged;

        public static void Start() => ApplySettings();

        public static void Stop()
        {
            lock (Gate)
            {
                Smtc.Stop();
                smtcRunning = false;
                WebApi.Stop();
                Arbitrator.Reset();
            }
        }

        /// <summary>Starts/stops sources to match current settings. Safe to call repeatedly.</summary>
        public static void ApplySettings()
        {
            lock (Gate)
            {
                WireOnce();
                WirePipeOnce();
                var config = ConfigStore.StaticConfig;

                if (config.EnableSpotifySmtc && !smtcRunning)
                {
                    smtcRunning = true;
                    _ = Smtc.StartAsync();
                }
                else if (!config.EnableSpotifySmtc && smtcRunning)
                {
                    Smtc.Stop();
                    smtcRunning = false;
                    Arbitrator.Offer(SpotifySourceKind.Smtc, null, false, DateTimeOffset.UtcNow);
                }

                if (config.EnableSpotifyWebApi)
                {
                    if (string.IsNullOrWhiteSpace(config.SpotifyClientId))
                    {
                        WebApi.Stop();
                        SetStatus("Spotify Web API: Client ID未設定");
                    }
                    else
                    {
                        WebApi.Start(
                            () => ConfigStore.StaticConfig.SpotifyClientId,
                            () => ConfigStore.StaticConfig.SpotifyPollIntervalSecond);
                    }
                }
                else
                {
                    WebApi.Stop();
                }

                if (!config.EnableSpotifySmtc && !config.EnableSpotifyWebApi)
                {
                    SetStatus("Spotify: 無効");
                }
            }
        }

        /// <summary>Runs the Web API consent flow, then (re)starts polling if enabled.</summary>
        public static async Task AuthorizeAsync()
        {
            WireOnce();
            await WebApi.AuthorizeAsync(ConfigStore.StaticConfig.SpotifyClientId);
            ApplySettings();
        }

        private static void WireOnce()
        {
            if (wired) return;
            wired = true;
            Smtc.Candidate += (song, isPlaying) =>
                _ = OnCandidateAsync(SpotifySourceKind.Smtc, song, isPlaying, null);
            WebApi.Candidate += (song, isPlaying, albumArtUrl) =>
                _ = OnCandidateAsync(SpotifySourceKind.WebApi, song, isPlaying, albumArtUrl);
            Smtc.StatusChanged += SetStatus;
            WebApi.StatusChanged += SetStatus;
        }

        private static void WirePipeOnce()
        {
            if (pipeWired) return;
            var listener = PipeListener.StaticPipeListener;
            if (listener == null) return;
            pipeWired = true;
            listener.OnPipeMusicPlay += song => Arbitrator.NoteExternalEmission(song);
        }

        private static async Task OnCandidateAsync(SpotifySourceKind source, SongInfo? song,
            bool isPlaying, string? albumArtUrl)
        {
            // A transition is a resume or a track change, as opposed to a
            // heartbeat/poll re-offer of the same playing track.
            var key = song != null ? SpotifyArbitrator.TrackKey(song) : null;
            bool isTransition;
            lock (Gate)
            {
                LastCandidate.TryGetValue(source, out var prev);
                isTransition = isPlaying && song != null && (!prev.Playing || prev.Key != key);
                LastCandidate[source] = (key, isPlaying && song != null);
            }
            var accepted = Arbitrator.Offer(source, song, isPlaying, DateTimeOffset.UtcNow, isTransition);
            if (accepted == null) return;

            var finalSong = accepted;
            if (string.IsNullOrEmpty(finalSong.AlbumArtBase64) && !string.IsNullOrEmpty(albumArtUrl))
            {
                var base64 = await DownloadAlbumArtBase64Async(albumArtUrl!);
                if (!string.IsNullOrEmpty(base64))
                {
                    finalSong = new SongInfo(finalSong.Title, finalSong.Artist, finalSong.Album,
                        finalSong.AlbumArtist, base64, finalSong.Year,
                        finalSong.TrackCount, finalSong.Composer, finalSong.Group);
                }
            }

            PipeListener.StaticPipeListener?.EmitSongInfo(finalSong);
        }

        private static async Task<string> DownloadAlbumArtBase64Async(string url)
        {
            lock (Gate)
            {
                if (url == cachedArtUrl) return cachedArtBase64;
            }
            try
            {
                var bytes = await ArtHttp.GetByteArrayAsync(url);
                if (bytes.Length == 0 || bytes.Length > 5 * 1024 * 1024) return "";
                var base64 = Convert.ToBase64String(bytes);
                lock (Gate)
                {
                    cachedArtUrl = url;
                    cachedArtBase64 = base64;
                }
                return base64;
            }
            catch
            {
                return "";
            }
        }

        private static void SetStatus(string status)
        {
            Status = status;
            StatusChanged?.Invoke(status);
        }
    }
}
