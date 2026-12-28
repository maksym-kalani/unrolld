using Microsoft.EntityFrameworkCore.Storage;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.StoredFiles;

namespace Unrolld.Business.Interfaces;

/// <summary>Manages campaigns, participation, invitations, characters, and sessions.</summary>
public interface ICampaignService
{
    /// <summary>
    /// Creates a campaign with the caller as its first master and participant.
    /// Creates the initial session for a oneshot.
    /// </summary>
    /// <param name="request">The name, game ID, mode, and optional oneshot session date.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The new campaign's current state and active user IDs.</returns>
    Task<CampaignResponse> CreateAsync(CreateCampaignRequest request, CancellationToken ct = default);

    /// <summary>Ends the current user's active participation.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task LeaveAsync(Guid id, CancellationToken ct = default);

    /// <summary>Ends another user's active participation when the actor can remove them.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="userId">The active participant's user ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task RemoveParticipantAsync(Guid id, string userId, CancellationToken ct = default);

    /// <summary>Appoints a different active participant as the current master.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The new master's user ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task TransferMasterAsync(Guid id, TransferCampaignMasterRequest request, CancellationToken ct = default);

    /// <summary>Changes campaign status and records history and required notifications.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The new campaign status.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The updated campaign and its active user IDs.</returns>
    Task<CampaignResponse> UpdateStatusAsync(Guid id, UpdateCampaignStatusRequest request,
        CancellationToken ct = default);

    /// <summary>Sends a pending invitation to a visible account outside the campaign.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The recipient's user ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task SendInvitationAsync(Guid id, SendCampaignInvitationRequest request, CancellationToken ct = default);

    /// <summary>Accepts or declines a pending invitation for the current recipient.</summary>
    /// <param name="id">The invitation ID.</param>
    /// <param name="request">The decision to accept or decline.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task RespondToInvitationAsync(Guid id, RespondToCampaignInvitationRequest request,
        CancellationToken ct = default);

    /// <summary>Lists the current recipient's pending invitations, newest first.</summary>
    /// <param name="request">The selected page and page size.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected page and pagination data.</returns>
    Task<PagedResponse<CampaignInvitationResponse>> QueryInvitationsAsync(CampaignInvitationQueryRequest request,
        CancellationToken ct = default);

    /// <summary>Starts a participation period in the caller's invitation transaction.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="userId">The eligible, coordinated account that accepts the invitation.</param>
    /// <param name="acceptedAt">The server's invitation-acceptance instant.</param>
    /// <param name="transaction">The current transaction on the shared database context.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task JoinAsync(Guid id, string userId, DateTimeOffset acceptedAt, IDbContextTransaction transaction,
        CancellationToken ct);

    /// <summary>Ends a deleted user's active participation within the account deletion transaction.</summary>
    /// <param name="userId">The deleted account ID.</param>
    /// <param name="actorId">The account ID of the deletion actor.</param>
    /// <param name="deletedAt">The server's account deletion instant.</param>
    /// <param name="transaction">The current transaction on the shared database context.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task EndParticipationForDeletedUserAsync(string userId, string actorId, DateTimeOffset deletedAt,
        IDbContextTransaction transaction, CancellationToken ct);

    /// <summary>Lists the saved characters in a campaign, ordered by name and ID.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The selected page and page size.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected character page and pagination data.</returns>
    Task<PagedResponse<CampaignCharacterResponse>> QueryCharactersAsync(Guid id, CampaignCharacterQueryRequest request,
        CancellationToken ct = default);

    /// <summary>Reads a saved character in a campaign.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="characterId">The character ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The saved character.</returns>
    Task<CampaignCharacterResponse> GetCharacterAsync(Guid id, Guid characterId, CancellationToken ct = default);

    /// <summary>Creates a character for the current participant.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The character name and initial active state.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The new character.</returns>
    Task<CampaignCharacterResponse> CreateCharacterAsync(Guid id, CreateCampaignCharacterRequest request,
        CancellationToken ct = default);

    /// <summary>Replaces the owner's character name and active state.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="characterId">The character ID.</param>
    /// <param name="request">The character name and active state.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The updated character.</returns>
    Task<CampaignCharacterResponse> UpdateCharacterAsync(Guid id, Guid characterId, UpdateCampaignCharacterRequest request,
        CancellationToken ct = default);

    /// <summary>Permanently removes the owner's character, activity periods, and picture.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="characterId">The character ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task DeleteCharacterAsync(Guid id, Guid characterId, CancellationToken ct = default);

    /// <summary>Sets or replaces the owner's character picture.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="characterId">The character ID.</param>
    /// <param name="fileName">The uploaded file name.</param>
    /// <param name="mediaType">The declared media type.</param>
    /// <param name="content">The stream containing the picture.</param>
    /// <param name="ct">The cancellation token for the write.</param>
    /// <returns>The new picture ID and whether the picture slot was empty.</returns>
    Task<(StoredFilePictureResponse Picture, bool Created)> SetCharacterPictureAsync(Guid id, Guid characterId,
        string fileName, string mediaType, Stream content, CancellationToken ct = default);

    /// <summary>Removes the owner's character picture without changing the character state.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="characterId">The character ID.</param>
    /// <param name="ct">The cancellation token for the write.</param>
    Task RemoveCharacterPictureAsync(Guid id, Guid characterId, CancellationToken ct = default);

    /// <summary>Records a recurring session without committing the caller's transaction.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="occurrenceDate">The occurrence date in the instance calendar.</param>
    /// <param name="transaction">The current transaction on the shared database context.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The new session ID.</returns>
    Task<Guid> RecordSessionAsync(Guid id, DateOnly occurrenceDate, IDbContextTransaction transaction,
        CancellationToken ct);

    /// <summary>Assigns a first oneshot date or returns a matching assignment.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="sessionId">The session ID.</param>
    /// <param name="request">The requested session date.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The dated session with its status and master attribution.</returns>
    Task<CampaignSessionResponse> AssignSessionDateAsync(Guid id, Guid sessionId,
        AssignCampaignSessionDateRequest request, CancellationToken ct = default);

    /// <summary>Lists recorded sessions with an optional status filter.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The page selection and optional computed status.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected session page and the total number of matches.</returns>
    Task<PagedResponse<CampaignSessionResponse>> QuerySessionsAsync(Guid id, CampaignSessionQueryRequest request,
        CancellationToken ct = default);

    /// <summary>Lists current campaigns that match the filters.</summary>
    /// <param name="request">The filters, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected page and pagination data.</returns>
    Task<PagedResponse<CampaignResponse>> QueryAsync(CampaignQueryRequest request, CancellationToken ct = default);

    /// <summary>Reads a page of combined campaign history, newest effective date first.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The selected page and page size.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The history page, or null if the campaign does not exist.</returns>
    Task<PagedResponse<CampaignHistoryItem>?> GetHistoryAsync(Guid id, CampaignHistoryQueryRequest request,
        CancellationToken ct = default);
}
