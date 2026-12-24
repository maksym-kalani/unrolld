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
    [HttpGet("files/{fileId:guid}")]
    [NoSniff]
    public async Task<IActionResult> Download([FromRoute] Guid fileId, CancellationToken ct)
    {
        var result = await files.OpenAsync(fileId, ct);
        if (result is null)
        {
            Response.Headers.CacheControl = "private, no-store";
            return NotFound();
        }

        var (mediaType, downloadName, content) = result.Value;
        Response.Headers.CacheControl = "private, max-age=3600, must-revalidate";
        Response.Headers.Append(HeaderNames.Vary, HeaderNames.Authorization);
        return File(content, mediaType, downloadName);
    }

    [HttpPost("users/me/profile-picture")]
    [PrivateNoStore]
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

    [HttpPost("game-systems/{id:guid}/logo")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [PrivateNoStore]
    [RequestSizeLimit(StoredFileLimits.CatalogPictureRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = StoredFileLimits.CatalogPictureRequestBytes, ValueCountLimit = 1)]
    public Task<ActionResult<StoredFilePictureResponse>> SetLogo([FromServices] IGameSystemService gameSystems,
        [FromRoute] Guid id, IFormFile file, CancellationToken ct) =>
        SetCatalogPictureAsync(gameSystems, id, StoredFileCatalogPictureSlot.Logo, file, ct);

    [HttpDelete("game-systems/{id:guid}/logo")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public Task<IActionResult> RemoveLogo([FromServices] IGameSystemService gameSystems, [FromRoute] Guid id,
        CancellationToken ct) => RemoveCatalogPictureAsync(gameSystems, id, StoredFileCatalogPictureSlot.Logo, ct);

    [HttpPost("game-systems/{id:guid}/artwork")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [PrivateNoStore]
    [RequestSizeLimit(StoredFileLimits.CatalogPictureRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = StoredFileLimits.CatalogPictureRequestBytes, ValueCountLimit = 1)]
    public Task<ActionResult<StoredFilePictureResponse>> SetArtwork([FromServices] IGameSystemService gameSystems,
        [FromRoute] Guid id, IFormFile file, CancellationToken ct) =>
        SetCatalogPictureAsync(gameSystems, id, StoredFileCatalogPictureSlot.Artwork, file, ct);

    [HttpDelete("game-systems/{id:guid}/artwork")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public Task<IActionResult> RemoveArtwork([FromServices] IGameSystemService gameSystems, [FromRoute] Guid id,
        CancellationToken ct) => RemoveCatalogPictureAsync(gameSystems, id, StoredFileCatalogPictureSlot.Artwork, ct);

    [HttpPost("game-systems/{id:guid}/attachments")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [PrivateNoStore]
    [RequestSizeLimit(StoredFileLimits.AttachmentRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = StoredFileLimits.AttachmentRequestBytes, ValueCountLimit = 1)]
    public Task<ActionResult<StoredFileAttachmentResponse>> AddAttachment([FromServices] IGameSystemService gameSystems,
        [FromRoute] Guid id, IFormFile file, CancellationToken ct) =>
        WriteAttachmentAsync(gameSystems, id, null, file, ct);

    [HttpPut("game-systems/{id:guid}/attachments/{fileId:guid}")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [PrivateNoStore]
    [RequestSizeLimit(StoredFileLimits.AttachmentRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = StoredFileLimits.AttachmentRequestBytes, ValueCountLimit = 1)]
    public Task<ActionResult<StoredFileAttachmentResponse>> ReplaceAttachment(
        [FromServices] IGameSystemService gameSystems, [FromRoute] Guid id, [FromRoute] Guid fileId,
        IFormFile file, CancellationToken ct) => WriteAttachmentAsync(gameSystems, id, fileId, file, ct);

    [HttpDelete("game-systems/{id:guid}/attachments/{fileId:guid}")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public async Task<IActionResult> RemoveAttachment([FromServices] IGameSystemService gameSystems,
        [FromRoute] Guid id, [FromRoute] Guid fileId, CancellationToken ct)
    {
        await gameSystems.RemoveAttachmentAsync(id, fileId, ct);
        return NoContent();
    }

    private async Task<ActionResult<StoredFilePictureResponse>> SetCatalogPictureAsync(IGameSystemService gameSystems,
        Guid id, StoredFileCatalogPictureSlot slot, IFormFile file, CancellationToken ct)
    {
        await using var stream = OpenUpload(file);
        var (picture, created) = await gameSystems.SetCatalogPictureAsync(id, slot, file.FileName, file.ContentType, stream, ct);
        return WriteResult(picture.Id, picture, created);
    }

    private async Task<IActionResult> RemoveCatalogPictureAsync(IGameSystemService gameSystems, Guid id,
        StoredFileCatalogPictureSlot slot, CancellationToken ct)
    {
        await gameSystems.RemoveCatalogPictureAsync(id, slot, ct);
        return NoContent();
    }

    private async Task<ActionResult<StoredFileAttachmentResponse>> WriteAttachmentAsync(IGameSystemService gameSystems,
        Guid id, Guid? fileId, IFormFile file, CancellationToken ct)
    {
        await using var stream = OpenUpload(file);
        var attachment = await gameSystems.WriteAttachmentAsync(id, fileId, file.FileName, file.ContentType, stream, ct);
        return WriteResult(attachment.Id, attachment, fileId is null);
    }

    private static Stream OpenUpload(IFormFile file) => file.Name == "file" ? file.OpenReadStream()
        : throw new BusinessValidationException(StringConstants.StoredFileSinglePartRequired);

    private ActionResult WriteResult(Guid fileId, object response, bool created) =>
        created ? Created($"/api/files/{fileId}", response) : Ok(response);
}
