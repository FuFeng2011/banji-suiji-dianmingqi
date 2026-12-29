using System;
using System.Windows;
using System.Windows.Threading;
using ClassRollCall.Services;
using ClassRollCall.Themes;

namespace ClassRollCall
{
    public partial class App : Application
    {
        public App()
        {
            DispatcherUnhandledException += OnDispatcherUnhandledException;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var store = new AppStore();
            ThemeManager.ApplySystemTheme();
            var window = new MainWindow(store);
            MainWindow = window;
            window.Show();
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            // ponytail: one last-resort Chinese notice; expected failures are handled at their source.
            e.Handled = true;
            MessageBox.Show("程序遇到了意外情况，刚才的操作没有完成。请重新打开本程序。\n\n名单保存在这台电脑上，不会上传。", "班级随机点名器", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(-1);
        }
    }
}
