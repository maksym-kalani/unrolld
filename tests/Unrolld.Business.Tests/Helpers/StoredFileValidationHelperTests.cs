using System.Buffers.Binary;
using System.Text;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Helpers;

public sealed class StoredFileValidationHelperTests
{
    [Theory]
    [InlineData("folder/sub/Photo.JPG", "IMAGE/JPEG", StoredFileKind.Picture, "Photo.JPG", "image/jpeg")]
    [InlineData("folder\\Photo.jpeg", "image/jpeg", StoredFileKind.Picture, "Photo.jpeg", "image/jpeg")]
    [InlineData("picture.png", "image/png", StoredFileKind.Picture, "picture.png", "image/png")]
    [InlineData("picture.webp", "image/webp", StoredFileKind.Picture, "picture.webp", "image/webp")]
    [InlineData("folder\\Rules.PDF", "APPLICATION/PDF", StoredFileKind.Attachment, "Rules.PDF", "application/pdf")]
    public void ValidateNameAndType_OnSupportedPair_ReturnsBaseNameAndNormalizedMediaType(
        string name, string mediaType, StoredFileKind kind, string expectedName, string expectedType)
    {
        // Act
        var result = StoredFileValidationHelper.ValidateNameAndType(name, mediaType, kind);

        // Assert
        Assert.Equal((expectedName, expectedType), result);
    }

