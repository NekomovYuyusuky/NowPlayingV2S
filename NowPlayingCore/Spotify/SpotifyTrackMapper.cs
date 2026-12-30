using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using NowPlayingCore.NowPlaying;

namespace NowPlayingCore.Spotify
{
    /// <summary>Result of parsing a Spotify "currently playing" response.</summary>
    public class SpotifyNowPlaying
    {
        public bool IsPlaying { get; }
        public string TrackId { get; }
        public string AlbumArtUrl { get; }
        public SongInfo Song { get; }

        public SpotifyNowPlaying(bool isPlaying, string trackId, string albumArtUrl, SongInfo song)
        {
            IsPlaying = isPlaying;
            TrackId = trackId ?? "";
            AlbumArtUrl = albumArtUrl ?? "";
            Song = song;
        }

        /// <summary>Returns a copy whose SongInfo carries the given base64 album art.</summary>
        public SpotifyNowPlaying WithAlbumArt(string albumArtBase64)
        {
            var s = Song;
            return new SpotifyNowPlaying(IsPlaying, TrackId, AlbumArtUrl,
                new SongInfo(s.Title, s.Artist, s.Album, s.AlbumArtist, albumArtBase64, s.Year,
                    s.TrackCount, s.Composer, s.Group));
        }
    }

    /// <summary>
    /// Pure mapping from Spotify Web API JSON to SongInfo.
    /// Kept free of HTTP/UI so it can be unit-tested anywhere.
    /// </summary>
    public static class SpotifyTrackMapper
    {
        /// <summary>
        /// Parses GET /v1/me/player/currently-playing response JSON.
        /// Returns null when nothing is playing, the item is missing,
        /// or the item is not a track (e.g. a podcast episode).
        /// Album art is not downloaded here; see SpotifyNowPlaying.AlbumArtUrl.
        /// </summary>
        public static SpotifyNowPlaying? ParseCurrentlyPlaying(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            JObject root;
            try
            {
                root = JObject.Parse(json);
            }
            catch
            {
                return null;
            }

            var item = root["item"] as JObject;
            if (item == null) return null;
            var type = (string?)item["type"];
            if (!string.IsNullOrEmpty(type) && type != "track") return null;

            var isPlaying = (bool?)root["is_playing"] ?? false;
            var trackId = (string?)item["id"] ?? "";
            var title = (string?)item["name"] ?? "";
            var artist = JoinArtistNames(item["artists"] as JArray);

            var album = item["album"] as JObject;
            var albumName = album != null ? (string?)album["name"] ?? "" : "";
            var albumArtist = album != null ? JoinArtistNames(album["artists"] as JArray) : "";
            var releaseDate = album != null ? (string?)album["release_date"] ?? "" : "";
            var year = releaseDate.Length >= 4 ? releaseDate.Substring(0, 4) : releaseDate;
            var albumArtUrl = LargestImageUrl(album?["images"] as JArray);

            var song = new SongInfo(title, artist, albumName, albumArtist, "", year);
            return new SpotifyNowPlaying(isPlaying, trackId, albumArtUrl, song);
        }

        private static string JoinArtistNames(JArray? artists)
        {
            if (artists == null) return "";
            var names = artists
                .Select(a => (string?)a["name"])
                .Where(n => !string.IsNullOrEmpty(n))
                .ToArray();
            return string.Join(", ", names);
        }

        private static string LargestImageUrl(JArray? images)
        {
            if (images == null || images.Count == 0) return "";
            var best = images
                .OrderByDescending(i => (int?)i["width"] ?? 0)
                .First();
            return (string?)best["url"] ?? "";
        }
    }
}
