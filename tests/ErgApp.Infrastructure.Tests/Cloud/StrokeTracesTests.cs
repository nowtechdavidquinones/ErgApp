using System.IO.Compression;

using ErgApp.Contracts.V1.Results;

namespace ErgApp.Infrastructure.Tests.Cloud;

public sealed class StrokeTracesTests
{
    [Fact]
    public void ATrace_GoesAndComesBackTheSame_InAFewBytes()
    {
        List<StrokeTracePoint> points = [.. Enumerable.Range(0, 1800).Select(second => new StrokeTracePoint(second * 10, second * 4, 200 + (second % 7), 28, second % 3 == 0 ? 0 : 150))];

        string encoded = StrokeTraces.Encode(points);

        Assert.True(StrokeTraces.TryDecode(encoded, out IReadOnlyList<StrokeTracePoint> back));
        Assert.Equal(points, back);
        Assert.True(encoded.Length < 12_000, $"{encoded.Length} characters for 30 minutes");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("AAAA")]
    public void WhatIsNotATrace_IsNotRead(string encoded)
        => Assert.False(StrokeTraces.TryDecode(encoded, out _));

    [Fact]
    public void ATraceThatUnpacksIntoTooMuch_IsNotRead()
    {
        using MemoryStream packed = new();
        using (DeflateStream deflate = new(packed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflate.Write(new byte[5_000_000]);
        }

        Assert.False(StrokeTraces.TryDecode(Convert.ToBase64String(packed.ToArray()), out _));
    }

    [Fact]
    public void ATraceWithImpossibleValues_IsNotRead()
        => Assert.False(StrokeTraces.TryDecode(StrokeTraces.Encode([new StrokeTracePoint(10, 4, 9_000, 28, 0)]), out _));
}
