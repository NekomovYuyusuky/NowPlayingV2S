using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NowPlayingCore.Core
{
    /// <summary>
    /// Misskey APIへのリクエスト組み立て用の純粋関数(HTTP通信は行わない)。
    /// </summary>
    public static class MisskeyApi
    {
        /// <summary>MiAuth認可画面に表示されるアプリ名。</summary>
        public const string AppName = "なうぷれV2S";

        /// <summary>MiAuthで要求する権限(投稿とドライブアップロード)。</summary>
        public const string MiAuthPermission = "write:notes,write:drive";

        /// <summary>
        /// MiAuth認可ページURLを組み立てる。
        /// 例: https://misskey.example/miauth/{session}?name=なうぷれV2S&amp;permission=write:notes,write:drive
        /// </summary>
        public static string BuildMiAuthUrl(string host, string session)
            => $"https://{host}/miauth/{session}?name={Uri.EscapeDataString(AppName)}&permission={MiAuthPermission}";

        /// <summary>
        /// MiAuthチェックAPIのURLを組み立てる。
        /// 例: https://misskey.example/api/miauth/{session}/check
        /// </summary>
        public static string BuildMiAuthCheckUrl(string host, string session)
            => $"https://{host}/api/miauth/{session}/check";

        /// <summary>
        /// notes/createのリクエストJSONを組み立てる。
        /// fileIdsを渡さない場合はfileIdsフィールドを出力しない。
        /// </summary>
        public static string BuildNoteCreateBody(string token, string text, IReadOnlyList<string>? fileIds = null)
        {
            var body = new JObject
            {
                ["i"] = token,
                ["text"] = text,
                ["visibility"] = "public",
            };
            if (fileIds != null && fileIds.Count > 0)
            {
                body["fileIds"] = new JArray(fileIds);
            }

            return body.ToString(Formatting.None);
        }

        /// <summary>
        /// /api/i(現在地のユーザー情報取得)のリクエストJSONを組み立てる。
        /// </summary>
        public static string BuildMeBody(string token)
            => new JObject { ["i"] = token }.ToString(Formatting.None);
    }

    /// <summary>
    /// MiAuthチェック応答から取り出した値。
    /// </summary>
    public class MisskeyMiAuthResult
    {
        public MisskeyMiAuthResult(string token, string username, string name)
        {
            Token = token;
            Username = username;
            Name = name;
        }

        public string Token { get; }
        public string Username { get; }
        public string Name { get; }
    }
}