using System.Windows;
using System.Windows.Threading;
using CopyPanel.App.Services;
using CopyPanel.App.ViewModels;
using CopyPanel.App.Views;
using CopyPanel.Core.Infrastructure;
using CopyPanel.Core.Input;
using CopyPanel.Core.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CopyPanel.App;

public partial class App : Application
{
    IHost? _host;
    Mutex? _single;
    DateTime _lastErrorShown;

    protected override async void OnStartup(StartupEventArgs e)
    {
        // Penangkap error global: aplikasi tidak ditutup paksa, error dicatat ke log.
        DispatcherUnhandledException += OnUiException;
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("Task tidak teramati", a.Exception); a.SetObserved(); };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log.Error("Fatal", a.ExceptionObject as Exception);

        base.OnStartup(e);

        if (e.Args.Length >= 2 && e.Args[0] == "--selftest")
        {
            int code = await SelfTest.RunAsync(e.Args[1]);
            Shutdown(code);
            return;
        }

        _single = new Mutex(true, @"Local\CopyPanelGriya.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show("Copy Panel sudah terbuka. Lihat di taskbar.", "Copy Panel", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        try
        {
            _host = BuildHost();
            var vm = _host.Services.GetRequiredService<MainViewModel>();
            var window = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = window;
            window.Show();
            vm.Start();
            var files = e.Args.Where(System.IO.File.Exists).ToList();
            if (files.Count > 0) await vm.ImportFilesAsync(files);
            Log.Info("Aplikasi dibuka");
        }
        catch (Exception ex)
        {
            Log.Error("Gagal membuka aplikasi", ex);
            MessageBox.Show("Copy Panel gagal dibuka:\n" + ex.Message + "\n\nLog: " + AppPaths.Logs, "Copy Panel", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    public static IHost BuildHost()
    {
        var b = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        b.Services.AddSingleton<SettingsStore>();
        b.Services.AddSingleton<IDocumentSourceFactory, PdfDocumentSourceFactory>();
        b.Services.AddSingleton<IDocumentSourceFactory, ImageDocumentSourceFactory>();
        b.Services.AddSingleton(sp => new DocumentImporter(sp.GetServices<IDocumentSourceFactory>(), AppPaths.Cache));
        b.Services.AddSingleton(_ => new HotFolderWatcher());
        b.Services.AddSingleton<PrintService>();
        b.Services.AddSingleton<IDialogService, DialogService>();
        b.Services.AddSingleton<MainViewModel>();
        b.Services.AddSingleton<MainWindow>();
        return b.Build();
    }

    void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Error tampilan", e.Exception);
        e.Handled = true; // jangan tutup aplikasi
        if ((DateTime.Now - _lastErrorShown).TotalSeconds < 3) return; // cegah banjir pesan
        _lastErrorShown = DateTime.Now;
        MessageBox.Show("Terjadi kesalahan, tetapi aplikasi tetap berjalan:\n\n" + e.Exception.Message +
                        "\n\nDetail tersimpan di log: " + AppPaths.Logs, "Copy Panel", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (_host != null)
            {
                var vm = _host.Services.GetRequiredService<MainViewModel>();
                vm.SaveSession();
                vm.Dispose();
                _host.Dispose();
            }
            Log.Info("Aplikasi ditutup");
        }
        catch (Exception ex) { Log.Error("Saat menutup", ex); }
        finally
        {
            try { _single?.ReleaseMutex(); } catch { }
            _single?.Dispose();
        }
        base.OnExit(e);
    }
}
