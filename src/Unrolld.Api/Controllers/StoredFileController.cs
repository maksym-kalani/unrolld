using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Unrolld.Api.Attributes;
using Unrolld.Api.Filters;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.StoredFiles;

namespace Unrolld.Controllers;

[ApiController]
[Route("api")]
[Authorize(Policy = AppPolicies.RequireUser)]
[SkipBodyLogging]
public class StoredFileController(IStoredFileService files) : ControllerBase
{
    [HttpGet("files/{fileId:long}")]
    [NoSniff]
    public async Task<IActionResult> Download([FromRoute] long fileId, CancellationToken ct)
    {
        var result = await files.OpenAsync(fileId, ct);
        if (result is null)
            return NotFound();

        var (mediaType, downloadName, content) = result.Value;
        Response.Headers.CacheControl = "private, max-age=3600, must-revalidate";
        Response.Headers.Append(HeaderNames.Vary, HeaderNames.Authorization);
        return File(content, mediaType, downloadName);
    }

    [HttpPost("users/me/profile-picture")]
    [ResponseCache(NoStore = true)]
    [RequestSizeLimit(StoredFileLimits.ProfilePictureRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = StoredFileLimits.ProfilePictureRequestBytes, ValueCountLimit = 1)]
    public async Task<ActionResult<StoredFilePictureResponse>> SetProfilePicture([FromServices] IUsersService users,
        IFormFile file, CancellationToken ct)
    {
        await using var stream = OpenUpload(file);
        var (picture, created) = await users.SetProfilePictureAsync(file.FileName, file.ContentType, stream, ct);
        return WriteResult(picture.Id, picture, created);
    }

    [HttpDelete("users/me/profile-picture")]
    public async Task<IActionResult> RemoveProfilePicture([FromServices] IUsersService users, CancellationToken ct)
    {
        await users.RemoveProfilePictureAsync(ct);
        return NoContent();
    }

