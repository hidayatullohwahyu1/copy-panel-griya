using System.Collections.ObjectModel;

namespace CopyPanel.Core.Models;

/// <summary>Job Build: daftar halaman yang akan dicetak, urutannya bisa diubah.</summary>
public sealed class Job
{
    public ObservableCollection<JobPage> Pages { get; } = new();

    public void AddDocument(SourceDocument doc)
    {
        for (int i = 0; i < doc.PageCount; i++) Pages.Add(new JobPage(doc, i));
    }

    /// <summary>Pindahkan halaman ke posisi baru (indeks dibatasi ke rentang yang sah).</summary>
    public bool Move(JobPage page, int newIndex)
    {
        int old = Pages.IndexOf(page);
        if (old < 0) return false;
        newIndex = Math.Clamp(newIndex, 0, Pages.Count - 1);
        if (old == newIndex) return false;
        Pages.Move(old, newIndex);
        return true;
    }

    public void Remove(JobPage page) => Pages.Remove(page);

    /// <summary>Book → 2 Pages: ganti halaman dengan separuh kiri dan kanannya (urutan tetap). False bila tidak bisa.</summary>
    public bool SplitBook(JobPage page)
    {
        int i = Pages.IndexOf(page);
        if (i < 0 || page.Crop != null) return false;
        var (left, right) = Layout.BookSplit.Halves(page.OriginalSize, page.Rotation);
        Pages[i] = new JobPage(page.Document, page.PageIndex, page.Rotation, left, "kiri");
        Pages.Insert(i + 1, new JobPage(page.Document, page.PageIndex, page.Rotation, right, "kanan"));
        return true;
    }

    public void RemoveDocument(SourceDocument doc)
    {
        foreach (var p in Pages.Where(p => p.Document == doc).ToList()) Pages.Remove(p);
    }

    public void Clear() => Pages.Clear();

    public IReadOnlyList<SourceDocument> Documents => Pages.Select(p => p.Document).Distinct().ToList();
}
