namespace Unrolld.Business.Constants;

public static class StoredFileLimits
{
    public const long ProfilePictureBytes = 5 * 1024 * 1024;
    public const long CatalogPictureBytes = 10 * 1024 * 1024;
    public const long AttachmentBytes = 32 * 1024 * 1024;
    public const long MultipartOverheadBytes = 1024 * 1024;
    public const long ProfilePictureRequestBytes = ProfilePictureBytes + MultipartOverheadBytes;
    public const long CatalogPictureRequestBytes = CatalogPictureBytes + MultipartOverheadBytes;
    public const long AttachmentRequestBytes = AttachmentBytes + MultipartOverheadBytes;
    public const int AttachmentsPerSystem = 10;
}
