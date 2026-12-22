using NirSync.Core.Models;
using Xunit;

namespace NirSync.Tests;

public class EarpiecePickerTests
{
    private static readonly AudioDeviceInfo Speakers = Device("speakers");
    private static readonly AudioDeviceInfo Buds = Device("buds") with { IsBluetooth = true };
    private static readonly AudioDeviceInfo OtherBuds = Device("other") with { IsBluetooth = true };
    private static readonly AudioDeviceInfo CallMode = Device("call") with { IsBluetooth = true, IsLikelyHandsFree = true };

    private static AudioDeviceInfo Device(string id) => new() { Id = id, Name = id, Flow = AudioDeviceFlow.Render };

    [Fact]
    public void WantedDevices_AreUsedWhenConnected()
    {
        Assert.Equal((OtherBuds, Speakers), EarpiecePicker.Pick([Speakers, Buds, OtherBuds], "other", "speakers"));
    }

    [Fact]
    public void MissingA_DoesNotTakeTheDeviceWantedForB()
    {
        Assert.Equal((Speakers, Buds), EarpiecePicker.Pick([Buds, Speakers], "gone", "buds"));
    }

    [Fact]
    public void WithNoWishes_PrefersStereoBluetoothForA_AndAvoidsCallMode()
    {
        Assert.Equal((Buds, Speakers), EarpiecePicker.Pick([CallMode, Buds, Speakers], null, null));
    }

    [Fact]
    public void SameDeviceWantedTwice_IsOnlyUsedOnce()
    {
        Assert.Equal((Buds, Speakers), EarpiecePicker.Pick([Speakers, Buds], "buds", "buds"));
    }

    [Fact]
    public void OneOutput_LeavesBEmpty()
    {
        Assert.Equal((Speakers, null), EarpiecePicker.Pick([Speakers], null, null));
        Assert.Equal((null, null), EarpiecePicker.Pick([], "a", "b"));
    }
}
