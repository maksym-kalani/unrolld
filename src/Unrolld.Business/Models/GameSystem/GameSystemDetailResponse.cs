using Unrolld.Business.Models.StoredFiles;

namespace Unrolld.Business.Models.GameSystem;

public class GameSystemDetailResponse : GameSystemResponse
{
    public IReadOnlyList<StoredFileAttachmentResponse> Attachments { get; init; } = [];
}
