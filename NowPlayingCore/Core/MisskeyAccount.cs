using System;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace NowPlayingCore.Core
{
    /// <summary>
    /// Misskeyアカウント。MastodonAccountと同型だが、ライブラリ使わずHttpClientでAPIを叩く。
    /// 認可はMiAuth(アプリ登録不要)で行い、トークンはconfig.jsonに平文で保存する(Mastodonと同じ扱い)。
    /// </summary>
    public class MisskeyAccount : AccountContainer
    {
        [JsonProperty] public string Host { get; private set; } = "";

        [JsonProperty] public string Token { get; private set; } = "";

        //Will be called on Json.NET deserialization
        [JsonConstructor]
        public MisskeyAccount(string host, string token)
        {
            Host = host;
            Token = token;
        }

        [JsonProperty] private string IDCache = "";

        public override string ID => $"{IDCache}({Host})";

        //Misskey既定の文字数上限。インスタンス依存だが固定でよい。
        public override int MaxTweetLength => 3000;

        public override async Task UpdateCache()
        {
            var json = await MisskeyClient.PostApiAsync(Host, "i", MisskeyApi.BuildMeBody(Token));
            var user = Newtonsoft.Json.Linq.JObject.Parse(json);
            IDCache = user.Value<string>("username") ?? "";
            Name = user.Value<string>("name") ?? IDCache;
        }

        public override async Task UpdateStatus(string UpdateText)
        {
            await MisskeyClient.PostApiAsync(Host, "notes/create",
                MisskeyApi.BuildNoteCreateBody(Token, UpdateText));
        }

        public override async Task UpdateStatus(string UpdateText, string base64image)
        {
            var data = System.Convert.FromBase64String(base64image);
            var filetype = Matsuri.ImageTool.GetFileTypeFromBytes(data);
            var fileId = await MisskeyClient.UploadDriveFileAsync(Host, Token, data, $"nowplaying.{filetype}");
            await MisskeyClient.PostApiAsync(Host, "notes/create",
                MisskeyApi.BuildNoteCreateBody(Token, UpdateText, new[] { fileId }));
        }

        public override int CountText(string text) => MastodonAccount.CountTextStatic(text);
    }
}