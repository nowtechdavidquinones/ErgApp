using System.Buffers.Binary;

namespace ErgApp.Server.Application.Results;

/// <summary>
/// Accepts only JPEG and PNG, recognised by their bytes and not by what the client says, and removes what the camera
/// adds besides the picture (EXIF with the place and the phone, XMP, comments, text chunks). Nothing after the end of
/// the picture is kept (a file hidden behind an image goes), and a picture of absurd size is refused, so no viewer is
/// asked to open a «decompression bomb». The app sends the photo already the right way up, since the orientation goes
/// with the EXIF. Photos are never run or interpreted: they are stored and served as images to whom may see them.
/// </summary>
public static class PhotoCleaner
{
    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";

    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The widest or tallest picture accepted, in pixels: far more than a photo of a monitor needs.</summary>
    public const int LargestSide = 8000;

    private static readonly HashSet<string> s_pngKeep = ["IHDR", "PLTE", "IDAT", "IEND", "tRNS", "gAMA", "cHRM", "sRGB", "sBIT", "pHYs"];

    /// <summary>The picture without its metadata and its real type, or null when it is not a well-formed JPEG or PNG.</summary>
    public static (string ContentType, byte[] Content)? Clean(ReadOnlySpan<byte> photo)
    {
        if (photo.Length > 3 && photo[0] == 0xFF && photo[1] == 0xD8 && photo[2] == 0xFF)
        {
            byte[]? jpeg = CleanJpeg(photo);
            return jpeg is null ? null : (Jpeg, jpeg);
        }

        if (photo.StartsWith(s_pngSignature))
        {
            byte[]? png = CleanPng(photo);
            return png is null ? null : (Png, png);
        }

        return null;
    }

    private static byte[]? CleanJpeg(ReadOnlySpan<byte> photo)
    {
        using MemoryStream output = new(photo.Length);
        output.Write(photo[..2]);
        int position = 2;
        bool sawFrame = false;
        while (position + 4 <= photo.Length)
        {
            if (photo[position] != 0xFF)
            {
                return null;
            }

            byte marker = photo[position + 1];
            if (marker == 0xFF)
            {
                position++;
                continue;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(photo.Slice(position + 2, 2));
            if (length < 2 || position + 2 + length > photo.Length)
            {
                return null;
            }

            // Start of frame: the picture's size, which must be a sensible one.
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC
                && (length < 8 || !Sensible(BinaryPrimitives.ReadUInt16BigEndian(photo.Slice(position + 7, 2)), BinaryPrimitives.ReadUInt16BigEndian(photo.Slice(position + 5, 2)))))
            {
                return null;
            }

            // Start of scan: from here on it is the picture itself, copied as it is up to its end marker and no further.
            if (marker == 0xDA)
            {
                int end = EndOfImage(photo, position + 2 + length);
                if (end < 0 || !sawFrame)
                {
                    return null;
                }

                output.Write(photo[position..end]);
                return output.ToArray();
            }

            sawFrame |= marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;

            bool metadata = marker is >= 0xE1 and <= 0xEF and not 0xEE || marker == 0xFE;
            if (!metadata)
            {
                output.Write(photo.Slice(position, 2 + length));
            }

            position += 2 + length;
        }

        return null;
    }

    private static byte[]? CleanPng(ReadOnlySpan<byte> photo)
    {
        using MemoryStream output = new(photo.Length);
        output.Write(s_pngSignature);
        int position = s_pngSignature.Length;
        bool first = true;
        while (position + 12 <= photo.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(photo.Slice(position, 4));
            if (length < 0 || position + 12L + length > photo.Length)
            {
                return null;
            }

            string type = System.Text.Encoding.ASCII.GetString(photo.Slice(position + 4, 4));
            if (first && type != "IHDR")
            {
                return null;
            }

            if (first && (length < 8 || !Sensible(BinaryPrimitives.ReadInt32BigEndian(photo.Slice(position + 8, 4)), BinaryPrimitives.ReadInt32BigEndian(photo.Slice(position + 12, 4)))))
            {
                return null;
            }

            first = false;
            if (s_pngKeep.Contains(type))
            {
                output.Write(photo.Slice(position, 12 + length));
            }

            position += 12 + length;
            if (type == "IEND")
            {
                return output.ToArray();
            }
        }

        return null;
    }

    private static bool Sensible(int width, int height) => width is > 0 and <= LargestSide && height is > 0 and <= LargestSide;

    /// <summary>
    /// Where the picture ends: just past the first end-of-image marker in the compressed data (a 0xFF there is always
    /// followed by 0x00 or a marker, so the first FF D9 is the end); -1 when it never ends.
    /// </summary>
    private static int EndOfImage(ReadOnlySpan<byte> photo, int from)
    {
        for (int index = from; index + 1 < photo.Length; index++)
        {
            if (photo[index] == 0xFF && photo[index + 1] == 0xD9)
            {
                return index + 2;
            }
        }

        return -1;
    }
}
