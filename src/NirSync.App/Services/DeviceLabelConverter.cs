using System.Globalization;
using System.Windows.Data;
using NirSync.Core.Models;

namespace NirSync.App.Services;

/// <summary>Shows a device's short title, or its details with ConverterParameter=Detail.</summary>
public sealed class DeviceLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not AudioDeviceInfo device) return string.Empty;
        return parameter is "Detail" ? DeviceLabel.Detail(device) : DeviceLabel.Title(device);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
