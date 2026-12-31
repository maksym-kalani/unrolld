using Unrolld.Business.Models.StoredFiles;

namespace Unrolld.Business.Models.Game;

public class GameDetailResponse : GameResponse
{
    public IReadOnlyList<StoredFileAttachmentResponse> Attachments { get; init; } = [];
}
