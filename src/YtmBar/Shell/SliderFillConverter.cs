using System.Globalization;
using System.Windows.Data;

namespace YtmBar.Shell;

/// <summary>
/// Ширина заливки ползунка до центра ручки: [Value, Minimum, Maximum, ActualWidth], параметр — диаметр ручки.
/// Track ставит центр ручки в thumb/2 + доля × (ширина − thumb), заливка доходит ровно туда, без разрыва.
/// </summary>
public sealed class SliderFillConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 4 || values[0] is not double value || values[1] is not double min
            || values[2] is not double max || values[3] is not double width || width <= 0)
            return 0.0;
        var thumb = parameter is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t : 0;
        var share = max > min ? Math.Clamp((value - min) / (max - min), 0, 1) : 0;
        return thumb / 2 + share * Math.Max(0, width - thumb);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
