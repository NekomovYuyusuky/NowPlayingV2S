# NowPlayingV2 (fork) 開発メモ

tumugin/NowPlayingV2 のフォーク。Spotifyからも曲情報を拾えるようにした。
取得方式は本体組み込み（追加の常駐プロセスなし）、SMTC + Web API 両対応（2026-12-30決定・実装）。
開発はメイン機WSL ~/coding/NowPlayingV2（opencodeからも触る）。作業ブランチはタスクごとに切る（current: master）。

## ビルド

- 公式 .NET SDK 10.0.405 が ~/.dotnet にある（Ubuntu版dotnetはWindowsDesktop SDKが無く使えない）
- 本体: ~/.dotnet/dotnet build NowPlayingV2S/NowPlayingV2S.csproj -p:EnableWindowsTargeting=true
- テスト: ~/.dotnet/dotnet test NowPlayingV2UTest/NowPlayingV2UTest.csproj --filter "Category!=PluginTest"
  （PluginTestは実プラグインからのパイプ送信を待つ手動テスト）
- 発行: ~/.dotnet/dotnet publish NowPlayingV2S/NowPlayingV2S.csproj -c Release -r win-x64 --self-contained true -p:EnableWindowsTargeting=true
- 実行・実機確認はWindows側。WSLではビルドと単体テストまで

## CI

- GitHub Actions（.github/workflows/build.yml）が master への push・pull_request・手動実行（workflow_dispatch）で動く
- release.yml は v タグの push で動く。本体+プラグインをビルドし GitHub Release に
  NowPlayingV2S-win-x64.zip と foo_nowplayingv2.dll をアップロードする（permissions: contents: write が必要）
- ステップ: テスト（PluginTest除外）→ 本体 publish（win-x64自己完結）→ プラグイン MSBuild → artifact アップロード
- artifact名 NowPlayingV2S に publish/app と publish/plugin/foo_nowplayingv2.dll が入る
- プラグインは Win32・v143・WindowsTargetPlatformVersion=10.0 でビルドする（x64は不可。SDK側プロジェクトが
  Win32構成のみでshared.libもx86、foobar2000は32ビットアプリのためプラグインもWin32必須）
- MSBuild失敗時は msbuild.log の error 行を ::error:: アノテーションとして出力する。
  ジョブページ（未認証でも閲覧可）からエラーを特定できる。ログ本体は認証が必要

## 構造

- 本体 NowPlayingV2S (WPF, net10.0-windows10.0.19041.0。exe名は AssemblyName=NowPlayingV2S。
  名前空間は旧来どおり NowPlayingV2) + NowPlayingCore (netstandard2.1、Linuxでテスト可能に維持)
- プレイヤー側プラグインは曲情報JSONを名前付きパイプ NowPlayingV2SPIPE へ送る
  キー: title / albumartist / artist / trackcount / album / albumart(base64) / composer / year / group
- 受信は NowPlayingCore/NowPlaying/PipeListener.cs、投稿は AutoTweet.cs（Mastodon/Misskey）
- 本体内ソースは PipeListener.EmitSongInfo() で同じ経路へ発行する
- Misskey対応: NowPlayingCore/Core/MisskeyAccount.cs（MastodonAccountと同型、HttpClient直書き。
  MiAuth認可・トークンは config.json に平文保存。MaxTweetLength 3000、公開範囲 public 固定）
  リクエスト組み立ての純粋関数は MisskeyApi.cs（MiAuth URL、notes/create ボディ、単体テストあり）、
  HTTP通信は MisskeyClient.cs（MiAuthチェック、ドライブアップロード込み）。
  本体の認可UIは NowPlayingV2S/UI/MisskeyAuthWindow.xaml（ホスト入力 -> ブラウザで認可 -> 完了ボタンでcheck -> 追加）
- 設定は NowPlayingCore/Core/ConfigBase.cs、起動処理は NowPlayingV2S/App.xaml.cs
  設定ファイルは実行ファイル直下の config.json（既存形式と互換維持。
  旧版のTwitterアカウント情報は ConfigStore.LoadConfig() で読み込み時に除外する）

## Spotify実装

- NowPlayingCore/Spotify/: SpotifyTrackMapper（Web API JSON→SongInfo、純粋関数）、
  SpotifyArbitrator（SMTC優先・Web API補完・重複排除、純粋ロジック、単体テストあり）
- NowPlayingV2/Spotify/: SmtcSpotifySource（Windows.Media.Control、Spotifyセッション購読+30秒heartbeat）、
  SpotifyWebApiSource（currently-playingポーリング、PKCE認可、loopback http://127.0.0.1:53682/callback、
  リフレッシュトークンは spotify-token.bin にDPAPI暗号化保存、平文・ログ出力禁止）、
  SpotifyCoordinator（調停・ジャケットDL・EmitSongInfo、設定変更は再起動なしで反映）
- 既定: SMTC有効、Web API無効（Client ID設定後に有効化+認可）
- 調停: SMTC再生中はWeb API抑制。同じ曲は連続発行しない。A-B-Aの60秒以内の戻りも抑制

## 注意

- 上流は2019-11-13で停止。2026-12-30に .NET 10 へ移植済み
  （MahApps.Metro 2.4.11、Hardcodet.NotifyIcon.Wpf 2.0.1、Newtonsoft.Json 13.0.4 等。
  Mastonet 1.8.0 は据え置き。CoreTweet はTwitter連携削除時に除去済み）
- MahApps 2.xで辞書パスとブラシキーが変わったため、DefaultStyle.xamlに1.xキー互換エイリアスあり。
  vivid_rabbitテーマは旧キーを自前定義している
- 2027-01にTwitter連携・iTunesプラグイン・MusicBeeプラグイン・アップデーターを削除し、
  アプリ名称をなうぷれV2S、パイプ名を NowPlayingV2SPIPE に変更した（prune-unused-features）。
  foo_nowplayingv2（C++、Qt非依存）はパイプ名同期済み。Qtの代わりにWin32の名前付きパイプと
  手書きJSON・自前base64エンコーダ（util.h、SDK非依存の純粋関数なのでg++で単体テスト可能）を使う。
  SDKは git submodule update --init foo_nowplayingv2/SDK で取得。ローカルビルドはWindows+VSが必要（CIは自動ビルド）。
  プラグインのvcxprojからATLHelpersのProjectReferenceを除去済み（ATL未使用。SDK側がwtl NuGet残骸を
  参照しておりNuGet restore無しの環境でビルドが失敗するため）。
  WSLではmingw-w64-g++でSDKコピーへのパッチ（MSVC固有条件の除去）を当ててsyntax checkまで可能
- Mastodon投稿は要実機確認
- Misskey投稿は実サーバー未検証（テストアカウントがないため。リクエスト形式はMisskey API仕様に準拠）
- config.json と spotify-token.bin はトークンを含むためコミット禁止（.gitignore済み）

## 作業の進め方 (opencode / Qwen4)

- 作業前に一度Planモードで相談し、計画の承認を得てから着手する
- Buildモードで即作業してよいのは、文言変更など「どこをいじるか」が確定している変更のみ
- 設計判断を含む作業は、計画提示 -> レビュー -> 実装 の順を守る
