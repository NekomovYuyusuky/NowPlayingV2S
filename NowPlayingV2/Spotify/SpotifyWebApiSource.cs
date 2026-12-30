using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NowPlayingCore.NowPlaying;
using NowPlayingCore.Spotify;

namespace NowPlayingV2.Spotify
{
    /// <summary>
    /// Polls Spotify Web API GET /v1/me/player/currently-playing.
    /// Auth is Authorization Code + PKCE with a loopback redirect; the
    /// refresh token is stored DPAPI-encrypted (CurrentUser), never plaintext.
    /// </summary>
    public class SpotifyWebApiSource : IDisposable
    {
        public const string RedirectUri = "http://127.0.0.1:53682/callback";
        private const string Scope = "user-read-currently-playing";
        private const string AuthorizeEndpoint = "https://accounts.spotify.com/authorize";
        private const string TokenEndpoint = "https://accounts.spotify.com/api/token";
        private const string CurrentlyPlayingEndpoint = "https://api.spotify.com/v1/me/player/currently-playing";

        /// <summary>(song, isPlaying, albumArtUrl). song is null when nothing plays.</summary>
        public event Action<SongInfo?, bool, string?>? Candidate;
        public event Action<string>? StatusChanged;

        private static readonly HttpClient Http = CreateHttpClient();

        private CancellationTokenSource? pollCts;
        private Task? pollTask;
        private string? accessToken;
        private DateTimeOffset accessTokenExpiresAt;
        private string? lastOfferedState;

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("NowPlayingV2/1.6");
            return client;
        }

