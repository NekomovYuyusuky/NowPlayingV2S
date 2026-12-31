using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using MahApps.Metro.Controls;
using MahApps.Metro.Controls.Dialogs;

namespace NowPlayingV2.UI
{
    public partial class VersionInfoUI : UserControl
    {
        public VersionInfoUI()
        {
            InitializeComponent();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            //4桁のAssemblyVersion(例: 2.1.0.0)ではなく3桁(例: 2.1.0)で表示する
            var asmVersion = asm.GetName().Version;
            var ver = asmVersion == null
                ? "unknown version"
                : $"{asmVersion.Major}.{asmVersion.Minor}.{asmVersion.Build}";
            var buildDate = asm.GetCustomAttribute<BuildDateAttribute>()!.DateTime.ToString("R");
            VersionLabel.Content = $"Version: {ver}\nBuildDate: {buildDate}";
        }

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            var processStartInfo = new ProcessStartInfo(e.Uri.AbsoluteUri)
            {
                UseShellExecute = true,
                Verb = "open"
            };
            Process.Start(processStartInfo);
        }
    }
}