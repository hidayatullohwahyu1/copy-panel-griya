using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace CopyPanel.App.Views;

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is bool b ? !b : value;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => value is bool b ? !b : value;
}

/// <summary>null/0 = Visible (untuk teks petunjuk saat kosong); selain itu Collapsed. Parameter "invert" membalik.</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        bool empty = value == null || value is 0 || value is "";
        if (p as string == "invert") empty = !empty;
        return empty ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => Binding.DoNothing;
}
