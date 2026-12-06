using System.Text.Json;

namespace CopyPanel.Core.Infrastructure;

public sealed class AppSettings
{
    public string HotFolder { get; set; } = @"C:\ScanIn";
    public bool AutoAddToJob { get; set; } = true;
    public string PrinterName { get; set; } = "Canon iR-ADV 4235";
    public string MachineIp { get; set; } = "";
    public string DefaultPaper { get; set; } = "A4";
    /// <summary>Sumber kertas terakhir yang dipilih (AUTO, D1–D4, MP).</summary>
    public string DefaultSource { get; set; } = "AUTO";
    public int RenderDpi { get; set; } = 300;
    /// <summary>Hapus file scan asli di hot folder setelah job berhasil dikirim ke printer.</summary>
    public bool DeleteAfterPrint { get; set; }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();
}

public sealed class SettingsStore
{
    readonly string _path;
    public SettingsStore(string? path = null) => _path = path ?? AppPaths.SettingsFile;

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path));
                if (s != null) { s.RenderDpi = Math.Clamp(s.RenderDpi, 150, 600); return s; }
            }
        }
        catch (Exception ex) { Log.Warn("Pengaturan rusak, memakai bawaan: " + ex.Message); }
        return new AppSettings();
    }

    public void Save(AppSettings s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, _path, overwrite: true); // tulis aman: tidak rusak bila listrik mati saat menyimpan
    }
}
