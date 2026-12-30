using System;
using System.Collections.Generic;
using NowPlayingCore.NowPlaying;

namespace NowPlayingCore.Spotify
{
    public enum SpotifySourceKind
    {
        Smtc,
        WebApi
    }

    /// <summary>
    /// Arbitrates between the SMTC (desktop app) and Web API Spotify sources
    /// and deduplicates emissions so a track never double-posts.
    ///
    /// Rules:
    /// - SMTC is primary: while the desktop Spotify is playing, Web API
    ///   candidates are suppressed.
    /// - Web API fills in when SMTC has no playing Spotify session
    ///   (e.g. playback on a phone).
    /// - The same title+artist+album is not emitted twice within the
    ///   dedupe window, regardless of source.
    /// - Paused/stopped candidates never emit; they only update state.
    ///
    /// Pure logic with an injected clock; thread-safe.
    /// </summary>
    public class SpotifyArbitrator
    {
        private readonly object gate = new object();
        private readonly TimeSpan dedupeWindow;
        private readonly TimeSpan smtcActiveWindow;

        private string? lastEmittedKey;
        private readonly List<KeyValuePair<string, DateTimeOffset>> emittedHistory =
            new List<KeyValuePair<string, DateTimeOffset>>();
        private bool smtcPlaying;
        private bool externalIntervened;
        private DateTimeOffset smtcLastPlayingAt;

        public SpotifyArbitrator(TimeSpan? dedupeWindow = null, TimeSpan? smtcActiveWindow = null)
        {
            this.dedupeWindow = dedupeWindow ?? TimeSpan.FromSeconds(60);
            // SMTC events are push-based; if no playing signal refreshed the
            // state recently we still trust the last state until a pause/none
            // signal arrives. The window only guards against a missed pause
            // event wedging Web API suppression forever.
            this.smtcActiveWindow = smtcActiveWindow ?? TimeSpan.FromMinutes(30);
        }

        public static string TrackKey(SongInfo song)
        {
            return string.Join("\n",
                Normalize(song.Title), Normalize(song.Artist), Normalize(song.Album));
        }

        private static string Normalize(string? value)
        {
            return (value ?? "").Trim().ToLowerInvariant();
        }

        /// <summary>
        /// Feeds one candidate. Returns the SongInfo to emit, or null to suppress.
        /// Pass song=null with isPlaying=false for "no session / nothing playing".
        /// </summary>
        /// <summary>
        /// Records that a non-Spotify source (e.g. foobar2000 via the pipe)
        /// emitted a track. After that, a Spotify track that was emitted
        /// before may emit again on a genuine playback transition (resume /
        /// track change), instead of being suppressed as a duplicate
        /// forever. Heartbeat/poll re-offers still do not re-emit.
        /// </summary>
        public void NoteExternalEmission(SongInfo song)
        {
            lock (gate)
            {
                if (TrackKey(song) != lastEmittedKey) externalIntervened = true;
            }
        }

        public SongInfo? Offer(SpotifySourceKind source, SongInfo? song, bool isPlaying, DateTimeOffset now,
            bool isTransition = false)
        {
            lock (gate)
            {
                if (source == SpotifySourceKind.Smtc)
                {
                    smtcPlaying = isPlaying && song != null;
                    if (smtcPlaying) smtcLastPlayingAt = now;
                }

                if (!isPlaying || song == null) return null;
                if (string.IsNullOrWhiteSpace(song.Title)) return null;

                if (source == SpotifySourceKind.WebApi && IsSmtcActive(now))
                {
                    return null;
                }

                var key = TrackKey(song);
                // Never emit the same track twice in a row (a long track
                // re-offered by heartbeat/polling must not re-post), and
                // suppress quick A-B-A flips within the dedupe window.
                // Exception: returning to Spotify after another player
                // (pipe source) emitted in between is a genuine switch,
                // not a duplicate.
                var intentionalReturn = isTransition && externalIntervened;
                if (key == lastEmittedKey && !intentionalReturn) return null;
                emittedHistory.RemoveAll(e => now - e.Value >= dedupeWindow);
                if (!intentionalReturn && emittedHistory.Exists(e => e.Key == key)) return null;

                lastEmittedKey = key;
                externalIntervened = false;
                emittedHistory.RemoveAll(e => e.Key == key);
                emittedHistory.Add(new KeyValuePair<string, DateTimeOffset>(key, now));
                return song;
            }
        }

        /// <summary>True while SMTC reported playing recently enough to stay primary.</summary>
        public bool IsSmtcActive(DateTimeOffset now)
        {
            lock (gate)
            {
                return smtcPlaying && now - smtcLastPlayingAt < smtcActiveWindow;
            }
        }

        /// <summary>Clears state (e.g. when both sources are disabled).</summary>
        public void Reset()
        {
            lock (gate)
            {
                lastEmittedKey = null;
                emittedHistory.Clear();
                smtcPlaying = false;
                externalIntervened = false;
            }
        }
    }
}
