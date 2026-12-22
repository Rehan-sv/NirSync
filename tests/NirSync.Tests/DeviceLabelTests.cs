using NirSync.Core.Models;
using Xunit;

namespace NirSync.Tests;

public class DeviceLabelTests
{
    private static AudioDeviceInfo Device(string name) => new()
    {
        Id = "id", Name = name, Flow = AudioDeviceFlow.Render, SampleRate = 48000, Channels = 2
    };

    [Fact]
    public void BluetoothDevice_IsTitledByItsProductName()
    {
        var device = Device("Headphones (realme Buds Q2 Neo)") with { IsBluetooth = true };

        Assert.Equal("realme Buds Q2 Neo", DeviceLabel.Title(device));
        Assert.Equal("Bluetooth, 48 kHz stereo", DeviceLabel.Detail(device));
    }

    [Fact]
    public void WiredDevice_KeepsItsKindAsTitle_EvenWithNestedParentheses()
    {
        var device = Device("Speakers (Realtek(R) Audio)") with { IsDefault = true };

        Assert.Equal("Speakers", DeviceLabel.Title(device));
        Assert.Equal("Realtek(R) Audio, 48 kHz stereo, Windows default", DeviceLabel.Detail(device));
    }

    [Theory]
    [InlineData("Plain name")]
    [InlineData("(Odd name)")]
    [InlineData("Broken (name")]
    public void NameWithoutProductPart_IsShownWhole(string name)
    {
        Assert.Equal(name, DeviceLabel.Title(Device(name) with { IsBluetooth = true }));
    }

    [Fact]
    public void HandsFreeDevice_WarnsInsteadOfListingFormat()
    {
        var device = Device("Headset (Buds)") with { IsBluetooth = true, IsLikelyHandsFree = true };

        Assert.Contains("Call mode", DeviceLabel.Detail(device));
    }

    [Fact]
    public void UnknownFormat_IsLeftOut()
    {
        Assert.Equal("USB DAC", DeviceLabel.Detail(Device("Line (USB DAC)") with { SampleRate = 0 }));
    }
}
