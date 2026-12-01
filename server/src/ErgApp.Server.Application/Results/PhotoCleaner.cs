using System.Buffers.Binary;

namespace ErgApp.Server.Application.Results;

/// <summary>
/// Accepts only JPEG and PNG, recognised by their bytes and not by what the client says, and removes what the camera
/// adds besides the picture (EXIF with the place and the phone, XMP, comments, text chunks). The app sends the photo
/// already the right way up, since the orientation goes with the EXIF.
/// </summary>
public static class PhotoCleaner
{
    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";

    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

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

            // Start of scan: from here on it is the picture itself, copied as it is.
            if (marker == 0xDA)
            {
                output.Write(photo[position..]);
                return output.ToArray();
            }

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
}
