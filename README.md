[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![build](https://github.com/NekomovYuyusuky/NowPlayingV2S/actions/workflows/build.yml/badge.svg)](https://github.com/NekomovYuyusuky/NowPlayingV2S/actions/workflows/build.yml)

# NowPlayingV2S(なうぷれV2S)
NowPlayingV2のフォークです。
foobar2000とSpotifyで#NowPlayingするWindows向けアプリ(Mastodon/Misskey対応)

このプロジェクト: https://github.com/NekomovYuyusuky/NowPlayingV2S

上流(tumugin/NowPlayingV2)からの変更点:

- アプリ名称をなうぷれV2Sに変更
- Spotify対応を追加(後述)
- Misskey対応を追加(後述)
- Twitter連携、iTunes向けプラグイン、MusicBee向けプラグイン、アップデーターを削除
- foobar2000プラグイン(foo_nowplayingv2)からQt依存を削除(Win32 APIと標準C++のみでビルド可能)
- 名前付きパイプ名を NowPlayingTunesV2PIPE → NowPlayingV2SPIPE に変更(foobar2000プラグインも同名で接続するため、プラグインは再ビルドして入れ替えてください)

# ビルド方法
## NowPlayingV2.sln
なうぷれV2Sの本体(NowPlayingV2)、共通ライブラリ(NowPlayingCore)、単体テスト(NowPlayingV2UTest)が入っています。

## foo_nowplayingv2/foo_nowplayingv2.sln
Qtなどの外部ライブラリは不要です(名前付きパイプ送信とJSON/base64はWin32 APIと標準C++のみ)。
ビルドにはVisual Studio(MSVC v142)とfoobar2000 SDKが必要です。SDKはgit submoduleなので先に取得してください:

```
git submodule update --init foo_nowplayingv2/SDK
```


# Spotify対応(フォークでの追加)

本体に組み込み済みで、追加の常駐プロセスは不要です。取得方式は2つあり、両方有効にできます。

- **SMTC方式**(既定で有効): Windowsのメディアコントロール経由で、同じPCのSpotifyデスクトップアプリの再生を拾います。設定不要で即時に検知します。タイトル・アーティスト・アルバム・アルバムアーティスト・ジャケット画像が取れます(発売年・作曲者・再生回数は空)。
- **Web API方式**(既定で無効): Spotify Web APIの「現在再生中」をポーリングします(既定5秒間隔)。スマホなど別デバイスの再生も拾え、発売年も取れます。

両方有効な場合、デスクトップアプリで再生中はSMTCが優先され、Web API側は抑制されます。デスクトップで再生していない時だけWeb APIが拾います。同じ曲が二重に投稿されることはありません。

## Web API方式の準備

1. [Spotify開発者ダッシュボード](https://developer.spotify.com/dashboard)でアプリを作成します(Web APIにチェック)。開発者モードのアプリは、所有者がSpotify Premiumである必要があります。アプリ名は任意です(本家と区別できる名前が無難です。例: `NowPlayingV2S`、説明: `Personal fork of tumugin/NowPlayingV2 with Spotify playback detection for posting #NowPlaying.`)。
2. Redirect URIに次を**そのまま**登録します: `http://127.0.0.1:53682/callback`
3. アプリのUser Managementに、自分自身(名前とSpotifyアカウントのメールアドレス)を追加します。開発者モードでは最大5ユーザーまでです。
4. なうぷれV2Sの「基本設定」で発行されたClient IDを入力し、「Spotify Web APIで再生を拾う」を有効化して「Spotify認可」ボタンを押します。ブラウザで認可すると完了です。
5. リフレッシュトークンは実行ファイルと同じフォルダの `spotify-token.bin` に、Windows DPAPI(CurrentUser)で暗号化して保存されます。平文では保存されません。

認可で使うスコープは `user-read-currently-playing` のみです。

# Misskey対応(フォークでの追加)

Mastodonに加えてMisskeyインスタンスへ投稿できます。認可はMiAuthを使うため、インスタンス側でのアプリ登録は不要です。

## アカウントの追加

1. 「アカウント」タブの「アカウント追加(Misskey)」ボタン押し、認証するインスタンスのホストを入力します(例: `misskey.io`)。
2. 「次のステップに進む」を押すとブラウザでMiAuth認可ページが開きます。インスタンスにログインし、`write:notes` と `write:drive` 権限を許可します。
3. なうぷれV2Sに戻って「認証完了・アカウントを追加する」ボタンを押すと、トークンを受け取ってアカウントが追加されます。

受け取ったトークンは実行ファイルと同じフォルダの `config.json` に平文で保存されます(Mastodonアカウントと同じ扱い)。

## 注意

- **実サーバーへの投稿は未検証です**(テスト用アカウントがないため)。APIリクエストの形式はMisskey APIの仕様に従っていますが、投稿に失敗したらIssueに報告してください。
- 1投稿の最大文字数は3000文字固定です(Misskey既定。インスタンスによって異なる場合があります)。
- 投稿の公開範囲は "public" 固定です。Mastodon用の公開範囲設定はMisskeyアカウントには適用されません。
- アルバムアートを添付する場合、画像を先にドライブへアップロードし、返ったIDを投稿に添付します。

## ビルドと発行

本体は .NET 10 (net10.0-windows10.0.19041.0) です。WSL/Linuxからもビルド確認できます。

```
dotnet build NowPlayingV2/NowPlayingV2.csproj -p:EnableWindowsTargeting=true
dotnet test NowPlayingV2UTest/NowPlayingV2UTest.csproj --filter "Category!=PluginTest"
```

Windows向け自己完結型の発行:

```
dotnet publish NowPlayingV2/NowPlayingV2.csproj -c Release -r win-x64 --self-contained true -p:EnableWindowsTargeting=true
```

発行先は `NowPlayingV2/bin/Release/net10.0-windows10.0.19041.0/win-x64/publish/` です。
