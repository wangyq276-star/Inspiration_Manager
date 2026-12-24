using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace InspirationManager;

public partial class App : Application
{
    private Mutex? _instanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try { _instanceMutex = new Mutex(false, "InspirationManager_SingleInstance_Mutex"); } catch { }
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show($"发生未处理的错误：\n{args.Exception.Message}", "灵感管理", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
    }
}
