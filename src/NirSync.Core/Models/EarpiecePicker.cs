namespace NirSync.Core.Models;

/// <summary>Chooses which connected outputs to show as earpieces A and B.</summary>
public static class EarpiecePicker
{
    /// <summary>
    /// Honours the wanted devices that are connected, then fills any gap with the best
    /// remaining output. A and B are never the same device.
    /// </summary>
    public static (AudioDeviceInfo? A, AudioDeviceInfo? B) Pick(
        IReadOnlyList<AudioDeviceInfo> outputs, string? wantedA, string? wantedB)
    {
        var a = outputs.FirstOrDefault(d => d.Id == wantedA);
        var b = outputs.FirstOrDefault(d => d.Id == wantedB && d.Id != a?.Id);

        a ??= outputs.FirstOrDefault(d => d.Id != b?.Id && d.IsBluetooth && !d.IsLikelyHandsFree)
            ?? outputs.FirstOrDefault(d => d.Id != b?.Id);
        b ??= outputs.FirstOrDefault(d => d.Id != a?.Id && !d.IsLikelyHandsFree)
            ?? outputs.FirstOrDefault(d => d.Id != a?.Id);
        return (a, b);
    }
}
