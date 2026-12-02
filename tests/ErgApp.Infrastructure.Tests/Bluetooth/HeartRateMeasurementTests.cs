using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed class HeartRateMeasurementTests
{
    [Fact]
    public void TheServiceAndCharacteristic_AreTheStandardOnes()
    {
        Assert.Equal(Guid.Parse("0000180d-0000-1000-8000-00805f9b34fb"), HeartRateMeasurement.Service);
        Assert.Equal(Guid.Parse("00002a37-0000-1000-8000-00805f9b34fb"), HeartRateMeasurement.Characteristic);
    }

    [Fact]
    public void OneByte_IsReadWhenTheLowestFlagIsOff_WhateverTheOtherFlags()
    {
        Assert.Equal(72, HeartRateMeasurement.Parse([0x00, 72]));
        Assert.Equal(140, HeartRateMeasurement.Parse([0x16, 140, 0x10, 0x03]));
    }

    [Fact]
    public void TwoBytesLittleEndian_AreReadWhenTheLowestFlagIsOn()
        => Assert.Equal(300, HeartRateMeasurement.Parse([0x01, 0x2C, 0x01]));

    [Fact]
    public void APayloadTooShort_GivesNothing()
    {
        Assert.Null(HeartRateMeasurement.Parse([]));
        Assert.Null(HeartRateMeasurement.Parse([0x00]));
        Assert.Null(HeartRateMeasurement.Parse([0x01, 0x2C]));
    }
}
