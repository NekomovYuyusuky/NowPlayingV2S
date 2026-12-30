using System;
using NowPlayingCore.NowPlaying;
using NowPlayingCore.Spotify;
using Xunit;

namespace NowPlayingV2UTest
{
    public class SpotifyTrackMapperTest
    {
        private const string PlayingJson = @"{
            ""is_playing"": true,
            ""currently_playing_type"": ""track"",
            ""item"": {
                ""id"": ""track123"",
                ""type"": ""track"",
                ""name"": ""Song Title"",
                ""artists"": [{""name"": ""Artist A""}, {""name"": ""Artist B""}],
                ""album"": {
                    ""name"": ""Album Name"",
                    ""release_date"": ""2024-05-01"",
                    ""artists"": [{""name"": ""Album Artist""}],
                    ""images"": [
                        {""url"": ""https://img.example/64.jpg"", ""width"": 64, ""height"": 64},
                        {""url"": ""https://img.example/640.jpg"", ""width"": 640, ""height"": 640},
                        {""url"": ""https://img.example/300.jpg"", ""width"": 300, ""height"": 300}
                    ]
                }
            }
        }";

        [Fact]
        public void ParsePlayingTrack()
        {
            var result = SpotifyTrackMapper.ParseCurrentlyPlaying(PlayingJson);
            Assert.NotNull(result);
            Assert.True(result!.IsPlaying);
            Assert.Equal("track123", result.TrackId);
            Assert.Equal("Song Title", result.Song.Title);
            Assert.Equal("Artist A, Artist B", result.Song.Artist);
            Assert.Equal("Album Name", result.Song.Album);
            Assert.Equal("Album Artist", result.Song.AlbumArtist);
            Assert.Equal("2024", result.Song.Year);
            Assert.Equal("https://img.example/640.jpg", result.AlbumArtUrl);
            Assert.Equal("", result.Song.Composer);
            Assert.Equal("", result.Song.TrackCount);
        }

        [Fact]
        public void ParsePausedTrack()
        {
            var json = PlayingJson.Replace("\"is_playing\": true", "\"is_playing\": false");
            var result = SpotifyTrackMapper.ParseCurrentlyPlaying(json);
            Assert.NotNull(result);
            Assert.False(result!.IsPlaying);
        }

        [Fact]
        public void ParseNothingPlaying()
        {
            Assert.Null(SpotifyTrackMapper.ParseCurrentlyPlaying(""));
            Assert.Null(SpotifyTrackMapper.ParseCurrentlyPlaying(@"{""is_playing"":false,""item"":null}"));
            Assert.Null(SpotifyTrackMapper.ParseCurrentlyPlaying("not json"));
        }

        [Fact]
        public void ParseEpisodeReturnsNull()
        {
            var json = @"{""is_playing"":true,""currently_playing_type"":""episode"",
                ""item"":{""id"":""ep1"",""type"":""episode"",""name"":""Episode""}}";
            Assert.Null(SpotifyTrackMapper.ParseCurrentlyPlaying(json));
        }

        [Fact]
        public void ParseYearOnlyReleaseDate()
        {
            var json = PlayingJson.Replace("2024-05-01", "1999");
            var result = SpotifyTrackMapper.ParseCurrentlyPlaying(json);
            Assert.Equal("1999", result!.Song.Year);
        }

        [Fact]
        public void WithAlbumArtCopiesFields()
        {
            var result = SpotifyTrackMapper.ParseCurrentlyPlaying(PlayingJson)!.WithAlbumArt("BASE64");
            Assert.Equal("BASE64", result.Song.AlbumArtBase64);
            Assert.Equal("Song Title", result.Song.Title);
        }
    }

    public class SpotifyArbitratorTest
    {
        private static SongInfo Song(string title, string artist = "Artist", string album = "Album")
            => new SongInfo(title, artist, album, artist, "", "2024");

        private static readonly DateTimeOffset T0 = new DateTimeOffset(2026, 12, 30, 0, 0, 0, TimeSpan.Zero);

        [Fact]
        public void SmtcEmitsAndWebApiSameTrackSuppressed()
        {
            var arb = new SpotifyArbitrator();
            Assert.NotNull(arb.Offer(SpotifySourceKind.Smtc, Song("A"), true, T0));
            // Same track via Web API while SMTC plays: suppressed.
            Assert.Null(arb.Offer(SpotifySourceKind.WebApi, Song("A"), true, T0.AddSeconds(5)));
            // Different track via Web API while SMTC plays: SMTC is primary.
            Assert.Null(arb.Offer(SpotifySourceKind.WebApi, Song("B"), true, T0.AddSeconds(6)));
        }

