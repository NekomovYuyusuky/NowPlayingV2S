using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NowPlayingCore.Core
{
    /// <summary>
    /// Misskey APIへのHTTP通信(ライブラリ使わずHttpClient直書き)。
    /// </summary>
    public static class MisskeyClient
    {
        private static readonly HttpClient SharedClient = new HttpClient();

        /// <summary>
        /// https://{host}/api/{endpoint} へJSON本体を送り、応答本文を返す。
        /// </summary>
        public static async Task<string> PostApiAsync(string host, string endpoint, string jsonBody)
        {
            var url = $"https://{host}/api/{endpoint}";
            using (var content = new StringContent(jsonBody, Encoding.UTF8, "application/json"))
            using (var response = await SharedClient.PostAsync(url, content).ConfigureAwait(false))
            {
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException(
                        $"Misskey API {endpoint}が失敗しました: {response.StatusCode} {body}");
                }

                return body;
            }
        }

        /// <summary>
        /// MiAuthチェックAPIを呼び出し、認可済みならトークンとユーザー情報を返す。
        /// 未認可または期限切れの場合は例外を投げる。
        /// </summary>
        public static async Task<MisskeyMiAuthResult> CheckMiAuthAsync(string host, string session)
        {
            var body = await PostApiAsync(host, $"miauth/{session}/check", "{}").ConfigureAwait(false);
            var json = JObject.Parse(body);
            var ok = json.Value<bool?>("ok") ?? false;
            if (!ok)
            {
                throw new Exception(
                    "MiAuthの認可が得られませんでした。ブラウザで権限を許可したか、セッションが有効期限内か確認してください。");
            }

            var token = json.Value<string>("token") ??
                        throw new Exception("MiAuthのチェック応答にトークが含まれていません。");
            var user = json["user"] as JObject;
            var username = user?.Value<string>("username") ?? "";
            var name = user?.Value<string>("name") ?? username;
            return new MisskeyMiAuthResult(token, username, name);
        }

        /// <summary>
        /// drive/files/create へmultipart/form-dataでファイルをアップロードし、
        /// 返ったドライブファイルのidを返す。
        /// </summary>
        public static async Task<string> UploadDriveFileAsync(string host, string token, byte[] data, string fileName)
        {
            var url = $"https://{host}/api/drive/files/create";
            using (var form = new MultipartFormDataContent())
            {
                form.Add(new StringContent(token), "i");
                var fileContent = new ByteArrayContent(data);
                fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("application/octet-stream");
                form.Add(fileContent, "file", fileName);
                form.Add(new StringContent(fileName), "name");
                using (var response = await SharedClient.PostAsync(url, form).ConfigureAwait(false))
                {
                    var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new HttpRequestException(
                            $"Misskey API drive/files/createが失敗しました: {response.StatusCode} {body}");
                    }

                    var id = JObject.Parse(body).Value<string>("id") ??
                             throw new Exception("drive/files/createの応答にidが含まれていません。");
                    return id;
                }
            }
        }
    }
}