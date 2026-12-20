using System.Windows;
using System.Windows.Threading;

namespace InspirationManager;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show($"发生未处理的错误：\n{e.Exception.Message}", "灵感管理",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
