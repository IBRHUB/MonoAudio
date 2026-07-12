using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace Auralis.App.Converters;

public sealed class ApoIconBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        Application.Current.Resources[value is true ? "MonoIconBrush" : "ApoDisabledIconBrush"];

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}
