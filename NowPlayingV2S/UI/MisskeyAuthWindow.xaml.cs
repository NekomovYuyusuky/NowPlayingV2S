using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MahApps.Metro.Controls;
using MahApps.Metro.Controls.Dialogs;
using NowPlayingCore.Core;
using NowPlayingV2.Core;

namespace NowPlayingV2.UI
{
    /// <summary>
    /// MisskeyAuthWindow.xaml の相互作用ロジック
    /// MiAuth認可の流れ: ホスト入力 -> ブラウザで認可 -> 完了ボタンでcheck -> アカウント追加
    /// </summary>
    public partial class MisskeyAuthWindow : MetroWindow
    {
        private string host = "";
        private string session = "";

        public MisskeyAuthWindow()
        {
            InitializeComponent();
        }

        private async void OnStartAuthClick(object sender, RoutedEventArgs e)
        {
            host = HostNameTextBox.Text.Trim();
            if (host.Length == 0)
            {
                await this.ShowMessageAsync("エラー", "インスタンスホストを入力してください。");
                return;
            }

            //MiAuthはアプリ登録が不要なので、UUIDのセッションIDを生成して認可ページを開く
            session = Guid.NewGuid().ToString();
            var url = MisskeyApi.BuildMiAuthUrl(host, session);
            try
            {
                await Task.Run(() =>
                {
                    var processStartInfo = new ProcessStartInfo(url)
                    {
                        UseShellExecute = true,
                        Verb = "open"
                    };
                    System.Diagnostics.Process.Start(processStartInfo);
                });
                WindowTab.SelectedIndex = 1;
            }
            catch (Exception ex)
            {
                await this.ShowMessageAsync("エラー",
                    $"ブラウザを開くことが出来ませんでした。\n\n{ex}");
            }
        }

        private async void OnCompleteAuthClick(object sender, RoutedEventArgs e)
        {
            var progdiag = await this.ShowProgressAsync("認証中", "認可の結果を確認しています。しばらくお待ちください。");
            try
            {
                var result = await MisskeyClient.CheckMiAuthAsync(host, session);
                var account = new MisskeyAccount(host, result.Token);
                await account.UpdateCache();
                ConfigStore.StaticConfig.accountList.Add(account);
                await progdiag.CloseAsync();
                this.Close();
            }
            catch (Exception ex)
            {
                await this.ShowMessageAsync("エラー",
                    $"認証に失敗しました。ブラウザで権限を許可したか確認してください。\n\n{ex}");
                await progdiag.CloseAsync();
            }
        }
    }
}