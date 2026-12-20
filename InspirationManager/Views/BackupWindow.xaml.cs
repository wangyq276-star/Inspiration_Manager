using System.Windows;
using System.Windows.Controls;
using InspirationManager.Services;

namespace InspirationManager.Views;

public partial class BackupWindow : Window
{
    private readonly Store _store;

    public BackupWindow(Store store)
    {
        InitializeComponent();
        _store = store;
        Refresh();
    }

    private void Refresh()
    {
        var list = _store.ListBackups();
        BackupList.ItemsSource = list;
        EmptyText.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnRestore_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not string name) return;
        if (MessageBox.Show($"确定用 {name} 的备份覆盖当前数据吗？\n当前数据会另存一份 before-restore 快照，选错还能找回。",
                "灵感管理", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        try
        {
            _store.RestoreBackup(name);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"恢复失败：{ex.Message}", "灵感管理", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        MessageBox.Show("已从备份恢复。", "灵感管理", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }
}
