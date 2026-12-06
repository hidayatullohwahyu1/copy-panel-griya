using CopyPanel.Core.Input;

namespace CopyPanel.Core.Tests;

public class HotFolderTests
{
    [Fact]
    public async Task File_baru_terdeteksi_dalam_5_detik()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("lama.pdf"), "sudah ada sebelumnya");
        using var w = new HotFolderWatcher(TimeSpan.FromMilliseconds(500));
        var got = new List<string>();
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        w.FileReady += p => { lock (got) got.Add(p); tcs.TrySetResult(p); };
        w.Start(t.Path);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        TestPdf.Write(t.File("scan001.pdf"), (210, 297));
        var done = await Task.WhenAny(tcs.Task, Task.Delay(5000));
        Assert.Same(tcs.Task, done);
        Assert.EndsWith("scan001.pdf", await tcs.Task);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));

        await Task.Delay(1500);
        lock (got)
        {
            Assert.DoesNotContain(got, p => p.EndsWith("lama.pdf"));
            Assert.Single(got, p => p.EndsWith("scan001.pdf")); // tidak dobel
        }
    }

    [Fact]
    public async Task File_yang_masih_ditulis_ditunggu_sampai_selesai()
    {
        using var t = new TempDir();
        var path = t.File("besar.pdf");
        var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        var wait = StableFile.WaitUntilReadyAsync(path, TimeSpan.FromSeconds(10), pollMs: 150);
        for (int i = 0; i < 5; i++) { fs.Write(new byte[1000]); fs.Flush(); await Task.Delay(150); }
        Assert.False(wait.IsCompleted);
        fs.Dispose();
        Assert.True(await wait);
    }

    [Theory]
    [InlineData("scan.pdf", true)]
    [InlineData("SCAN.JPG", true)]
    [InlineData("a.tiff", true)]
    [InlineData("~tmp.pdf", false)]
    [InlineData("catatan.txt", false)]
    public void Jenis_file_yang_dipantau(string name, bool ok) => Assert.Equal(ok, HotFolderWatcher.IsSupported(name));

    [Fact]
    public async Task Folder_belum_ada_dibuat_otomatis_tanpa_crash()
    {
        using var t = new TempDir();
        var folder = Path.Combine(t.Path, "baru", "ScanIn");
        using var w = new HotFolderWatcher(TimeSpan.FromMilliseconds(300));
        w.Start(folder);
        await Task.Delay(400);
        Assert.True(Directory.Exists(folder));
    }
}
