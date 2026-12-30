using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using NowPlayingCore.Core;
using NowPlayingCore.NowPlaying;
using NowPlayingCore.Tsumugi;
using Xunit;

namespace NowPlayingV2UTest
{
    public class TweetConverterTest
    {
        [Fact]
        public void TestAutoShortenTweet()
        {
            //setup test instance
            var dummysong = new SongInfo();
            var constructor_mastodon = typeof(MastodonAccount).GetConstructor(
                BindingFlags.NonPublic | BindingFlags.Instance,
                null, new Type[0], null);
            var mastodonaccount = (MastodonAccount) constructor_mastodon.Invoke(null);
            //500 chars text
            var testtext500 = "";
            500.Times(i => { testtext500 += (new[] {"ほ", "げ"}).OrderBy((k => Guid.NewGuid())).ToArray().First(); });
            var testtext765 = "";
            765.Times(i =>
            {
                testtext765 += "白石紬はぽんこつかわいい".ToCharArray().Select(c => c.ToString()).ToArray()
                    .OrderBy((k => Guid.NewGuid())).ToArray().First();
            });
            //Test Mastodon counter
            Assert.True(mastodonaccount.CountText(testtext500) == 500);
            var testconvtext3 = TweetConverter.SongInfoToString(testtext500, dummysong, true, mastodonaccount);
            Assert.True(mastodonaccount.CountText(testconvtext3) == 500);
            var testconvtext4 = TweetConverter.SongInfoToString(testtext765, dummysong, true, mastodonaccount);
            Assert.True(mastodonaccount.CountText(testconvtext4) == 500);
        }
    }
}