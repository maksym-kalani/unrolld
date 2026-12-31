using System.Buffers.Binary;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class StoredFileValidationHelper
{
    public static (string Name, string MediaType) ValidateNameAndType(string name, string mediaType, StoredFileKind kind)
    {
        var safeName = Path.GetFileName(name.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(safeName) || safeName.Length > 255 || safeName.Any(char.IsControl))
            throw new BusinessValidationException(StringConstants.InvalidStoredFileName);
        var extension = Path.GetExtension(safeName).ToLowerInvariant();
        var type = mediaType.ToLowerInvariant();
        var valid = kind == StoredFileKind.Attachment ? (type, extension) is ("application/pdf", ".pdf")
            : (type, extension) is ("image/jpeg", ".jpg" or ".jpeg") or ("image/png", ".png") or ("image/webp", ".webp");
        if (!valid)
            throw new BusinessValidationException(StringConstants.InvalidStoredFileType);
        return (safeName, type);
    }

    public static void Validate(Stream stream, string type, long size)
    {
        Span<byte> header = stackalloc byte[12];
        header = header[..(int)Math.Min(size, header.Length)];
        stream.ReadExactly(header);
        var valid = type switch
        {
            "image/jpeg" => size > 12 && header[0] == 0xff && header[1] == 0xd8 && HasJpegFrame(stream),
            "image/png" => size >= 45 && header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
                && HasPngFrame(stream),
            "image/webp" => size >= 20 && header[..4].SequenceEqual("RIFF"u8)
                && BinaryPrimitives.ReadUInt32LittleEndian(header[4..8]) == size - 8
                && header[8..12].SequenceEqual("WEBP"u8) && HasWebpImage(stream),
            "application/pdf" => size >= 15 && header[..5].SequenceEqual("%PDF-"u8)
                && header[5] is (byte)'1' or (byte)'2' && header[6] == '.'
                && header[7] is >= (byte)'0' and <= (byte)'9' && header[8] is (byte)'\r' or (byte)'\n'
                && HasPdfEnd(stream, size),
            _ => false,
        };
        if (!valid)
            throw new BusinessValidationException(StringConstants.InvalidStoredFileFormat);
    }

    private static bool HasJpegFrame(Stream stream)
    {
        stream.Seek(-2, SeekOrigin.End);
        if (stream.ReadByte() != 0xff || stream.ReadByte() != 0xd9)
            return false;
        stream.Position = 2;
        var hasFrame = false;
        while (stream.Position < stream.Length - 5 && stream.ReadByte() == 0xff)
        {
            int marker;
            do { marker = stream.ReadByte(); } while (marker == 0xff);
            if (marker is < 0xc0 or 0xd8 or 0xd9)
                return false;
            var length = (stream.ReadByte() << 8) | stream.ReadByte();
            if (length < 2 || length - 2 > stream.Length - 2 - stream.Position)
                return false;
            if (marker is <= 0xcf and not (0xc4 or 0xc8 or 0xcc))
                hasFrame = length >= 8;
            if (marker == 0xda)
                return hasFrame && length >= 6 && length - 2 < stream.Length - 2 - stream.Position;
            stream.Seek(length - 2, SeekOrigin.Current);
        }
        return false;
    }

    private static bool HasPngFrame(Stream stream)
    {
        stream.Position = 8;
        Span<byte> chunk = stackalloc byte[8];
        stream.ReadExactly(chunk);
        if (BinaryPrimitives.ReadUInt32BigEndian(chunk) != 13 || !chunk[4..].SequenceEqual("IHDR"u8))
            return false;
        stream.ReadExactly(chunk);
        if (BinaryPrimitives.ReadUInt32BigEndian(chunk[..4]) == 0 || BinaryPrimitives.ReadUInt32BigEndian(chunk[4..]) == 0)
            return false;
        stream.Seek(9, SeekOrigin.Current);
        var hasData = false;
        while (stream.Length - stream.Position >= 12)
        {
            stream.ReadExactly(chunk);
            var length = (long)BinaryPrimitives.ReadUInt32BigEndian(chunk);
            if (length + 4 > stream.Length - stream.Position)
                return false;
            if (chunk[4..].SequenceEqual("IEND"u8))
                return hasData && length == 0 && stream.Length - stream.Position == 4;
            if (chunk[4..].SequenceEqual("IDAT"u8) && length != 0)
                hasData = true;
            stream.Seek(length + 4, SeekOrigin.Current);
        }
        return false;
    }

    private static bool HasWebpImage(Stream stream)
    {
        Span<byte> chunk = stackalloc byte[8];
        var hasImage = false;
        while (stream.Length - stream.Position >= 8)
        {
            stream.ReadExactly(chunk);
            var length = (long)BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            var paddedLength = length + (length % 2);
            if (paddedLength > stream.Length - stream.Position)
                return false;
            hasImage |= chunk[..4].SequenceEqual("VP8 "u8) && length >= 10
                || chunk[..4].SequenceEqual("VP8L"u8) && length >= 5
                || chunk[..4].SequenceEqual("ANMF"u8) && length >= 24;
            stream.Seek(paddedLength, SeekOrigin.Current);
        }
        return hasImage && stream.Position == stream.Length;
    }

    private static bool HasPdfEnd(Stream stream, long size)
    {
        Span<byte> tail = stackalloc byte[(int)Math.Min(size, 1024)];
        stream.Seek(-tail.Length, SeekOrigin.End);
        stream.ReadExactly(tail);
        var end = tail.Length;
        while (end > 0 && tail[end - 1] is 0 or 9 or 10 or 12 or 13 or 32)
            end--;
        return end > 5 && tail[(end - 5)..end].SequenceEqual("%%EOF"u8) && tail[end - 6] is 10 or 13;
    }
}