        private static string TokenFilePath =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "spotify-token.bin");

        public bool IsRunning => pollTask != null && !pollTask.IsCompleted;

        public void Start(Func<string> clientIdProvider, Func<int> pollIntervalSecondProvider)
        {
            if (IsRunning) return;
            pollCts = new CancellationTokenSource();
            var token = pollCts.Token;
            pollTask = Task.Run(() => PollLoopAsync(clientIdProvider, pollIntervalSecondProvider, token), token);
        }

        public void Stop()
        {
            pollCts?.Cancel();
            pollCts = null;
            pollTask = null;
            lastOfferedState = null;
        }

        public void Dispose() => Stop();

        // ---------- Authorization (PKCE) ----------

        /// <summary>
        /// Runs the browser consent flow and stores the refresh token.
        /// Throws with a user-readable message on failure.
        /// </summary>
        public async Task AuthorizeAsync(string clientId)
        {
            if (string.IsNullOrWhiteSpace(clientId))
                throw new InvalidOperationException("Spotify Client IDが未設定です。基本設定で入力してください。");

            var verifier = Base64Url(RandomBytes(48));
            var challenge = Base64Url(Sha256(Encoding.ASCII.GetBytes(verifier)));
            var state = Guid.NewGuid().ToString("N");

            var authorizeUrl = AuthorizeEndpoint +
                "?client_id=" + Uri.EscapeDataString(clientId.Trim()) +
                "&response_type=code" +
                "&redirect_uri=" + Uri.EscapeDataString(RedirectUri) +
                "&scope=" + Uri.EscapeDataString(Scope) +
                "&state=" + state +
                "&code_challenge_method=S256" +
                "&code_challenge=" + challenge;

            using var listener = new HttpListener();
            listener.Prefixes.Add(RedirectUri + "/");
            try
            {
                listener.Start();
            }
            catch (HttpListenerException ex)
            {
                throw new InvalidOperationException(
                    $"認可用のローカル受信口({RedirectUri})を開けませんでした: {ex.Message}", ex);
            }

            StatusChanged?.Invoke("ブラウザでSpotify認可を行ってください…");
            Process.Start(new ProcessStartInfo(authorizeUrl) { UseShellExecute = true });

            HttpListenerContext context;
            try
            {
                var getContext = listener.GetContextAsync();
                var timeout = Task.Delay(TimeSpan.FromMinutes(5));
                if (await Task.WhenAny(getContext, timeout) != getContext)
                    throw new TimeoutException("Spotify認可がタイムアウトしました(5分)。もう一度お試しください。");
                context = await getContext;
            }
            catch
            {
                try { listener.Stop(); } catch { /* already stopped */ }
                throw;
            }

            var query = context.Request.QueryString;
            var error = query["error"];
            var code = query["code"];
            var returnedState = query["state"];

            var ok = string.IsNullOrEmpty(error) && !string.IsNullOrEmpty(code) && returnedState == state;
            var html = ok
                ? "<html><body><h2>Spotify認可が完了しました</h2><p>このタブを閉じてNowPlayingV2に戻ってください。</p></body></html>"
                : "<html><body><h2>Spotify認可に失敗しました</h2><p>このタブを閉じてNowPlayingV2で詳細を確認してください。</p></body></html>";
            var body = Encoding.UTF8.GetBytes(html);
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.ContentLength64 = body.Length;
            await context.Response.OutputStream.WriteAsync(body, 0, body.Length);
            context.Response.Close();
            // Stop only after the response is written: stopping the listener
            // first disposes the bound handle and the write fails with
            // ObjectDisposedException (ThreadPoolBoundHandle).
            try { listener.Stop(); } catch { /* already stopped */ }

            if (!string.IsNullOrEmpty(error))
                throw new InvalidOperationException($"Spotify認可が拒否されました: {error}");
            if (returnedState != state)
                throw new InvalidOperationException("Spotify認可のstateが一致しません。もう一度お試しください。");
            if (string.IsNullOrEmpty(code))
                throw new InvalidOperationException("Spotify認可コードを受け取れませんでした。");

            var tokenJson = await PostTokenAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code!,
                ["redirect_uri"] = RedirectUri,
                ["client_id"] = clientId.Trim(),
                ["code_verifier"] = verifier
            });
            ApplyTokenResponse(tokenJson, clientId.Trim());
            StatusChanged?.Invoke("Spotify認可が完了しました");
        }

        // ---------- Polling ----------

        private async Task PollLoopAsync(Func<string> clientIdProvider,
            Func<int> pollIntervalSecondProvider, CancellationToken cancellation)
        {
            var consecutiveFailures = 0;
            while (!cancellation.IsCancellationRequested)
            {
                var delay = TimeSpan.FromSeconds(Math.Max(2, pollIntervalSecondProvider()));
                try
                {
                    var clientId = (clientIdProvider() ?? "").Trim();
                    if (string.IsNullOrEmpty(clientId))
                    {
                        StatusChanged?.Invoke("Spotify Web API: Client ID未設定");
                        delay = TimeSpan.FromSeconds(30);
                    }
                    else if (!await EnsureAccessTokenAsync(clientId, cancellation))
                    {
                        // Status already reported; wait longer to avoid a retry storm.
                        delay = TimeSpan.FromSeconds(60);
                    }
                    else
                    {
                        delay = await PollOnceAsync(clientId, delay, cancellation);
                        consecutiveFailures = 0;
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    consecutiveFailures++;
                    StatusChanged?.Invoke($"Spotify Web APIエラー: {ex.Message}");
                    var backoff = Math.Min(300, 30 * (1 << Math.Min(3, consecutiveFailures - 1)));
                    delay = TimeSpan.FromSeconds(backoff);
                }

                try
                {
                    await Task.Delay(delay, cancellation);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <returns>Delay before the next poll.</returns>
        private async Task<TimeSpan> PollOnceAsync(string clientId, TimeSpan normalDelay,
            CancellationToken cancellation)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, CurrentlyPlayingEndpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await Http.SendAsync(request, cancellation);

            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                Offer(null, false, null, "none");
                StatusChanged?.Invoke("Spotify Web API: 再生なし");
                return normalDelay;
            }
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                // Force a refresh on the next loop; do not hammer the API.
                accessToken = null;
                accessTokenExpiresAt = default;
                StatusChanged?.Invoke("Spotify Web API: トークン更新中…");
                return TimeSpan.FromSeconds(2);
            }
            if (response.StatusCode == (HttpStatusCode)429)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(30);
                StatusChanged?.Invoke($"Spotify Web API: レート制限のため{retryAfter.TotalSeconds:0}秒待機");
                return retryAfter;
            }
            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                StatusChanged?.Invoke(
                    "Spotify Web API: 403 (開発者アプリのUser Management登録とPremiumを確認してください)");
                return TimeSpan.FromMinutes(5);
            }
            if (!response.IsSuccessStatusCode)
            {
                StatusChanged?.Invoke($"Spotify Web API: HTTP {(int)response.StatusCode}");
                return TimeSpan.FromSeconds(60);
            }

            var json = await response.Content.ReadAsStringAsync(cancellation);
            var nowPlaying = SpotifyTrackMapper.ParseCurrentlyPlaying(json);
            if (nowPlaying == null)
            {
                Offer(null, false, null, "none");
                StatusChanged?.Invoke("Spotify Web API: 再生なし");
                return normalDelay;
            }

            var stateKey = nowPlaying.TrackId + "|" + nowPlaying.IsPlaying;
            Offer(nowPlaying.Song, nowPlaying.IsPlaying, nowPlaying.AlbumArtUrl, stateKey);
            StatusChanged?.Invoke(nowPlaying.IsPlaying
                ? $"Spotify Web API: {nowPlaying.Song.Title} - {nowPlaying.Song.Artist}"
                : "Spotify Web API: 一時停止中");
            return normalDelay;
        }

        private void Offer(SongInfo? song, bool isPlaying, string? albumArtUrl, string stateKey)
        {
            // Only offer on change; the arbitrator also dedupes.
            if (stateKey == lastOfferedState) return;
            lastOfferedState = stateKey;
            Candidate?.Invoke(song, isPlaying, albumArtUrl);
        }

        // ---------- Token handling ----------

        private async Task<bool> EnsureAccessTokenAsync(string clientId, CancellationToken cancellation)
        {
            if (!string.IsNullOrEmpty(accessToken) &&
                DateTimeOffset.UtcNow < accessTokenExpiresAt - TimeSpan.FromSeconds(30))
            {
                return true;
            }

            var stored = LoadStoredToken();
            if (stored == null || stored.Value.ClientId != clientId)
            {
                StatusChanged?.Invoke("Spotify Web API: 未認可 (基本設定の「Spotify認可」を行ってください)");
                return false;
            }

            try
            {
                var tokenJson = await PostTokenAsync(new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["refresh_token"] = stored.Value.RefreshToken,
                    ["client_id"] = clientId
                }, cancellation);
                ApplyTokenResponse(tokenJson, clientId);
                return true;
            }
            catch (SpotifyTokenException ex) when (ex.Error == "invalid_grant")
            {
                StatusChanged?.Invoke("Spotify Web API: 認可が失効しています。再度「Spotify認可」を行ってください");
                return false;
            }
        }

        private void ApplyTokenResponse(JObject tokenJson, string clientId)
        {
            accessToken = (string?)tokenJson["access_token"];
            var expiresIn = (int?)tokenJson["expires_in"] ?? 3600;
            accessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(expiresIn);
            var refreshToken = (string?)tokenJson["refresh_token"];
            if (!string.IsNullOrEmpty(refreshToken))
            {
                SaveStoredToken(refreshToken!, clientId);
            }
        }

        private async Task<JObject> PostTokenAsync(Dictionary<string, string> form,
            CancellationToken cancellation = default)
        {
            using var content = new FormUrlEncodedContent(form);
            using var response = await Http.PostAsync(TokenEndpoint, content, cancellation);
            var json = await response.Content.ReadAsStringAsync(cancellation);
            JObject parsed;
            try
            {
                parsed = JObject.Parse(json);
            }
            catch
            {
                throw new SpotifyTokenException($"トークン応答を解釈できません (HTTP {(int)response.StatusCode})");
            }
            if (!response.IsSuccessStatusCode)
            {
                var error = (string?)parsed["error"] ?? $"HTTP {(int)response.StatusCode}";
                throw new SpotifyTokenException(error);
            }
            return parsed;
        }

        private class SpotifyTokenException : Exception
        {
            public string Error { get; }
            public SpotifyTokenException(string error) : base(error) => Error = error;
        }

        // Refresh token is DPAPI-encrypted at rest; never written or logged in plaintext.
        private static void SaveStoredToken(string refreshToken, string clientId)
        {
            var payload = JsonConvert.SerializeObject(new { refreshToken, clientId });
            var encrypted = ProtectedData.Protect(
                Encoding.UTF8.GetBytes(payload), null, DataProtectionScope.CurrentUser);
            var tmp = TokenFilePath + ".tmp";
            File.WriteAllBytes(tmp, encrypted);
            File.Move(tmp, TokenFilePath, overwrite: true);
        }

        private static (string RefreshToken, string ClientId)? LoadStoredToken()
        {
            try
            {
                if (!File.Exists(TokenFilePath)) return null;
                var decrypted = ProtectedData.Unprotect(
                    File.ReadAllBytes(TokenFilePath), null, DataProtectionScope.CurrentUser);
                var obj = JObject.Parse(Encoding.UTF8.GetString(decrypted));
                var refreshToken = (string?)obj["refreshToken"];
                var clientId = (string?)obj["clientId"];
                if (string.IsNullOrEmpty(refreshToken) || string.IsNullOrEmpty(clientId)) return null;
                return (refreshToken!, clientId!);
            }
            catch
            {
                return null;
            }
        }

        // ---------- PKCE helpers ----------

        private static byte[] RandomBytes(int count)
        {
            var bytes = new byte[count];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(bytes);
            return bytes;
        }

        private static byte[] Sha256(byte[] data)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(data);
        }

        private static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes)
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