    [Theory]
    [InlineData(255)]
    [InlineData(256)]
    public void ValidateNameAndType_OnNameLengthBoundary_AcceptsOnlyAtMost255Characters(int length)
    {
        // Arrange
        var name = new string('a', length - 4) + ".png";

        // Act
        var error = Record.Exception(() => StoredFileValidationHelper.ValidateNameAndType(name, "image/png", StoredFileKind.Picture));

        // Assert
        if (length == 255)
            Assert.Null(error);
        else
            Assert.Equal(StringConstants.InvalidStoredFileName, Assert.IsType<BusinessValidationException>(error).Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("folder/")]
    [InlineData("   ")]
    [InlineData("bad\nname.png")]
    public void ValidateNameAndType_OnInvalidBaseName_RejectsBeforeTypeValidation(string name)
    {
        // Act
        var error = Assert.Throws<BusinessValidationException>(() =>
            StoredFileValidationHelper.ValidateNameAndType(name, "invalid", StoredFileKind.Picture));

        // Assert
        Assert.Equal(StringConstants.InvalidStoredFileName, error.Message);
    }

    [Theory]
    [InlineData("picture.png", "image/png", StoredFileKind.Attachment)]
    [InlineData("rules.pdf", "application/pdf", StoredFileKind.Picture)]
    [InlineData("picture.jpg", "image/png", StoredFileKind.Picture)]
    [InlineData("picture.gif", "image/gif", StoredFileKind.Picture)]
    [InlineData("rules.txt", "application/pdf", StoredFileKind.Attachment)]
    public void ValidateNameAndType_OnUnsupportedPair_RejectsType(string name, string mediaType, StoredFileKind kind)
    {
        // Act
        var error = Assert.Throws<BusinessValidationException>(() =>
            StoredFileValidationHelper.ValidateNameAndType(name, mediaType, kind));

        // Assert
        Assert.Equal(StringConstants.InvalidStoredFileType, error.Message);
    }

    public static TheoryData<string, byte[]> AcceptedFormats => new()
    {
        { "image/jpeg", JpegImage() },
        { "image/jpeg", Jpeg(JpegSegment(0xe0, 2), JpegSegment(0xcf, 8), JpegSegment(0xda, 6), [0]) },
        { "image/jpeg", Jpeg([0xff], JpegSegment(0xc0, 8), JpegSegment(0xda, 6), [0]) },
        { "image/png", Png(PngChunk("IDAT", [1]), PngChunk("IEND", [])) },
        { "image/png", Png(PngChunk("tEXt", []), PngChunk("IDAT", []), PngChunk("IDAT", [1]), PngChunk("IEND", [])) },
        { "image/png", Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABAQMAAAAl21bKAAAAA1BMVEX/AAAZ4gk3AAAACklEQVQI12NgAAAAAgAB4iG8MwAAAABJRU5ErkJggg==") },
        { "image/webp", Webp(WebpChunk("VP8 ", 10)) },
        { "image/webp", Webp(WebpChunk("VP8L", 5)) },
        { "image/webp", Webp(WebpChunk("ANMF", 24)) },
        { "image/webp", Webp(WebpChunk("VP8 ", 10), WebpChunk("JUNK", 0)) },
        { "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.0\n\n%%EOF") },
        { "application/pdf", Encoding.ASCII.GetBytes("%PDF-2.9\r\r%%EOF\0\t\n\f\r ") },
        { "application/pdf", [.. "%PDF-1.7\n"u8, .. new byte[1024], .. "\n%%EOF"u8] },
    };

    [Theory]
    [MemberData(nameof(AcceptedFormats))]
    public void Validate_OnSupportedHeaderAndFraming_AcceptsAndLeavesCallerStreamOpen(string type, byte[] bytes)
    {
        // Arrange
        using var stream = new MemoryStream(bytes);

        // Act
        var error = Record.Exception(() => StoredFileValidationHelper.Validate(stream, type, bytes.Length));

        // Assert
        Assert.Null(error);
        Assert.True(stream.CanRead);
    }

    public static TheoryData<string, byte[]> RejectedHeaders => new()
    {
        { "unknown", [] },
        { "image/jpeg", new byte[12] },
        { "image/jpeg", Changed(JpegImage(), 0, 0) },
        { "image/jpeg", Changed(JpegImage(), 1, 0) },
        { "image/png", new byte[44] },
        { "image/png", Changed(Png(PngChunk("IDAT", [1]), PngChunk("IEND", [])), 0, 0) },
        { "image/webp", new byte[19] },
        { "image/webp", Changed(Webp(WebpChunk("VP8 ", 10)), 0, 0) },
        { "image/webp", Changed(Webp(WebpChunk("VP8 ", 10)), 4, 0) },
        { "image/webp", Changed(Webp(WebpChunk("VP8 ", 10)), 8, 0) },
        { "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.0\n%%EOF") },
        { "application/pdf", Encoding.ASCII.GetBytes("!PDF-1.0\n\n%%EOF") },
        { "application/pdf", Encoding.ASCII.GetBytes("%PDF-3.0\n\n%%EOF") },
        { "application/pdf", Encoding.ASCII.GetBytes("%PDF-1:0\n\n%%EOF") },
        { "application/pdf", Encoding.ASCII.GetBytes("%PDF-1./\n\n%%EOF") },
        { "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.:\n\n%%EOF") },
        { "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.0 \n%%EOF") },
    };

    [Theory]
    [MemberData(nameof(RejectedHeaders))]
    public void Validate_OnUnsupportedHeader_ThrowsSafeFormatError(string type, byte[] bytes)
    {
        // Arrange
        using var stream = new MemoryStream(bytes);

        // Act
        var error = Assert.Throws<BusinessValidationException>(() => StoredFileValidationHelper.Validate(stream, type, bytes.Length));

        // Assert
        Assert.Equal(StringConstants.InvalidStoredFileFormat, error.Message);
        Assert.True(stream.CanRead);
    }

    public static TheoryData<byte[]> RejectedJpegFrames => new()
    {
        Changed(JpegImage(), JpegImage().Length - 2, 0),
        Changed(JpegImage(), JpegImage().Length - 1, 0),
        Changed(JpegImage(), 2, 0),
        Jpeg(JpegSegment(0xbf, 8), JpegSegment(0xda, 6), [0]),
        Jpeg(JpegSegment(0xd8, 8), JpegSegment(0xda, 6), [0]),
        Jpeg(JpegSegment(0xd9, 8), JpegSegment(0xda, 6), [0]),
        Jpeg(JpegSegment(0xc0, 1), JpegSegment(0xda, 6), [0]),
        Changed(JpegImage(), 4, 0xff),
        JpegImage(frameLength: 7),
        JpegImage(frame: 0xc4),
        JpegImage(frame: 0xc8),
        JpegImage(frame: 0xcc),
        JpegImage(scanLength: 5),
        Jpeg(JpegSegment(0xc0, 8), JpegSegment(0xda, 6)),
        Jpeg(JpegSegment(0xe0, 8)),
    };

    [Theory]
    [MemberData(nameof(RejectedJpegFrames))]
    public void Validate_OnInvalidJpegFrameOrScan_ThrowsSafeFormatError(byte[] bytes)
    {
        // Arrange
        using var stream = new MemoryStream(bytes);

        // Act
        var error = Assert.Throws<BusinessValidationException>(() => StoredFileValidationHelper.Validate(stream, "image/jpeg", bytes.Length));

        // Assert
        Assert.Equal(StringConstants.InvalidStoredFileFormat, error.Message);
        Assert.True(stream.CanRead);
    }

    public static TheoryData<byte[]> RejectedPngFrames => new()
    {
        Changed(Png(PngChunk("IDAT", [1]), PngChunk("IEND", [])), 11, 12),
        Changed(Png(PngChunk("IDAT", [1]), PngChunk("IEND", [])), 12, 0),
        Changed(Png(PngChunk("IDAT", [1]), PngChunk("IEND", [])), 19, 0),
        Changed(Png(PngChunk("IDAT", [1]), PngChunk("IEND", [])), 23, 0),
        Png(PngChunk("IEND", [])),
        Png(PngChunk("IDAT", []), PngChunk("IEND", [])),
        Png(PngChunk("IDAT", [1]), PngChunk("IEND", [0])),
        { [.. Png(PngChunk("IDAT", [1]), PngChunk("IEND", [])), 0] },
        Changed(Png(PngChunk("IDAT", [1]), PngChunk("IEND", [])), 33, 0xff),
        Png(PngChunk("IDAT", [1])),
    };

    [Theory]
    [MemberData(nameof(RejectedPngFrames))]
    public void Validate_OnInvalidPngChunks_ThrowsSafeFormatError(byte[] bytes)
    {
        // Arrange
        using var stream = new MemoryStream(bytes);

        // Act
        var error = Assert.Throws<BusinessValidationException>(() => StoredFileValidationHelper.Validate(stream, "image/png", bytes.Length));

        // Assert
        Assert.Equal(StringConstants.InvalidStoredFileFormat, error.Message);
        Assert.True(stream.CanRead);
    }

    public static TheoryData<byte[]> RejectedWebpFrames => new()
    {
        Webp(WebpChunk("VP8 ", 9)),
        Webp(WebpChunk("VP8L", 4)),
        Webp(WebpChunk("ANMF", 23)),
        Webp(WebpChunk("JUNK", 0)),
        Webp(Changed(WebpChunk("VP8 ", 10), 4, 12)),
        Webp(WebpChunk("VP8L", 5)[..^1]),
        Webp(WebpChunk("VP8 ", 10), [0]),
    };

    [Theory]
    [MemberData(nameof(RejectedWebpFrames))]
    public void Validate_OnInvalidWebpChunkOrPadding_ThrowsSafeFormatError(byte[] bytes)
    {
        // Arrange
        using var stream = new MemoryStream(bytes);

        // Act
        var error = Assert.Throws<BusinessValidationException>(() => StoredFileValidationHelper.Validate(stream, "image/webp", bytes.Length));

        // Assert
        Assert.Equal(StringConstants.InvalidStoredFileFormat, error.Message);
        Assert.True(stream.CanRead);
    }

    public static TheoryData<byte[]> RejectedPdfEnds => new()
    {
        Encoding.ASCII.GetBytes("%PDF-1.0\n\n%%BAD"),
        Encoding.ASCII.GetBytes("%PDF-1.0\nx%%EOF"),
        { [.. "%PDF-1.0\n"u8, .. new byte[1024]] },
        { [.. "%PDF-1.0\n"u8, .. "%%EOF"u8, .. new byte[1019]] },
    };

    [Theory]
    [MemberData(nameof(RejectedPdfEnds))]
    public void Validate_OnMissingPdfEndOrSeparator_ThrowsSafeFormatError(byte[] bytes)
    {
        // Arrange
        using var stream = new MemoryStream(bytes);

        // Act
        var error = Assert.Throws<BusinessValidationException>(() => StoredFileValidationHelper.Validate(stream, "application/pdf", bytes.Length));

        // Assert
        Assert.Equal(StringConstants.InvalidStoredFileFormat, error.Message);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void Validate_OnStreamShorterThanDeclaredHeader_PropagatesReadFailureWithoutClosingStream()
    {
        // Arrange
        using var stream = new MemoryStream(new byte[11]);

        // Act & Assert
        Assert.Throws<EndOfStreamException>(() => StoredFileValidationHelper.Validate(stream, "image/jpeg", 13));
        Assert.True(stream.CanRead);
    }

    private static byte[] Changed(byte[] bytes, int offset, byte value)
    {
        bytes[offset] = value;
        return bytes;
    }

    private static byte[] Jpeg(params byte[][] segments) => [0xff, 0xd8, .. segments.SelectMany(segment => segment), 0xff, 0xd9];

    private static byte[] JpegSegment(byte marker, int length) =>
        [0xff, marker, (byte)(length >> 8), (byte)length, .. new byte[Math.Max(0, length - 2)]];

    private static byte[] JpegImage(byte frame = 0xc0, int frameLength = 8, int scanLength = 6) =>
        Jpeg(JpegSegment(frame, frameLength), JpegSegment(0xda, scanLength), [0]);

    private static byte[] Png(params byte[][] chunks) =>
        [137, 80, 78, 71, 13, 10, 26, 10, .. PngChunk("IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 2, 0, 0, 0]), .. chunks.SelectMany(chunk => chunk)];

    private static byte[] PngChunk(string type, byte[] data)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
        return [.. length, .. Encoding.ASCII.GetBytes(type), .. data, 0, 0, 0, 0];
    }

    private static byte[] Webp(params byte[][] chunks)
    {
        var data = chunks.SelectMany(chunk => chunk).ToArray();
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(length, (uint)(data.Length + 4));
        return [.. "RIFF"u8, .. length, .. "WEBP"u8, .. data];
    }

    private static byte[] WebpChunk(string type, int size)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(length, (uint)size);
        return [.. Encoding.ASCII.GetBytes(type), .. length, .. new byte[size + (size % 2)]];
    }
}
