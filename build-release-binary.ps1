# foobar2000用のネイティブなプラグインをビルドする(vcpkg必須)
msbuild ./foo_nowplayingv2/foo_nowplayingv2/foo_nowplayingv2.vcxproj /p:Platform=Win32 /p:Configuration=Release

# .NET Core 3.0なやつをビルドする
dotnet publish ./NowPlayingV2S/NowPlayingV2S.csproj -c Release -o ./NowPlayingV2S/bin/release-portable/
dotnet publish ./NowPlayingV2S/NowPlayingV2S.csproj --self-contained --runtime win-x64 -c Release -o ./NowPlayingV2S/bin/release-contained/

# プラグインとかのファイルを展開する


cp ./foo_nowplayingv2/foo_nowplayingv2/Release/foo_nowplayingv2.dll ./NowPlayingV2S/bin/release-portable/
cp ./foo_nowplayingv2/foo_nowplayingv2/Release/foo_nowplayingv2.dll ./NowPlayingV2S/bin/release-contained/

# 不要な物を消す
rm ./NowPlayingV2S/bin/release-portable/*.pdb
rm ./NowPlayingV2S/bin/release-contained/*.pdb

# リリース用のファイルを作成する
Compress-Archive -Force -Path ./NowPlayingV2S/bin/release-portable/* -DestinationPath ./NowPlayingV2S/bin/release-portable.zip
Compress-Archive -Force -Path ./NowPlayingV2S/bin/release-contained/* -DestinationPath ./NowPlayingV2S/bin/release-contained.zip
