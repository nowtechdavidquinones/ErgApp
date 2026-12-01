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

    private static byte[] Chunk(string type, byte[] data)
    {
        byte[] chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(chunk, 4);
        data.CopyTo(chunk, 8);
        return chunk;
    }
}
