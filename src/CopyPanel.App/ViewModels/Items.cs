using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CopyPanel.Core.Models;

namespace CopyPanel.App.ViewModels;

public sealed partial class PageItem : ObservableObject
{
    public JobPage Page { get; }
    public PageItem(JobPage page) => Page = page;

    [ObservableProperty] private ImageSource? _thumbnail;
    [ObservableProperty] private int _number;
    [ObservableProperty] private string _sideText = "";
    public string SizeText => StandardSizes.Describe(Page.EffectiveSize) + (Page.CropName.Length > 0 ? " · " + Page.CropName : "");

    public string Label => Page.Label;
    public int Rotation => Page.Rotation;
    public void NotifyRotation() => OnPropertyChanged(nameof(Rotation));
}

public sealed partial class IncomingItem : ObservableObject
{
    public SourceDocument Document { get; }
    public IncomingItem(SourceDocument doc) => Document = doc;

    [ObservableProperty] private ImageSource? _thumbnail;
    [ObservableProperty] private bool _inJob;

    public string Name => Document.DisplayName;
    public string Info => $"{Document.ReceivedAt:HH:mm:ss} · {Document.PageCount} hal · {SizeText}{(Document.FromHotFolder ? " · scan" : "")}";
    public string SizeText => StandardSizes.DescribeAll(Enumerable.Range(0, Document.PageCount).Select(Document.Source.GetPageSize));
}

public sealed record Choice<T>(T Value, string Text)
{
    public override string ToString() => Text;
}
