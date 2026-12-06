using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CopyPanel.App.ViewModels;
using CopyPanel.Core.Infrastructure;

namespace CopyPanel.App.Views;

public partial class MainWindow : Window
{
    readonly MainViewModel _vm;
    Point _dragStart;
    PageItem? _dragItem;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        Drop += Window_Drop;
        DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
    }

    async void Window_Drop(object sender, DragEventArgs e)
    {
        try
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files) await _vm.ImportFilesAsync(files);
        }
        catch (Exception ex) { Log.Error("Seret file", ex); _vm.Status = "Gagal membuka file: " + ex.Message; }
    }

    // ───── seret halaman untuk mengubah urutan (Job Build) ─────

    void JobList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        _dragItem = ItemAt(e.OriginalSource as DependencyObject);
    }

    void JobList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragItem == null) return;
        var d = e.GetPosition(null) - _dragStart;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var item = _dragItem; _dragItem = null;
        DragDrop.DoDragDrop(JobList, new DataObject(typeof(PageItem), item), DragDropEffects.Move);
    }

    void JobList_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(typeof(PageItem))) { e.Effects = DragDropEffects.Move; e.Handled = true; }
    }

    void JobList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(PageItem)) is not PageItem moving) return; // file: ditangani jendela
        e.Handled = true;
        var target = ItemAt(e.OriginalSource as DependencyObject);
        int index = target == null ? _vm.JobPages.Count - 1 : _vm.JobPages.IndexOf(target);
        _vm.MovePageTo(moving, index);
    }

    void JobList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) { _vm.RemovePageCommand.Execute(null); e.Handled = true; }
        else if (e.Key == Key.R) { _vm.RotatePageCommand.Execute(null); e.Handled = true; }
    }

    static PageItem? ItemAt(DependencyObject? d)
    {
        while (d != null && d is not ListBoxItem) d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return (d as ListBoxItem)?.DataContext as PageItem;
    }
}
