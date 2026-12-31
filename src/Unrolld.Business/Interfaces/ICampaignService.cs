using Microsoft.EntityFrameworkCore.Storage;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Business.Models.Users;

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
    Task LeaveAsync(long id, CancellationToken ct = default);

    /// <summary>Ends another user's active participation when the actor can remove them.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="userId">The active participant's user ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task RemoveParticipantAsync(long id, long userId, CancellationToken ct = default);

    /// <summary>Appoints a different active participant as the current master.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The new master's user ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task TransferMasterAsync(long id, TransferCampaignMasterRequest request, CancellationToken ct = default);

    /// <summary>Changes campaign status and records history and required notifications.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The new campaign status.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The updated campaign and its active user IDs.</returns>
    Task<CampaignResponse> UpdateStatusAsync(long id, UpdateCampaignStatusRequest request,
        CancellationToken ct = default);

    /// <summary>Sends a pending invitation to a visible account outside the campaign.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The recipient's user ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task SendInvitationAsync(long id, SendCampaignInvitationRequest request, CancellationToken ct = default);

    /// <summary>Accepts or declines a pending invitation for the current recipient.</summary>
    /// <param name="id">The invitation ID.</param>
    /// <param name="request">The decision to accept or decline.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task RespondToInvitationAsync(long id, RespondToCampaignInvitationRequest request,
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
    Task JoinAsync(long id, long userId, DateTimeOffset acceptedAt, IDbContextTransaction transaction,
        CancellationToken ct);

    /// <summary>Ends a deleted user's active participation within the account deletion transaction.</summary>
    /// <param name="userId">The deleted account ID.</param>
    /// <param name="actorId">The account ID of the deletion actor.</param>
    /// <param name="deletedAt">The server's account deletion instant.</param>
    /// <param name="transaction">The current transaction on the shared database context.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task EndParticipationForDeletedUserAsync(long userId, long actorId, DateTimeOffset deletedAt,
        IDbContextTransaction transaction, CancellationToken ct);

    /// <summary>Lists the saved characters in a campaign, ordered by name and ID.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The selected page and page size.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected character page and pagination data.</returns>
    Task<PagedResponse<CampaignCharacterResponse>> QueryCharactersAsync(long id, CampaignCharacterQueryRequest request,
        CancellationToken ct = default);

    /// <summary>Reads a saved character in a campaign.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="characterId">The character ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The saved character.</returns>
    Task<CampaignCharacterResponse> GetCharacterAsync(long id, long characterId, CancellationToken ct = default);

    /// <summary>Creates a character for the current participant.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The character name and initial active state.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The new character.</returns>
    Task<CampaignCharacterResponse> CreateCharacterAsync(long id, CreateCampaignCharacterRequest request,
        CancellationToken ct = default);

    /// <summary>Replaces the owner's character name and active state.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="characterId">The character ID.</param>
    /// <param name="request">The character name and active state.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The updated character.</returns>
    Task<CampaignCharacterResponse> UpdateCharacterAsync(long id, long characterId, UpdateCampaignCharacterRequest request,
        CancellationToken ct = default);

    /// <summary>Permanently removes the owner's character, activity periods, and picture.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="characterId">The character ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task DeleteCharacterAsync(long id, long characterId, CancellationToken ct = default);

    /// <summary>Sets or replaces the owner's character picture.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="characterId">The character ID.</param>
    /// <param name="fileName">The uploaded file name.</param>
    /// <param name="mediaType">The declared media type.</param>
    /// <param name="content">The stream containing the picture.</param>
    /// <param name="ct">The cancellation token for the write.</param>
    /// <returns>The new picture ID and whether the picture slot was empty.</returns>
    Task<(StoredFilePictureResponse Picture, bool Created)> SetCharacterPictureAsync(long id, long characterId,
        string fileName, string mediaType, Stream content, CancellationToken ct = default);

    /// <summary>Removes the owner's character picture without changing the character state.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="characterId">The character ID.</param>
    /// <param name="ct">The cancellation token for the write.</param>
    Task RemoveCharacterPictureAsync(long id, long characterId, CancellationToken ct = default);

    /// <summary>Sets or replaces the campaign picture for an authorized manager.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="fileName">The supplied file name.</param>
    /// <param name="mediaType">The supplied media type.</param>
    /// <param name="content">The picture data.</param>
    /// <param name="ct">The cancellation token for the write.</param>
    /// <returns>The new picture ID and whether the picture slot was empty.</returns>
    Task<(StoredFilePictureResponse Picture, bool Created)> SetCampaignPictureAsync(long id,
        string fileName, string mediaType, Stream content, CancellationToken ct = default);

    /// <summary>Removes the campaign picture for an authorized manager.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="ct">The cancellation token for the write.</param>
    Task RemoveCampaignPictureAsync(long id, CancellationToken ct = default);

    /// <summary>Records a recurring session without committing the caller's transaction.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="occurrenceDate">The occurrence date in the instance calendar.</param>
    /// <param name="transaction">The current transaction on the shared database context.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The new session ID.</returns>
    Task<long> RecordSessionAsync(long id, DateOnly occurrenceDate, IDbContextTransaction transaction,
        CancellationToken ct);

    /// <summary>Assigns or moves a session date, or returns the session if the date matches.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="sessionId">The session ID.</param>
    /// <param name="request">The requested session date.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The dated session with its status, master attribution, and attendance.</returns>
    Task<CampaignSessionResponse> AssignSessionDateAsync(long id, long sessionId,
        AssignCampaignSessionDateRequest request, CancellationToken ct = default);

    /// <summary>Sets the recurring schedule and moves affected automatic sessions.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The weekdays and optional tracking start date.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The campaign and its current schedule.</returns>
    Task<CampaignResponse> UpdateScheduleAsync(long id, UpdateCampaignScheduleRequest request,
        CancellationToken ct = default);

    /// <summary>Converts a oneshot to recurring and notifies other active participants.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The recurring weekdays.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The converted campaign and its schedule.</returns>
    Task<CampaignResponse> ConvertToRecurringAsync(long id, ConvertCampaignToRecurringRequest request,
        CancellationToken ct = default);

    /// <summary>Marks or clears an absence for a campaign participant.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="sessionId">The session ID.</param>
    /// <param name="userId">The participant account ID.</param>
    /// <param name="isAbsent">True to mark the absence or false to clear it.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task SetSessionAbsenceAsync(long id, long sessionId, long userId, bool isAbsent, CancellationToken ct = default);

    /// <summary>Cancels a dated recurring session or undoes its explicit cancellation.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="sessionId">The session ID.</param>
    /// <param name="isCancelled">True to cancel or false to undo an explicit cancellation.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The updated session with its current status and attendance.</returns>
    Task<CampaignSessionResponse> SetSessionCancellationAsync(long id, long sessionId, bool isCancelled,
        CancellationToken ct = default);

    /// <summary>Deletes a past recurring session and prevents its occurrence from returning.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="sessionId">The session ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task DeleteSessionAsync(long id, long sessionId, CancellationToken ct = default);

    /// <summary>Records missing eligible occurrences and refills upcoming session reserves.</summary>
    /// <param name="ct">The cancellation token for generation and database operations.</param>
    Task GenerateSessionsAsync(CancellationToken ct);

    /// <summary>Lists recorded sessions by optional status and period.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The page selection, status and date period.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected session page and the total number of matches.</returns>
    Task<PagedResponse<CampaignSessionResponse>> QuerySessionsAsync(long id, CampaignSessionQueryRequest request,
        CancellationToken ct = default);

    /// <summary>Counts credited play after the caller checks profile visibility.</summary>
    /// <param name="userId">The account whose credited sessions to count.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>Session counts by role and distinct game and campaign counts.</returns>
    Task<UserProfileStatisticsResponse> GetUserPlayStatisticsAsync(long userId, CancellationToken ct = default);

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
    Task<PagedResponse<CampaignHistoryItem>?> GetHistoryAsync(long id, CampaignHistoryQueryRequest request,
        CancellationToken ct = default);
}
