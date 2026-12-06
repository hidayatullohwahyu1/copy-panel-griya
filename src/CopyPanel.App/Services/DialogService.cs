using System.Windows;
using CopyPanel.App.Views;
using CopyPanel.Core.Infrastructure;
using Microsoft.Win32;

namespace CopyPanel.App.Services;

public interface IDialogService
{
    bool Confirm(string message, string title);
    void Info(string message, string title);
    void Error(string message, string title);
    string[] PickFiles();
    AppSettings? EditSettings(AppSettings current, IReadOnlyList<string> printers);
}

public sealed class DialogService : IDialogService
{
    static Window? Owner => Application.Current?.MainWindow is { IsVisible: true } w ? w : null;

    public bool Confirm(string message, string title) =>
        Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    public void Info(string message, string title) => Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);
    public void Error(string message, string title) => Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);

    static MessageBoxResult Show(string m, string t, MessageBoxButton b, MessageBoxImage i) =>
        Owner != null ? MessageBox.Show(Owner, m, t, b, i) : MessageBox.Show(m, t, b, i);

    public string[] PickFiles()
    {
        var d = new OpenFileDialog
        {
            Title = "Buka file untuk dicetak",
            Filter = "PDF & gambar|*.pdf;*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.bmp|Semua file|*.*",
            Multiselect = true,
        };
        return d.ShowDialog(Owner) == true ? d.FileNames : Array.Empty<string>();
    }

    public AppSettings? EditSettings(AppSettings current, IReadOnlyList<string> printers)
    {
        var w = new SettingsWindow(current, printers) { Owner = Owner };
        return w.ShowDialog() == true ? w.Result : null;
    }
}