    [HttpPost("games/{id:long}/logo")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [ResponseCache(NoStore = true)]
    [RequestSizeLimit(StoredFileLimits.CatalogPictureRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = StoredFileLimits.CatalogPictureRequestBytes, ValueCountLimit = 1)]
    public Task<ActionResult<StoredFilePictureResponse>> SetLogo([FromServices] IGameService games,
        [FromRoute] long id, IFormFile file, CancellationToken ct) =>
        SetCatalogPictureAsync(games, id, StoredFileCatalogPictureSlot.Logo, file, ct);

    [HttpDelete("games/{id:long}/logo")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public Task<IActionResult> RemoveLogo([FromServices] IGameService games, [FromRoute] long id,
        CancellationToken ct) => RemoveCatalogPictureAsync(games, id, StoredFileCatalogPictureSlot.Logo, ct);

    [HttpPost("games/{id:long}/artwork")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [ResponseCache(NoStore = true)]
    [RequestSizeLimit(StoredFileLimits.CatalogPictureRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = StoredFileLimits.CatalogPictureRequestBytes, ValueCountLimit = 1)]
    public Task<ActionResult<StoredFilePictureResponse>> SetArtwork([FromServices] IGameService games,
        [FromRoute] long id, IFormFile file, CancellationToken ct) =>
        SetCatalogPictureAsync(games, id, StoredFileCatalogPictureSlot.Artwork, file, ct);

    [HttpDelete("games/{id:long}/artwork")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public Task<IActionResult> RemoveArtwork([FromServices] IGameService games, [FromRoute] long id,
        CancellationToken ct) => RemoveCatalogPictureAsync(games, id, StoredFileCatalogPictureSlot.Artwork, ct);

    [HttpPost("campaigns/{id:long}/picture")]
    [ResponseCache(NoStore = true)]
    [RequestSizeLimit(StoredFileLimits.CatalogPictureRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = StoredFileLimits.CatalogPictureRequestBytes, ValueCountLimit = 1)]
    public async Task<ActionResult<StoredFilePictureResponse>> SetCampaignPicture([FromServices] ICampaignService campaigns,
        [FromRoute] long id, IFormFile file, CancellationToken ct)
    {
        await using var stream = OpenUpload(file);
        var (picture, created) = await campaigns.SetCampaignPictureAsync(id, file.FileName, file.ContentType, stream, ct);
        return WriteResult(picture.Id, picture, created);
    }

    [HttpDelete("campaigns/{id:long}/picture")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> RemoveCampaignPicture([FromServices] ICampaignService campaigns,
        [FromRoute] long id, CancellationToken ct)
    {
        await campaigns.RemoveCampaignPictureAsync(id, ct);
        return NoContent();
    }

    [HttpPost("campaigns/{id:long}/characters/{characterId:long}/picture")]
    [ResponseCache(NoStore = true)]
    [RequestSizeLimit(StoredFileLimits.CatalogPictureRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = StoredFileLimits.CatalogPictureRequestBytes, ValueCountLimit = 1)]
    public async Task<ActionResult<StoredFilePictureResponse>> SetCharacterPicture([FromServices] ICampaignService campaigns,
        [FromRoute] long id, [FromRoute] long characterId, IFormFile file, CancellationToken ct)
    {
        await using var stream = OpenUpload(file);
        var (picture, created) = await campaigns.SetCharacterPictureAsync(id, characterId, file.FileName,
            file.ContentType, stream, ct);
        return WriteResult(picture.Id, picture, created);
    }

    [HttpDelete("campaigns/{id:long}/characters/{characterId:long}/picture")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> RemoveCharacterPicture([FromServices] ICampaignService campaigns,
        [FromRoute] long id, [FromRoute] long characterId, CancellationToken ct)
    {
        await campaigns.RemoveCharacterPictureAsync(id, characterId, ct);
        return NoContent();
    }

    [HttpPost("games/{id:long}/attachments")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [ResponseCache(NoStore = true)]
    [RequestSizeLimit(StoredFileLimits.AttachmentRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = StoredFileLimits.AttachmentRequestBytes, ValueCountLimit = 1)]
    public Task<ActionResult<StoredFileAttachmentResponse>> AddAttachment([FromServices] IGameService games,
        [FromRoute] long id, IFormFile file, CancellationToken ct) =>
        WriteAttachmentAsync(games, id, null, file, ct);

    [HttpPut("games/{id:long}/attachments/{fileId:long}")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [ResponseCache(NoStore = true)]
    [RequestSizeLimit(StoredFileLimits.AttachmentRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = StoredFileLimits.AttachmentRequestBytes, ValueCountLimit = 1)]
    public Task<ActionResult<StoredFileAttachmentResponse>> ReplaceAttachment(
        [FromServices] IGameService games, [FromRoute] long id, [FromRoute] long fileId,
        IFormFile file, CancellationToken ct) => WriteAttachmentAsync(games, id, fileId, file, ct);

    [HttpDelete("games/{id:long}/attachments/{fileId:long}")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public async Task<IActionResult> RemoveAttachment([FromServices] IGameService games,
        [FromRoute] long id, [FromRoute] long fileId, CancellationToken ct)
    {
        await games.RemoveAttachmentAsync(id, fileId, ct);
        return NoContent();
    }

    private async Task<ActionResult<StoredFilePictureResponse>> SetCatalogPictureAsync(IGameService games,
        long id, StoredFileCatalogPictureSlot slot, IFormFile file, CancellationToken ct)
    {
        await using var stream = OpenUpload(file);
        var (picture, created) = await games.SetCatalogPictureAsync(id, slot, file.FileName, file.ContentType, stream, ct);
        return WriteResult(picture.Id, picture, created);
    }

    private async Task<IActionResult> RemoveCatalogPictureAsync(IGameService games, long id,
        StoredFileCatalogPictureSlot slot, CancellationToken ct)
    {
        await games.RemoveCatalogPictureAsync(id, slot, ct);
        return NoContent();
    }

    private async Task<ActionResult<StoredFileAttachmentResponse>> WriteAttachmentAsync(IGameService games,
        long id, long? fileId, IFormFile file, CancellationToken ct)
    {
        await using var stream = OpenUpload(file);
        var attachment = await games.WriteAttachmentAsync(id, fileId, file.FileName, file.ContentType, stream, ct);
        return WriteResult(attachment.Id, attachment, fileId is null);
    }

    private static Stream OpenUpload(IFormFile file) => file.Name == "file" ? file.OpenReadStream()
        : throw new BusinessValidationException(StringConstants.StoredFileSinglePartRequired);

    private ActionResult WriteResult(long fileId, object response, bool created) =>
        created ? Created($"/api/files/{fileId}", response) : Ok(response);
}
