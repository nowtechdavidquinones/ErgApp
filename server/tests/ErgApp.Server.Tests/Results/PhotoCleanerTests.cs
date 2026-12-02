using System.Buffers.Binary;
using System.Text;

using ErgApp.Server.Application.Results;

namespace ErgApp.Server.Tests.Results;

public sealed class PhotoCleanerTests
{
    [Fact]
    public void APng_KeepsItsPicture_AndLosesItsTextAndExif()
    {
        byte[] png = [.. new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A },
            .. Chunk("IHDR", new byte[13]), .. Chunk("tEXt", "Author\0Ana"u8.ToArray()), .. Chunk("eXIf", new byte[8]),
            .. Chunk("IDAT", [1, 2, 3]), .. Chunk("IEND", [])];

        (string type, byte[] content) = PhotoCleaner.Clean(png)!.Value;

        Assert.Equal(PhotoCleaner.Png, type);
        Assert.Equal(png.Length - 12 - 10 - 12 - 8, content.Length);
        Assert.DoesNotContain("tEXt", Encoding.ASCII.GetString(content), StringComparison.Ordinal);
    }

    [Fact]
    public void AJpeg_LosesItsExifWithTheLocation_AndKeepsThePicture()
    {
        byte[] exif = [.. "Exif\0\0"u8.ToArray(), .. "GPSLatitude 41.9794 N"u8.ToArray()];
        byte[] jfif = [.. "JFIF\0"u8.ToArray(), 1, 1, 0, 0, 1, 0, 1, 0, 0];
        byte[] scan = [0xFF, 0xDA, 0x00, 0x04, 0x01, 0x02, 0x10, 0x20, 0x30, 0xFF, 0xD9];
        byte[] jpeg = [0xFF, 0xD8, .. Segment(0xE0, jfif), .. Segment(0xE1, exif), .. Segment(0xFE, "Pixel 8"u8.ToArray()), .. Segment(0xDB, new byte[65]), .. scan];

        (string type, byte[] content) = PhotoCleaner.Clean(jpeg)!.Value;

        Assert.Equal(PhotoCleaner.Jpeg, type);
        Assert.DoesNotContain("GPS", Encoding.Latin1.GetString(content), StringComparison.Ordinal);
        Assert.DoesNotContain("Pixel", Encoding.Latin1.GetString(content), StringComparison.Ordinal);
        Assert.Equal([0xFF, 0xD8, .. Segment(0xE0, jfif), .. Segment(0xDB, new byte[65]), .. scan], content);
    }

    [Theory]
    [InlineData("not a picture")]
    [InlineData("ÿØÿá")]
    public void AnythingElse_IsRefused(string bytes)
        => Assert.Null(PhotoCleaner.Clean(Encoding.Latin1.GetBytes(bytes)));

    [Fact]
    public void APngThatDoesNotStartWithItsHeader_IsRefused()
    {
        byte[] png = [.. new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, .. Chunk("tEXt", [1]), .. Chunk("IEND", [])];

        Assert.Null(PhotoCleaner.Clean(png));
    }

    private static byte[] Segment(byte marker, byte[] data)
    {
        byte[] segment = new byte[4 + data.Length];
        segment[0] = 0xFF;
        segment[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(2 + data.Length));
        data.CopyTo(segment, 4);
        return segment;
    }

    private static byte[] Chunk(string type, byte[] data)
    {
        byte[] chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(chunk, 4);
        data.CopyTo(chunk, 8);
        return chunk;
    }
}
