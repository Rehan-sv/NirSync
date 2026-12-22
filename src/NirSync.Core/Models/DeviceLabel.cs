namespace NirSync.Core.Models;

/// <summary>
/// Turns Windows endpoint names such as "Headphones (Buds 2r)" into a title people
/// recognise plus a line of supporting detail.
/// </summary>
public static class DeviceLabel
{
    public static string Title(AudioDeviceInfo device)
    {
        var (kind, hardware) = Split(device.Name);
        return device.IsBluetooth && hardware.Length > 0 ? hardware : kind;
    }

    public static string Detail(AudioDeviceInfo device)
    {
        if (device.IsLikelyHandsFree) return "Call mode, low quality. Pick another output.";

        var (kind, hardware) = Split(device.Name);
        var other = device.IsBluetooth && hardware.Length > 0 ? "Bluetooth" : hardware;
        var format = device.SampleRate > 0
            ? $"{device.SampleRate / 1000.0:0.#} kHz {ChannelText(device.Channels)}"
            : string.Empty;
        var standing = device.IsDefault ? "Windows default" : string.Empty;
        return string.Join(", ", new[] { other, format, standing }.Where(part => part.Length > 0));
    }

    private static string ChannelText(int channels) => channels switch
    {
        1 => "mono",
        2 => "stereo",
        _ => $"{channels} channels"
    };

    private static (string Kind, string Hardware) Split(string name)
    {
        var open = name.IndexOf('(');
        if (open <= 0 || !name.EndsWith(')')) return (name.Trim(), string.Empty);
        return (name[..open].Trim(), name[(open + 1)..^1].Trim());
    }
}
