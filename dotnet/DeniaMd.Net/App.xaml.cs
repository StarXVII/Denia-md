using System;
using System.IO;
using System.Text;
using System.Windows;
using DeniaMd.Core;
using DeniaMd.Platform;

namespace DeniaMd.Net
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            var storage = new StoragePaths(RuntimePlatformInfo.Instance);
            Services.RegisterStorage(storage);
            Directory.CreateDirectory(storage.ConfigDir);
            SecureLog.Initialize(storage.LogsDir, LogLevel.Info, echoToConsole: true);
            FilePickerFactory.Register(new WindowsFilePicker());
            SecureLog.Info("===== Denia-md .NET 1.0.0 启动 =====");

            DispatcherUnhandledException += (_, args) =>
            {
                SecureLog.Error("[App] 未处理异常", args.Exception);
                args.Handled = true;
            };

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }
    }
}
