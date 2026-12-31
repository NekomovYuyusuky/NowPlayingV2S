using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NowPlayingCore.Core;
using Xunit;

namespace NowPlayingV2UTest
{
    public class MisskeyApiTest
    {
        [Fact]
        public void BuildMiAuthUrl()
        {
            var url = MisskeyApi.BuildMiAuthUrl("misskey.example", "session-guid");
            Assert.Equal(
                "https://misskey.example/miauth/session-guid?name=%E3%81%AA%E3%81%86%E3%81%B7%E3%82%8CV2S&permission=write:notes,write:drive",
                url);
        }

        [Fact]
        public void BuildMiAuthCheckUrl()
        {
            var url = MisskeyApi.BuildMiAuthCheckUrl("misskey.example", "session-guid");
            Assert.Equal("https://misskey.example/api/miauth/session-guid/check", url);
        }

        [Fact]
        public void BuildNoteCreateBodyWithoutFileIds()
        {
            var json = MisskeyApi.BuildNoteCreateBody("TOKEN", "Nowplaying test");
            var obj = JObject.Parse(json);
            Assert.Equal("TOKEN", obj["i"]);
            Assert.Equal("Nowplaying test", obj["text"]);
            Assert.Equal("public", obj["visibility"]);
            Assert.Null(obj["fileIds"]);
        }

        [Fact]
        public void BuildNoteCreateBodyWithFileIds()
        {
            var json = MisskeyApi.BuildNoteCreateBody("TOKEN", "text", new[] { "file1", "file2" });
            var obj = JObject.Parse(json);
            Assert.Equal(new[] { "file1", "file2" }, obj["fileIds"]!.ToObject<string[]>());
        }

        [Fact]
        public void BuildNoteCreateBodyEmptyFileIdsOmitsField()
        {
            var json = MisskeyApi.BuildNoteCreateBody("TOKEN", "text", Array.Empty<string>());
            var obj = JObject.Parse(json);
            Assert.Null(obj["fileIds"]);
        }

        [Fact]
        public void BuildNoteCreateBodyEscapesSpecialCharacters()
        {
            var text = "line1\nline2 \"quoted\" \\ back";
            var json = MisskeyApi.BuildNoteCreateBody("TOKEN", text);
            var obj = JObject.Parse(json);
            Assert.Equal(text, obj["text"]);
        }

        [Fact]
        public void BuildMeBody()
        {
            var json = MisskeyApi.BuildMeBody("TOKEN");
            var obj = JObject.Parse(json);
            Assert.Equal("TOKEN", obj["i"]);
            Assert.Single(obj.Properties());
        }
    }

    public class MisskeyAccountTest
    {
        [Fact]
        public void MaxTweetLengthIs3000()
        {
            var account = new MisskeyAccount("misskey.example", "token");
            Assert.Equal(3000, account.MaxTweetLength);
        }

        [Fact]
        public void CountTextMatchesMastodonCounting()
        {
            var account = new MisskeyAccount("misskey.example", "token");
            Assert.Equal(MastodonAccount.CountTextStatic("あいうえお"), account.CountText("あいうえお"));
            Assert.Equal(MastodonAccount.CountTextStatic("Hello, world!"), account.CountText("Hello, world!"));
        }

        [Fact]
        public void JsonRoundTripKeepsHostAndToken()
        {
            //config.jsonへの保存/読み込み(MastodonAccountと同じ平文保存方式)との互換性確認
            var account = new MisskeyAccount("misskey.example", "token123");
            account.Name = "なうぷれユーザー";
            var json = JsonConvert.SerializeObject(account);
            var deserialized = JsonConvert.DeserializeObject<MisskeyAccount>(json);
            Assert.NotNull(deserialized);
            Assert.Equal("misskey.example", deserialized!.Host);
            Assert.Equal("token123", deserialized.Token);
            Assert.Equal("なうぷれユーザー", deserialized.Name);
        }

        [Fact]
        public void JsonContainsHostAndTokenFields()
        {
            var account = new MisskeyAccount("misskey.example", "token123");
            var json = JObject.Parse(JsonConvert.SerializeObject(account));
            Assert.Equal("misskey.example", json["Host"]);
            Assert.Equal("token123", json["Token"]);
        }
    }
}