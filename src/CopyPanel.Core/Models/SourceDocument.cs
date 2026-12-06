using CopyPanel.Core.Rendering;

namespace CopyPanel.Core.Models;

/// <summary>Satu file masuk (hasil scan / file yang diseret). Disalin ke cache agar file asli aman.</summary>
public sealed class SourceDocument
{
    public Guid Id { get; } = Guid.NewGuid();
    public required string OriginalPath { get; init; }
    public required string CachedPath { get; init; }
    public required IDocumentSource Source { get; init; }
    public DateTime ReceivedAt { get; init; } = DateTime.Now;
    public bool FromHotFolder { get; init; }

    public string DisplayName => Path.GetFileName(OriginalPath);
    public int PageCount => Source.PageCount;
}
