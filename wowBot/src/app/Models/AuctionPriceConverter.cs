using System.Globalization;
using System.Windows.Data;

namespace cn.felix.wowBot.Client.Models;

public sealed class AuctionPriceConverter : IValueConverter
{
    public static string Format(long? value) => value is long copper
        ? $"{copper / 10000:N0}金 {copper % 10000 / 100:N0}银 {copper % 100:N0}铜" : "未标价";

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => Format(value is long copper ? copper : null);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
