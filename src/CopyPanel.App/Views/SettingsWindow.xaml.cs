using System.Diagnostics;
using System.IO;
using System.Windows;
using CopyPanel.Core.Infrastructure;
using CopyPanel.Core.Models;
using Microsoft.Win32;

namespace CopyPanel.App.Views;

public partial class SettingsWindow : Window
{
    public AppSettings Result { get; }

    public SettingsWindow(AppSettings current, IReadOnlyList<string> printers)
    {
        InitializeComponent();
        Result = current;
        HotFolder.Text = current.HotFolder;
        AutoAdd.IsChecked = current.AutoAddToJob;
        DeleteAfter.IsChecked = current.DeleteAfterPrint;
        Printer.ItemsSource = printers;
        Printer.SelectedItem = printers.FirstOrDefault(p => p == current.PrinterName) ?? printers.FirstOrDefault();
        Ip.Text = current.MachineIp;
        Paper.ItemsSource = PaperSize.All;
        Paper.SelectedItem = PaperSize.FromKey(current.DefaultPaper);
        Dpi.ItemsSource = new[] { 200, 300, 400, 600 };
        Dpi.SelectedItem = new[] { 200, 300, 400, 600 }.OrderBy(d => Math.Abs(d - current.RenderDpi)).First();
    }

    void BrowseHot_Click(object sender, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Folder hasil scan", InitialDirectory = Directory.Exists(HotFolder.Text) ? HotFolder.Text : "" };
        if (d.ShowDialog(this) == true) HotFolder.Text = d.FolderName;
    }

    void Share_Click(object sender, RoutedEventArgs e)
    {
        var folder = HotFolder.Text.Trim();
        if (folder.Length == 0) return;
        var name = new DirectoryInfo(folder).Name;
        var user = $"{Environment.UserDomainName}\\{Environment.UserName}";
        if (MessageBox.Show(this,
                $"Folder \"{folder}\" akan dibagikan di jaringan dengan nama \\\\{Environment.MachineName}\\{name}.\n\n" +
                $"Hanya akun Windows \"{user}\" yang boleh menulis ke folder ini (mesin Canon login memakai akun tersebut).\n\nLanjutkan? Windows akan meminta izin Administrator.",
                "Bagikan folder", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            Directory.CreateDirectory(folder);
            string ps = $"if (Get-SmbShare -Name '{name}' -ErrorAction SilentlyContinue) {{ Write-Host 'Sudah dibagikan.' }} " +
                        $"else {{ New-SmbShare -Name '{name}' -Path '{folder}' -ChangeAccess '{user}' | Out-Null; Write-Host 'Berhasil dibagikan.' }}; Start-Sleep 3";
            var p = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{ps}\"") { UseShellExecute = true, Verb = "runas" });
            p?.WaitForExit(30000);
            MessageBox.Show(this, p?.ExitCode == 0
                ? $"Selesai. Alamat untuk mesin:\n\\\\{Environment.MachineName}\\{name}"
                : "Pembagian folder belum berhasil. Coba lagi atau bagikan manual (klik kanan folder → Properties → Sharing).", "Bagikan folder");
        }
        catch (System.ComponentModel.Win32Exception) { /* pengguna menolak izin Administrator */ }
        catch (Exception ex) { Log.Error("Bagikan folder", ex); MessageBox.Show(this, ex.Message, "Bagikan folder"); }
    }

    void Save_Click(object sender, RoutedEventArgs e)
    {
        var folder = HotFolder.Text.Trim();
        if (folder.Length == 0 || folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            MessageBox.Show(this, "Folder hasil scan belum benar.", "Pengaturan", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Result.HotFolder = folder;
        Result.AutoAddToJob = AutoAdd.IsChecked == true;
        Result.DeleteAfterPrint = DeleteAfter.IsChecked == true;
        Result.PrinterName = Printer.SelectedItem as string ?? Result.PrinterName;
        Result.MachineIp = Ip.Text.Trim();
        Result.DefaultPaper = (Paper.SelectedItem as PaperSize)?.Key ?? "A4";
        Result.RenderDpi = Dpi.SelectedItem is int d ? d : 300;
        DialogResult = true;
    }
}