        [Fact]
        public void WebApiFillsInWhenSmtcPaused()
        {
            var arb = new SpotifyArbitrator();
            Assert.NotNull(arb.Offer(SpotifySourceKind.Smtc, Song("A"), true, T0));
            Assert.Null(arb.Offer(SpotifySourceKind.Smtc, null, false, T0.AddSeconds(30)));
            // Phone playback of another track now emits.
            Assert.NotNull(arb.Offer(SpotifySourceKind.WebApi, Song("B"), true, T0.AddSeconds(35)));
        }

        [Fact]
        public void SameTrackNeverEmitsTwiceInARow()
        {
            var arb = new SpotifyArbitrator();
            Assert.NotNull(arb.Offer(SpotifySourceKind.WebApi, Song("A"), true, T0));
            // Long track re-offered by polling/heartbeat after dedupe window.
            Assert.Null(arb.Offer(SpotifySourceKind.WebApi, Song("A"), true, T0.AddMinutes(10)));
            Assert.Null(arb.Offer(SpotifySourceKind.Smtc, Song("A"), true, T0.AddMinutes(11)));
        }

        [Fact]
        public void QuickFlipBackWithinWindowSuppressed()
        {
            var arb = new SpotifyArbitrator();
            Assert.NotNull(arb.Offer(SpotifySourceKind.Smtc, Song("A"), true, T0));
            Assert.NotNull(arb.Offer(SpotifySourceKind.Smtc, Song("B"), true, T0.AddSeconds(10)));
            Assert.Null(arb.Offer(SpotifySourceKind.Smtc, Song("A"), true, T0.AddSeconds(20)));
            // After the window, A may emit again.
            Assert.NotNull(arb.Offer(SpotifySourceKind.Smtc, Song("A"), true, T0.AddSeconds(90)));
        }

        [Fact]
        public void ReturnAfterExternalPlayerReEmitsOnTransition()
        {
            var arb = new SpotifyArbitrator();
            Assert.NotNull(arb.Offer(SpotifySourceKind.Smtc, Song("A"), true, T0, isTransition: true));
            // foobar2000 (pipe) plays something else in between.
            arb.NoteExternalEmission(Song("X"));
            // Heartbeat re-offer of the still-playing Spotify track: no re-emit.
            Assert.Null(arb.Offer(SpotifySourceKind.Smtc, Song("A"), true, T0.AddSeconds(30)));
            // User pauses Spotify, then resumes it: genuine switch back.
            Assert.Null(arb.Offer(SpotifySourceKind.Smtc, null, false, T0.AddSeconds(40)));
            Assert.NotNull(arb.Offer(SpotifySourceKind.Smtc, Song("A"), true, T0.AddSeconds(50), isTransition: true));
        }

        [Fact]
        public void ResumeSameTrackWithoutExternalPlayerDoesNotReEmit()
        {
            var arb = new SpotifyArbitrator();
            Assert.NotNull(arb.Offer(SpotifySourceKind.Smtc, Song("A"), true, T0, isTransition: true));
            Assert.Null(arb.Offer(SpotifySourceKind.Smtc, null, false, T0.AddSeconds(30)));
            Assert.Null(arb.Offer(SpotifySourceKind.Smtc, Song("A"), true, T0.AddSeconds(40), isTransition: true));
        }

        [Fact]
        public void PausedNeverEmits()
        {
            var arb = new SpotifyArbitrator();
            Assert.Null(arb.Offer(SpotifySourceKind.Smtc, Song("A"), false, T0));
            Assert.Null(arb.Offer(SpotifySourceKind.WebApi, Song("A"), false, T0));
            Assert.Null(arb.Offer(SpotifySourceKind.WebApi, null, false, T0));
        }

        [Fact]
        public void KeyNormalizationIgnoresCaseAndWhitespace()
        {
            var arb = new SpotifyArbitrator();
            Assert.NotNull(arb.Offer(SpotifySourceKind.Smtc, Song("Title", "Artist", "Album"), true, T0));
            Assert.Null(arb.Offer(SpotifySourceKind.WebApi, Song(" title ", "ARTIST", "album"), true, T0.AddSeconds(3)));
        }
    }
}
