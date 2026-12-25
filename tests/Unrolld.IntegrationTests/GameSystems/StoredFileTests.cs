using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;
using Unrolld.Middleware;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class StoredFileTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();
    private readonly QueryProbe _query = new();
    private readonly CommitProbe _commit = new();
    private string FileRoot => Environment.Settings["FileStorage:RootPath"]!;

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_save);
        Environment.Interceptors.Add(_query);
        Environment.Interceptors.Add(_commit);
        Environment.Settings[$"Logging:LogLevel:{typeof(RequestLoggingMiddleware).FullName}"] = "Debug";
    }

    [Fact]
    public async Task Pdf_OnUploadReplaceAndDownload_KeepsAttachmentLink()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var created = await staff.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest { Name = "upload target" });
        var system = await created.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(system);
        var otherSystem = await CreateSystemAsync(staff);
        var firstBytes = Pdf("first");
        using var firstForm = Form(firstBytes, "rules.PDF", "application/pdf");

        // Act
        using var first = await staff.PostAsync($"/api/game-systems/{system.Id}/attachments", firstForm);

        // Assert
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var metadata = await first.Content.ReadFromJsonAsync<StoredFileAttachmentResponse>();
        Assert.NotNull(metadata);
        Assert.NotEqual(Guid.Empty, metadata.Id);
        Assert.NotNull(metadata.UploaderId);
        var path = DownloadPath(metadata.Id);
        Assert.Equal(path, first.Headers.Location?.OriginalString);
        Assert.Equal(".pdf", metadata.Extension);
        Assert.Equal(firstBytes.Length, metadata.Size);
        AssertCacheControl(first);
        using var firstJson = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
        AssertFields(firstJson.RootElement, "extension", "fileName", "id", "size", "uploaderId");
        await using var db = Environment.CreateDbContext();
        var original = await db.StoredFiles.AsNoTracking().SingleAsync(x => x.Id == metadata.Id);
        using var download = await staff.GetAsync(path);
        Assert.Equal(firstBytes, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("rules.PDF", download.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Contains("nosniff", download.Headers.GetValues("X-Content-Type-Options"));
        AssertDownloadCache(download);
        var wrongParent = $"/api/game-systems/{otherSystem.Id}/attachments/{metadata.Id}";
        using var wrongForm = Form(firstBytes, "wrong.pdf", "application/pdf");
        using var wrongReplace = await staff.PutAsync(wrongParent, wrongForm);
        using var wrongDelete = await staff.DeleteAsync(wrongParent);
        await HttpAssert.ProblemAsync(wrongReplace, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(wrongDelete, HttpStatusCode.NotFound);

        using var invalidForm = Form([0x01, 0x02, 0x03], "bad.pdf", "application/pdf");
        using var rejected = await staff.PutAsync($"/api/game-systems/{system.Id}/attachments/{metadata.Id}", invalidForm);
        await HttpAssert.ProblemAsync(rejected, HttpStatusCode.BadRequest);
        using var unchanged = await staff.GetAsync(path);
        Assert.Equal(firstBytes, await unchanged.Content.ReadAsByteArrayAsync());

        var secondBytes = Pdf("second");
        var editor = await Environment.CreateActorAsync("Admin");
        using var admin = Environment.CreateBearerClient(await Environment.LoginAsync(editor));
        using var secondForm = Form(secondBytes, "replacement.pdf", "application/pdf");
        using var replace = await admin.PutAsync($"/api/game-systems/{system.Id}/attachments/{metadata.Id}", secondForm);
        Assert.Equal(HttpStatusCode.OK, replace.StatusCode);
        var replacement = await replace.Content.ReadFromJsonAsync<StoredFileAttachmentResponse>();
        Assert.NotNull(replacement);
        Assert.Equal(metadata.Id, replacement.Id);
        Assert.Null(replace.Headers.Location);
        var replaced = await db.StoredFiles.AsNoTracking().SingleAsync(x => x.Id == metadata.Id);
        Assert.Equal(original.CreatedAt, replaced.CreatedAt);
        Assert.NotEqual(original.BlobKey, replaced.BlobKey);
        Assert.Equal(editor.Id, replacement.UploaderId);
        Assert.Single(Directory.GetFiles(FileRoot));
        using var current = await staff.GetAsync(path);
        Assert.Equal(secondBytes, await current.Content.ReadAsByteArrayAsync());
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var oldList = await reader.GetAsync($"/api/game-systems/{system.Id}/attachments");
        await HttpAssert.ProblemAsync(oldList, HttpStatusCode.MethodNotAllowed);
        using var oldDownload = await reader.GetAsync($"/api/game-systems/{system.Id}/attachments/{metadata.Id}");
        await HttpAssert.ProblemAsync(oldDownload, HttpStatusCode.MethodNotAllowed);
        foreach (var (client, staffCaller) in new[] { (reader, false), (staff, true), (admin, true) })
        {
            using var detail = await client.GetAsync($"/api/game-systems/{system.Id}");
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
            AssertCacheControl(detail);
            using var json = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
            var item = Assert.Single(json.RootElement.GetProperty("attachments").EnumerateArray());
            AssertFields(item, staffCaller ? ["extension", "fileName", "id", "size", "uploaderId"]
                : ["extension", "fileName", "id", "size"]);
            Assert.Equal(metadata.Id, item.GetProperty("id").GetGuid());
            Assert.Equal("replacement.pdf", item.GetProperty("fileName").GetString());
            Assert.Equal(secondBytes.Length, item.GetProperty("size").GetInt64());
            Assert.Equal(".pdf", item.GetProperty("extension").GetString());
            if (staffCaller)
                Assert.Equal(editor.Id, item.GetProperty("uploaderId").GetString());
        }
        await Environment.RestartAsync();
        using var restartedReader = await Environment.CreateAuthenticatedClientAsync("User");
        using var afterRestart = await restartedReader.GetAsync(path);
        Assert.Equal(secondBytes, await afterRestart.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Add_OnConcurrentAddsForLastSlot_EnforcesCapAndAllowsReplacementAndRemoval()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var system = await CreateSystemAsync(staff);
        var collection = $"/api/game-systems/{system.Id}/attachments";
        for (var index = 0; index < 9; index++)
        {
            using var form = Form(Pdf(index.ToString(CultureInfo.InvariantCulture)), $"doc-{index}.pdf", "application/pdf");
            using var response = await staff.PostAsync(collection, form);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }
        var gate = new AsyncGate(2);
        _save.BeforeSave = db => db.ChangeTracker.Entries<StoredFile>().Any(e => e.State == EntityState.Added)
            ? gate.EnterAsync() : Task.CompletedTask;
        using var firstForm = Form(Pdf("first"), "first.pdf", "application/pdf");
        using var secondForm = Form(Pdf("second"), "second.pdf", "application/pdf");

        // Act
        var first = staff.PostAsync(collection, firstForm);
        var second = staff.PostAsync(collection, secondForm);
        try
        {
            await gate.Arrived;
        }
        finally
        {
            gate.Release();
        }
        using var left = await first;
        using var right = await second;
        _save.BeforeSave = null;

        // Assert
        HttpResponseMessage[] results = [left, right];
        var created = Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        await HttpAssert.ProblemAsync(Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict);
        var winner = await created.Content.ReadFromJsonAsync<StoredFileAttachmentResponse>();
        Assert.NotNull(winner);
        using var overCapForm = Form(Pdf("over cap"), "overflow.pdf", "application/pdf");
        using var overCap = await staff.PostAsync(collection, overCapForm);
        await HttpAssert.ProblemAsync(overCap, HttpStatusCode.Conflict);
        using var replaceForm = Form(Pdf("at cap"), "replace.pdf", "application/pdf");
        using var replaced = await staff.PutAsync($"{collection}/{winner.Id}", replaceForm);
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        Assert.Equal(winner.Id, (await replaced.Content.ReadFromJsonAsync<StoredFileAttachmentResponse>())?.Id);
        using var removed = await staff.DeleteAsync($"{collection}/{winner.Id}");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var addForm = Form(Pdf("freed slot"), "added.pdf", "application/pdf");
        using var added = await staff.PostAsync(collection, addForm);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(10, await db.StoredFiles.CountAsync(x => x.GameSystemId == system.Id));
        Assert.Equal(10, Directory.GetFiles(FileRoot).Length);
    }

    [Fact]
    public async Task ProfilePicture_OnOwnerUploadAndVisibleDownload_ReturnsOriginalBytes()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        var image = Jpeg();
        using var form = Form(image, "picture.jpg", "image/jpeg");

        // Act
        using var upload = await owner.PostAsync("/api/users/me/profile-picture", form);

        // Assert
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var path = await AssertNewPictureAsync(upload);
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var download = await reader.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(image, await download.Content.ReadAsByteArrayAsync());
        AssertDownloadCache(download);

        var exactBytes = Jpeg(5 * 1024 * 1024);
        using var exactForm = Form(exactBytes, "picture.jpg", "image/jpeg");
        using var exactUpload = await owner.PostAsync("/api/users/me/profile-picture", exactForm);
        Assert.Equal(HttpStatusCode.OK, exactUpload.StatusCode);

        using var oversizedForm = Form(Jpeg(5 * 1024 * 1024 + 1), "picture.jpg", "image/jpeg");
        using var oversizedUpload = await owner.PostAsync("/api/users/me/profile-picture", oversizedForm);
        await HttpAssert.ProblemAsync(oversizedUpload, HttpStatusCode.BadRequest);
        var current = await AssertNewPictureAsync(exactUpload);
        Assert.NotEqual(path, current);
        using var retired = await reader.GetAsync(path);
        await HttpAssert.ProblemAsync(retired, HttpStatusCode.NotFound);
        AssertCacheControl(retired);
        using var latest = await reader.GetAsync(current);
        Assert.Equal(exactBytes, await latest.Content.ReadAsByteArrayAsync());
        var discovered = await owner.GetFromJsonAsync<PagedResponse<UserResponse>>($"/api/users?id={actor.Id}");
        Assert.NotNull(discovered);
        Assert.Equal(current, DownloadPath(Assert.Single(discovered.Items).ProfilePictureId!.Value));
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var staffDirectory = await staff.GetAsync($"/api/users/staff?id={actor.Id}");
        Assert.Equal(HttpStatusCode.OK, staffDirectory.StatusCode);
        using var staffJson = JsonDocument.Parse(await staffDirectory.Content.ReadAsStringAsync());
        Assert.False(Assert.Single(staffJson.RootElement.GetProperty("items").EnumerateArray())
            .TryGetProperty("profilePictureId", out _));
        Assert.Single(Directory.GetFiles(FileRoot));
    }

    [Fact]
    public async Task AccountDeletion_OnProfilePictureAndCatalogUpload_RemovesOnlyProfilePicture()
    {
        // Arrange
        var ownerActor = await Environment.CreateActorAsync("Moderator");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(ownerActor));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var system = await CreateSystemAsync(owner);
        var pictureBytes = Jpeg();
        using var pictureForm = Form(pictureBytes, "picture.jpg", "image/jpeg");
        using var pictureUpload = await owner.PostAsync("/api/users/me/profile-picture", pictureForm);
        Assert.Equal(HttpStatusCode.Created, pictureUpload.StatusCode);
        var pdfBytes = Pdf("catalog survives");
        using var pdfForm = Form(pdfBytes, "guide.pdf", "application/pdf");
        using var pdfUpload = await owner.PostAsync($"/api/game-systems/{system.Id}/attachments", pdfForm);
        var pdf = await pdfUpload.Content.ReadFromJsonAsync<StoredFileAttachmentResponse>();
        Assert.NotNull(pdf);
        await using var before = Environment.CreateDbContext();
        var pictureId = await before.Users.Where(x => x.Id == ownerActor.Id).Select(x => x.ProfilePictureId).SingleAsync();
        var picture = await before.StoredFiles.AsNoTracking().SingleAsync(x => x.Id == pictureId);
        Assert.True(File.Exists(Path.Combine(FileRoot, picture.BlobKey.ToString("N"))));

        // Act
        using var deletion = await admin.DeleteAsync($"/api/users/{ownerActor.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        using var hiddenProfilePicture = await admin.GetAsync(DownloadPath(picture.Id));
        Assert.Equal(HttpStatusCode.NotFound, hiddenProfilePicture.StatusCode);
        using var retainedPdf = await admin.GetAsync(DownloadPath(pdf.Id));
        Assert.Equal(pdfBytes, await retainedPdf.Content.ReadAsByteArrayAsync());
        var detail = await admin.GetFromJsonAsync<GameSystemDetailResponse>($"/api/game-systems/{system.Id}");
        Assert.NotNull(detail);
        Assert.Equal(ownerActor.Id, Assert.Single(detail.Attachments).UploaderId);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(pdf.Id, (await db.StoredFiles.AsNoTracking().SingleAsync()).Id);
        Assert.Null(await db.Users.Where(x => x.Id == ownerActor.Id).Select(x => x.ProfilePictureId).SingleAsync());
        Assert.False(File.Exists(Path.Combine(FileRoot, picture.BlobKey.ToString("N"))));
    }

    [Theory]
    [InlineData(false, 10 * 1024 * 1024)]
    [InlineData(true, 32 * 1024 * 1024)]
    public async Task Upload_OnCatalogFileAndTransportBoundaries_RejectsOverages(bool document, int limit)
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var system = await CreateSystemAsync(staff);
        var collection = $"/api/game-systems/{system.Id}/attachments";
        var route = document ? collection : $"/api/game-systems/{system.Id}/logo";
        var name = document ? "sheet.pdf" : "logo.jpg";
        var mediaType = document ? "application/pdf" : "image/jpeg";
        var bytes = document ? Pdf("boundary", limit) : Jpeg(limit);
        using var exactForm = Form(bytes, name, mediaType);
        using var overFile = Form(document ? Pdf("oversized", limit + 1) : Jpeg(limit + 1), name, mediaType);
        using var transport = Form(new byte[limit + 1024 * 1024], name, mediaType);
        using var chunked = new HttpRequestMessage(HttpMethod.Post, route) { Content = transport };
        chunked.Headers.TransferEncodingChunked = true;

        // Act
        using var exact = await staff.PostAsync(route, exactForm);
        using var over = await staff.PostAsync(route, overFile);
        using var tooLarge = await staff.SendAsync(chunked);

        // Assert
        Assert.Equal(HttpStatusCode.Created, exact.StatusCode);
        Assert.NotNull(exact.Headers.Location);
        Assert.Equal(bytes, await staff.GetByteArrayAsync(exact.Headers.Location));
        await HttpAssert.ProblemAsync(over, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(tooLarge, HttpStatusCode.BadRequest);
        Assert.True((await tooLarge.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("errors", out _));
        Assert.Single(Directory.GetFiles(FileRoot));
    }

    [Fact]
    public async Task Upload_OnMalformedMultipartAndUnsupportedMedia_RejectsWithoutPublishing()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var system = await CreateSystemAsync(staff);
        var route = $"/api/game-systems/{system.Id}/attachments";
        using var wrongType = new StringContent("file=example", Encoding.UTF8, "application/x-www-form-urlencoded");
        using var incomplete = new StringContent("--cut\r\nContent-Disposition: form-data; name=\"file\"; filename=\"file.pdf\"\r\n\r\n%PDF-1.4\n",
            MediaTypeHeaderValue.Parse("multipart/form-data; boundary=cut"));
        using var twoFiles = Form(Pdf("first"), "first.pdf", "application/pdf");
        twoFiles.Add(new ByteArrayContent(Pdf("second")), "file", "second.pdf");
        using var wrongPart = new MultipartFormDataContent();
        wrongPart.Add(new ByteArrayContent(Pdf("wrong part")), "other", "a.pdf");
        using var extraField = Form(Pdf("extra field"), "file.pdf", "application/pdf");
        extraField.Add(new StringContent("ignored"), "id");
        using var extraSection = Form(Pdf("extra section"), "file.pdf", "application/pdf");
        var unknown = new StringContent("ignored");
        unknown.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment");
        extraSection.Add(unknown);
        using var wrongCase = new MultipartFormDataContent();
        wrongCase.Add(new ByteArrayContent(Pdf("wrong case")), "File", "a.pdf");
        using var noPart = new MultipartFormDataContent();
        using var missingBoundary = new StringContent("no boundary", Encoding.UTF8, "multipart/form-data");
        using var empty = Form([], "empty.pdf", "application/pdf");
        using var wrongExtension = Form(Pdf("file type mismatch"), "a.jpg", "application/pdf");
        using var transport = Form(new byte[33 * 1024 * 1024], "large.pdf", "application/pdf");
        using var excessive = new HttpRequestMessage(HttpMethod.Post, route) { Content = transport };
        excessive.Headers.ExpectContinue = true;

        // Act & Assert
        using var anonymous = Environment.CreateClient();
        using var validForm = Form(Pdf("anonymous"), "file.pdf", "application/pdf");
        using var unauthorized = await anonymous.PostAsync(route, validForm);
        await HttpAssert.ProblemAsync(unauthorized, HttpStatusCode.Unauthorized);
        using var unsupportedAnonymous = await anonymous.PostAsync(route, wrongType);
        await HttpAssert.ProblemAsync(unsupportedAnonymous, HttpStatusCode.UnsupportedMediaType);
        using var unsupported = await staff.PostAsync(route, wrongType);
        await HttpAssert.ProblemAsync(unsupported, HttpStatusCode.UnsupportedMediaType);
        foreach (var form in new HttpContent[] { incomplete, missingBoundary, noPart, twoFiles, wrongPart, extraField, extraSection, wrongCase, empty, wrongExtension })
        {
            using var bad = await staff.PostAsync(route, form);
            await HttpAssert.ProblemAsync(bad, HttpStatusCode.BadRequest);
        }
        using var tooLarge = await staff.SendAsync(excessive);
        await HttpAssert.ProblemAsync(tooLarge, HttpStatusCode.BadRequest);
        Assert.True((await tooLarge.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("errors", out _));
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.StoredFiles.AsNoTracking().ToListAsync());
        Assert.Empty(Directory.GetFiles(FileRoot));
    }

    [Fact]
    public async Task CatalogImages_OnIndependentSlotsCatalogEditAndRestoration_PreservesFileReferences()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var anonymous = Environment.CreateClient();
        var system = await CreateSystemAsync(staff);
        var resource = $"/api/game-systems/{system.Id}";
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABAQMAAAAl21bKAAAAA1BMVEX/AAAZ4gk3AAAACklEQVQI12NgAAAAAgAB4iG8MwAAAABJRU5ErkJggg==");
        var webp = Convert.FromBase64String("UklGRjwAAABXRUJQVlA4IDAAAADQAQCdASoBAAEAAgA0JaACdLoB+AADsAD+8MQL/yC5YXXI1/8gP+QH/ID/+PIAAAA=");
        using var logo = Form(png, "logo.png", "image/png");
        using var artwork = Form(webp, "artwork.webp", "image/webp");
        using var replacement = Form(Jpeg(), "replacement.jpg", "image/jpeg");
        using var denied = Form(Jpeg(), "forbidden.jpg", "image/jpeg");
        using var hiddenForm = Form(Jpeg(), "hidden.jpg", "image/jpeg");
        using var pdfForm = Form(Pdf("restored"), "sheet.pdf", "application/pdf");

        // Act & Assert
        using var logoUpload = await staff.PostAsync(resource + "/logo", logo);
        Assert.Equal(HttpStatusCode.Created, logoUpload.StatusCode);
        var logoPath = await AssertNewPictureAsync(logoUpload);
        using var artworkUpload = await staff.PostAsync(resource + "/artwork", artwork);
        Assert.Equal(HttpStatusCode.Created, artworkUpload.StatusCode);
        var artworkPath = await AssertNewPictureAsync(artworkUpload);
        using var pdfUpload = await staff.PostAsync(resource + "/attachments", pdfForm);
        Assert.Equal(HttpStatusCode.Created, pdfUpload.StatusCode);
        var pdfPath = pdfUpload.Headers.Location;
        using var unauthorized = await anonymous.GetAsync(logoPath);
        await HttpAssert.ProblemAsync(unauthorized, HttpStatusCode.Unauthorized);
        Assert.Null(unauthorized.Headers.CacheControl?.MaxAge);
        using var roleless = await Environment.CreateRoleClientAsync("");
        using var unrecognized = await roleless.GetAsync(logoPath);
        await HttpAssert.ProblemAsync(unrecognized, HttpStatusCode.Forbidden);
        Assert.Null(unrecognized.Headers.CacheControl?.MaxAge);
        using var forbidden = await reader.PostAsync(resource + "/logo", denied);
        await HttpAssert.ProblemAsync(forbidden, HttpStatusCode.Forbidden);
        Assert.Equal(png, await reader.GetByteArrayAsync(logoPath));
        using var replace = await staff.PostAsync(resource + "/logo", replacement);
        Assert.Equal(HttpStatusCode.OK, replace.StatusCode);
        var newLogoPath = await AssertNewPictureAsync(replace);
        Assert.NotEqual(logoPath, newLogoPath);
        using var retired = await reader.GetAsync(logoPath);
        await HttpAssert.ProblemAsync(retired, HttpStatusCode.NotFound);
        var artworkId = Guid.Parse(artworkPath.Split('/')[^1]);
        var logoId = Guid.Parse(newLogoPath.Split('/')[^1]);
        using var edited = await staff.PutAsJsonAsync(resource,
            new { Name = "Edited", CoverImageUrl = "ignored", LogoId = Guid.NewGuid(), ArtworkId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.DoesNotContain("CoverImageUrl", await edited.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        var list = await reader.GetFromJsonAsync<JsonElement>("/api/game-systems");
        var listed = Assert.Single(list.GetProperty("items").EnumerateArray());
        Assert.Equal(logoId, listed.GetProperty("logoId").GetGuid());
        Assert.Equal(artworkId, listed.GetProperty("artworkId").GetGuid());
        Assert.False(listed.TryGetProperty("attachments", out _));
        var detail = await reader.GetFromJsonAsync<GameSystemDetailResponse>(resource);
        Assert.NotNull(detail);
        Assert.Equal(logoId, detail.LogoId);
        Assert.Equal(artworkId, detail.ArtworkId);
        using var deletion = await staff.DeleteAsync(resource);
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        using var hidden = await reader.GetAsync(artworkPath);
        using var hiddenPdf = await reader.GetAsync(pdfPath);
        using var hiddenWrite = await staff.PostAsync(resource + "/logo", hiddenForm);
        await HttpAssert.ProblemAsync(hidden, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(hiddenPdf, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(hiddenWrite, HttpStatusCode.NotFound);
        using var restoration = await staff.PostAsync(resource + "/restore", null);
        Assert.Equal(HttpStatusCode.NoContent, restoration.StatusCode);
        Assert.Equal(Jpeg(), await reader.GetByteArrayAsync(newLogoPath));
        Assert.Equal(webp, await reader.GetByteArrayAsync(artworkPath));
        Assert.Equal(Pdf("restored"), await reader.GetByteArrayAsync(pdfPath));
        using var wrongKind = await staff.DeleteAsync($"{resource}/attachments/{artworkId}");
        await HttpAssert.ProblemAsync(wrongKind, HttpStatusCode.NotFound);
        using var deleted = await staff.DeleteAsync(resource + "/logo");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var removed = await reader.GetAsync(newLogoPath);
        await HttpAssert.ProblemAsync(removed, HttpStatusCode.NotFound);
        Assert.Equal(webp, await reader.GetByteArrayAsync(artworkPath));
        Assert.Equal(2, Directory.GetFiles(FileRoot).Length);
    }

    [Fact]
    public async Task Download_OnPictureWithoutCurrentSlot_DeniesEvenItsUploader()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("Moderator");
        using var uploader = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        var file = new StoredFile
        {
            Id = Guid.NewGuid(),
            Kind = StoredFileKind.Picture,
            UploaderId = actor.Id,
            BlobKey = Guid.NewGuid(),
            FileName = "unused.jpg",
            MediaType = "image/jpeg",
            Size = Jpeg().Length,
            CreatedAt = DateTime.UtcNow,
        };
        await using (var db = Environment.CreateDbContext())
        {
            db.StoredFiles.Add(file);
            await db.SaveChangesAsync();
        }
        await File.WriteAllBytesAsync(Path.Combine(FileRoot, file.BlobKey.ToString("N")), Jpeg());

        // Act
        using var orphan = await uploader.GetAsync(DownloadPath(file.Id));
        using var unknown = await uploader.GetAsync(DownloadPath(Guid.NewGuid()));

        // Assert
        await HttpAssert.ProblemAsync(orphan, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(unknown, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ProfilePicture_OnBanAndExpiry_FollowsDirectoryVisibilityAndKeepsOwnerOnlyWrites()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var bytes = Jpeg();
        using var picture = Form(bytes, "picture.jpg", "image/jpeg");
        using var initial = await owner.PostAsync("/api/users/me/profile-picture", picture);
        Assert.Equal(HttpStatusCode.Created, initial.StatusCode);

        // Act & Assert
        var path = await AssertNewPictureAsync(initial);
        using var wrongOwner = await staff.DeleteAsync("/api/users/me/profile-picture");
        await HttpAssert.ProblemAsync(wrongOwner, HttpStatusCode.NotFound);
        using var legacy = await staff.GetAsync($"/api/users/{actor.Id}/avatar");
        await HttpAssert.ProblemAsync(legacy, HttpStatusCode.NotFound);
        using var ban = await staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = actor.Id, Reason = "Test restriction", BannedUntil = DateTime.UtcNow.AddDays(1) });
        Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
        using var hidden = await staff.GetAsync(path);
        await HttpAssert.ProblemAsync(hidden, HttpStatusCode.NotFound);
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var ordinaryHidden = await reader.GetAsync(path);
        await HttpAssert.ProblemAsync(ordinaryHidden, HttpStatusCode.NotFound);
        await using (var db = Environment.CreateDbContext())
        {
            var restriction = await db.UserBans.SingleAsync(x => x.UserId == actor.Id);
            var end = DateTime.UtcNow.AddMinutes(-1);
            restriction.BannedUntil = end;
            var account = await db.Users.SingleAsync(x => x.Id == actor.Id);
            account.LockoutEnd = end;
            await db.SaveChangesAsync();
        }
        Assert.Equal(bytes, await staff.GetByteArrayAsync(path));
        using var afterLift = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var deleted = await afterLift.DeleteAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var retired = await reader.GetAsync(path);
        await HttpAssert.ProblemAsync(retired, HttpStatusCode.NotFound);
        Assert.Empty(Directory.GetFileSystemEntries(FileRoot));
    }

    [Fact]
    public async Task ProfilePicture_OnReplacementRacingAccountDeletion_RejectsStaleWriteAndRemovesBlob()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var initialForm = Form(Jpeg(), "initial.jpg", "image/jpeg");
        using var initial = await owner.PostAsync("/api/users/me/profile-picture", initialForm);
        Assert.Equal(HttpStatusCode.Created, initial.StatusCode);
        var gate = new AsyncGate();
        var pauseOnce = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == actor.Id)
            && Interlocked.Exchange(ref pauseOnce, 1) == 0 ? gate.EnterAsync() : Task.CompletedTask;
        using var replaceForm = Form(Jpeg(), "replacement.jpg", "image/jpeg");

        // Act
        var stale = owner.PostAsync("/api/users/me/profile-picture", replaceForm);
        try
        {
            await gate.Arrived;
            using var deletion = await admin.DeleteAsync($"/api/users/{actor.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var rejected = await stale;

        // Assert
        await HttpAssert.ProblemAsync(rejected, HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        Assert.Null(await db.Users.Where(x => x.Id == actor.Id).Select(x => x.ProfilePictureId).SingleAsync());
        Assert.Empty(await db.StoredFiles.AsNoTracking().ToListAsync());
        Assert.Empty(Directory.GetFileSystemEntries(FileRoot));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SetLogo_OnConcurrentWrites_RejectsStaleSlotOrAllowsIndependentSlot(bool separateSlots)
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var system = await CreateSystemAsync(staff);
        var resource = $"/api/game-systems/{system.Id}";
        var gate = new AsyncGate(2);
        _save.BeforeSave = db => db.ChangeTracker.Entries<GameSystem>().Any(entry => entry.Property(x => x.DeletedAt).IsModified)
            ? gate.EnterAsync() : Task.CompletedTask;
        using var logo = Form(Jpeg(), "logo.jpg", "image/jpeg");
        using var second = Form(Jpeg(), "second.jpg", "image/jpeg");

        // Act
        var firstWrite = staff.PostAsync(resource + "/logo", logo);
        var secondWrite = staff.PostAsync(resource + (separateSlots ? "/artwork" : "/logo"), second);
        try
        {
            await gate.Arrived;
        }
        finally
        {
            gate.Release();
        }
        using var first = await firstWrite;
        using var other = await secondWrite;

        // Assert
        var statuses = new[] { first.StatusCode, other.StatusCode }.Order();
        Assert.Equal(new[] { HttpStatusCode.Created, separateSlots ? HttpStatusCode.Created : HttpStatusCode.Conflict }, statuses);
        await using var db = Environment.CreateDbContext();
        var saved = await db.GameSystems.AsNoTracking().SingleAsync();
        Assert.NotNull(saved.LogoId);
        Assert.Equal(separateSlots, saved.ArtworkId.HasValue);
        Assert.NotEqual(saved.LogoId, saved.ArtworkId);
        Assert.Equal(separateSlots ? 2 : 1, await db.StoredFiles.CountAsync());
        Assert.Equal(separateSlots ? 2 : 1, Directory.GetFiles(FileRoot).Length);
    }

    [Fact]
    public async Task ReplaceAttachment_OnRemovalRacingWrite_RejectsStaleWrite()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var system = await CreateSystemAsync(staff);
        var collection = $"/api/game-systems/{system.Id}/attachments";
        using var original = Form(Pdf("original"), "original.pdf", "application/pdf");
        using var first = await staff.PostAsync(collection, original);
        var pdf = await first.Content.ReadFromJsonAsync<StoredFileAttachmentResponse>();
        Assert.NotNull(pdf);
        var path = $"{collection}/{pdf.Id}";
        var gate = new AsyncGate();
        _save.BeforeSave = db => db.ChangeTracker.Entries<StoredFile>().Any(x => x.State == EntityState.Modified)
            ? gate.EnterAsync() : Task.CompletedTask;
        using var replacement = Form(Pdf("replacement"), "replacement.pdf", "application/pdf");

        // Act
        var stale = staff.PutAsync(path, replacement);
        try
        {
            await gate.Arrived;
            using var removal = await staff.DeleteAsync(path);
            Assert.Equal(HttpStatusCode.NoContent, removal.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var rejected = await stale;

        // Assert
        await HttpAssert.ProblemAsync(rejected, HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        Assert.False(await db.StoredFiles.AnyAsync());
        Assert.Empty(Directory.GetFileSystemEntries(FileRoot));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Download_OnMissingBlobDuringChange_ResolvesSameIdAgain(bool removed)
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var system = await CreateSystemAsync(staff);
        var collection = $"/api/game-systems/{system.Id}/attachments";
        using var original = Form(Pdf("original"), "original.pdf", "application/pdf");
        using var first = await staff.PostAsync(collection, original);
        var pdf = await first.Content.ReadFromJsonAsync<StoredFileAttachmentResponse>();
        Assert.NotNull(pdf);
        File.Delete(Assert.Single(Directory.GetFiles(FileRoot)));
        var gate = new AsyncGate();
        var reads = 0;
        _query.BeforeRead = sql => sql.Contains("AS \"DownloadName\"", StringComparison.Ordinal) && Interlocked.Increment(ref reads) == 2
            ? gate.EnterAsync() : Task.CompletedTask;
        var replacement = Pdf("replacement");
        using var form = Form(replacement, "replacement.pdf", "application/pdf");
        var editPath = $"{collection}/{pdf.Id}";

        // Act
        var pending = staff.GetAsync(DownloadPath(pdf.Id));
        try
        {
            await gate.Arrived;
            using var change = removed ? await staff.DeleteAsync(editPath) : await staff.PutAsync(editPath, form);
            Assert.Equal(removed ? HttpStatusCode.NoContent : HttpStatusCode.OK, change.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var download = await pending;

        // Assert
        if (removed)
            await HttpAssert.ProblemAsync(download, HttpStatusCode.NotFound);
        else
        {
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal(replacement, await download.Content.ReadAsByteArrayAsync());
        }
        Assert.Equal(2, reads);
    }

    [Fact]
    public async Task Replace_OnSaveFailureAndCleanupFailure_PreservesTheCommittedVersion()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var system = await CreateSystemAsync(staff);
        var collection = $"/api/game-systems/{system.Id}/attachments";
        var oldBytes = Pdf("prior");
        using var firstForm = Form(oldBytes, "prior.pdf", "application/pdf");
        using var first = await staff.PostAsync(collection, firstForm);
        var path = first.Headers.Location?.OriginalString;
        Assert.NotNull(path);
        var oldPath = Assert.Single(Directory.GetFiles(FileRoot));
        _save.BeforeSave = db => db.ChangeTracker.Entries<StoredFile>().Any()
            ? throw new InvalidOperationException("Attachment save failure fixture.") : Task.CompletedTask;
        var nextBytes = Pdf("replacement");
        using var failedForm = Form(nextBytes, "replacement.pdf", "application/pdf");
        using var committedForm = Form(nextBytes, "replacement.pdf", "application/pdf");

        // Act & Assert
        var attachment = await first.Content.ReadFromJsonAsync<StoredFileAttachmentResponse>();
        Assert.NotNull(attachment);
        var editPath = $"{collection}/{attachment.Id}";
        using var failed = await staff.PutAsync(editPath, failedForm);
        await HttpAssert.ProblemAsync(failed, HttpStatusCode.InternalServerError);
        Assert.Equal(oldBytes, await staff.GetByteArrayAsync(path));
        Assert.Equal(oldPath, Assert.Single(Directory.GetFileSystemEntries(FileRoot)));

        _save.BeforeSave = null;
        File.Delete(oldPath);
        Directory.CreateDirectory(oldPath);
        using var committed = await staff.PutAsync(editPath, committedForm);
        Assert.Equal(HttpStatusCode.OK, committed.StatusCode);
        Assert.Equal(nextBytes, await staff.GetByteArrayAsync(path));
        var currentPath = Assert.Single(Directory.GetFiles(FileRoot));
        File.Delete(currentPath);
        using var missing = await staff.GetAsync(path);
        await HttpAssert.ProblemAsync(missing, HttpStatusCode.InternalServerError);
        Assert.DoesNotContain(FileRoot, await missing.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RequestLogging_OnUploadDownloadAndUnmatchedMultipart_OmitsFileContent()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var system = await CreateSystemAsync(staff);
        var marker = Guid.NewGuid().ToString();
        var collection = $"/api/game-systems/{system.Id}/attachments";
        using var form = Form(Pdf(marker), "file.pdf", "application/pdf");
        using var unmatched = Form(Pdf(marker), "file.pdf", "application/pdf");
        unmatched.Headers.ContentType!.MediaType = "multipart/mixed";
        using var wrongType = new StringContent(marker, Encoding.UTF8, "application/octet-stream");

        // Act
        using var upload = await staff.PostAsync(collection, form);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        using var download = await staff.GetAsync(upload.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        using var notFound = await staff.PostAsync("/api/no-route", unmatched);
        await HttpAssert.ProblemAsync(notFound, HttpStatusCode.NotFound);
        using var unsupported = await staff.PostAsync(collection, wrongType);
        await HttpAssert.ProblemAsync(unsupported, HttpStatusCode.UnsupportedMediaType);

        // Assert
        var logs = Environment.Logs.Entries.Where(x => x.Category == typeof(RequestLoggingMiddleware).FullName).ToArray();
        Assert.Contains(logs, x => x.Message.Contains("Request headers:", StringComparison.Ordinal));
        Assert.Contains(logs, x => x.Message.Contains($"{collection} responded 201", StringComparison.Ordinal));
        Assert.Contains(logs, x => x.Message.Contains($"{upload.Headers.Location} responded 200", StringComparison.Ordinal));
        Assert.Contains(logs, x => x.Message.Contains("/api/no-route responded 404", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, x => x.Message.Contains(marker, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("profile", false)]
    [InlineData("profile", true)]
    [InlineData("logo", false)]
    [InlineData("logo", true)]
    [InlineData("artwork", false)]
    [InlineData("artwork", true)]
    [InlineData("attachment", false)]
    [InlineData("attachment", true)]
    public async Task Replace_OnUnconfirmedCommit_RetainsBlobsAndPreservesDatabaseOutcome(string target, bool committed)
    {
        var actor = await Environment.CreateActorAsync("Moderator");
        using var staff = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        var system = await CreateSystemAsync(staff);
        var pdf = target == "attachment";
        var slot = pdf ? "attachments" : target;
        var route = target == "profile" ? "/api/users/me/profile-picture" : $"/api/game-systems/{system.Id}/{slot}";
        var name = pdf ? "file.pdf" : "picture.jpg";
        var mediaType = pdf ? "application/pdf" : "image/jpeg";
        var previousBytes = pdf ? Pdf("previous") : Jpeg();
        var nextBytes = pdf ? Pdf("next") : Jpeg(Jpeg().Length + 100);
        using var initialForm = Form(previousBytes, name, mediaType);
        using var initial = await staff.PostAsync(route, initialForm);
        Assert.Equal(HttpStatusCode.Created, initial.StatusCode);
        using var initialJson = JsonDocument.Parse(await initial.Content.ReadAsStringAsync());
        var previousId = initialJson.RootElement.GetProperty("id").GetGuid();
        await using var before = Environment.CreateDbContext();
        var previous = await before.StoredFiles.AsNoTracking().SingleAsync();
        using var form = Form(nextBytes, name, mediaType);
        _commit.Fail = !committed;
        _commit.FailAfterCommit = committed;

        using var response = pdf ? await staff.PutAsync($"{route}/{previousId}", form) : await staff.PostAsync(route, form);
        _commit.Fail = false;
        _commit.FailAfterCommit = false;

        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        await using var db = Environment.CreateDbContext();
        var current = await db.StoredFiles.AsNoTracking().SingleAsync();
        if (pdf || !committed)
            Assert.Equal(previous.CreatedAt, current.CreatedAt);
        Assert.Equal(pdf || !committed, previousId == current.Id);
        Assert.Equal(committed, previous.BlobKey != current.BlobKey);
        Assert.Equal(committed ? nextBytes : previousBytes, await staff.GetByteArrayAsync(DownloadPath(current.Id)));
        Guid? pictureId = target switch
        {
            "profile" => await db.Users.Where(user => user.Id == actor.Id).Select(user => user.ProfilePictureId).SingleAsync(),
            "logo" => await db.GameSystems.Select(parent => parent.LogoId).SingleAsync(),
            "artwork" => await db.GameSystems.Select(parent => parent.ArtworkId).SingleAsync(),
            _ => null,
        };
        if (!pdf)
            Assert.Equal(current.Id, pictureId);
        Assert.Equal(2, Directory.GetFiles(FileRoot).Length);
        Assert.True(File.Exists(Path.Combine(FileRoot, previous.BlobKey.ToString("N"))));
        Assert.DoesNotContain(Directory.GetFiles(FileRoot), path => path.EndsWith(".staging", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("profile")]
    [InlineData("logo")]
    [InlineData("artwork")]
    [InlineData("attachment")]
    public async Task Remove_OnCommitFailure_PreservesMetadataAndBytes(string target)
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var system = await CreateSystemAsync(staff);
        var pdf = target == "attachment";
        var slot = pdf ? "attachments" : target;
        var route = target == "profile" ? "/api/users/me/profile-picture" : $"/api/game-systems/{system.Id}/{slot}";
        var bytes = pdf ? Pdf("retained") : Jpeg();
        using var form = Form(bytes, pdf ? "file.pdf" : "picture.jpg", pdf ? "application/pdf" : "image/jpeg");
        using var initial = await staff.PostAsync(route, form);
        Assert.Equal(HttpStatusCode.Created, initial.StatusCode);
        using var json = JsonDocument.Parse(await initial.Content.ReadAsStringAsync());
        var fileId = json.RootElement.GetProperty("id").GetGuid();
        var oldPath = Assert.Single(Directory.GetFiles(FileRoot));
        _commit.Fail = true;

        using var response = await staff.DeleteAsync(pdf ? $"{route}/{fileId}" : route);
        _commit.Fail = false;

        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(fileId, (await db.StoredFiles.AsNoTracking().SingleAsync()).Id);
        Assert.Equal(bytes, await staff.GetByteArrayAsync(DownloadPath(fileId)));
        Assert.Equal(oldPath, Assert.Single(Directory.GetFiles(FileRoot)));
    }

    private static string DownloadPath(Guid fileId) => $"/api/files/{fileId}";

    private static async Task<string> AssertNewPictureAsync(HttpResponseMessage response)
    {
        AssertCacheControl(response);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        AssertFields(json.RootElement, "id");
        var path = DownloadPath(json.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(response.StatusCode == HttpStatusCode.Created ? path : null, response.Headers.Location?.OriginalString);
        return path;
    }

    private static void AssertFields(JsonElement element, params string[] fields) =>
        Assert.Equal(fields, element.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));

    private static void AssertCacheControl(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.Private);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    private static void AssertDownloadCache(HttpResponseMessage response)
    {
        var cache = response.Headers.CacheControl;
        Assert.NotNull(cache);
        Assert.True(cache.Private);
        Assert.True(cache.MustRevalidate);
        Assert.False(cache.NoStore);
        Assert.Equal(TimeSpan.FromHours(1), cache.MaxAge);
        Assert.Contains("Authorization", response.Headers.Vary);
    }

    private static MultipartFormDataContent Form(byte[] bytes, string fileName, string mediaType)
    {
        var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        form.Add(content, "file", fileName);
        return form;
    }

    private static byte[] Pdf(string text, int? length = null)
    {
        var header = Encoding.ASCII.GetBytes($"%PDF-1.4\n%{text}\n");
        string[] objects =
        [
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n",
            "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n",
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 72 72] >>\nendobj\n",
        ];
        string MakeBody(int offset)
        {
            var entries = new StringBuilder("xref\n0 4\n0000000000 65535 f \n");
            foreach (var item in objects)
            {
                entries.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
                offset += item.Length;
            }
            return string.Concat(objects) + entries.ToString()
                + string.Create(CultureInfo.InvariantCulture, $"trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{offset:D10}\n%%EOF\n");
        }

        var bodyLength = MakeBody(header.Length).Length;
        var bytes = new byte[length ?? header.Length + bodyLength];
        var bodyOffset = bytes.Length - bodyLength;
        header.CopyTo(bytes, 0);
        bytes.AsSpan(header.Length, bodyOffset - header.Length).Fill((byte)' ');
        Encoding.ASCII.GetBytes(MakeBody(bodyOffset), bytes.AsSpan(bodyOffset));
        return bytes;
    }

    private static byte[] Jpeg(int? length = null)
    {
        var image = Convert.FromBase64String(
            "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAMCAgICAgMCAgIDAwMDBAYEBAQEBAgGBgUGCQgKCgkICQkKDA8MCgsOCwkJDRENDg8QEBEQCgwSExIQEw8QEBD/2wBDAQMDAwQDBAgEBAgQCwkLEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBD/wAARCAABAAEDAREAAhEBAxEB/8QAFAABAAAAAAAAAAAAAAAAAAAACP/EABQQAQAAAAAAAAAAAAAAAAAAAAD/xAAVAQEBAAAAAAAAAAAAAAAAAAAHCf/EABQRAQAAAAAAAAAAAAAAAAAAAAD/2gAMAwEAAhEDEQA/ADoDFU3/2Q==");
        if (length is null) return image;
        var bytes = new byte[length.Value];
        image.AsSpan(0, 2).CopyTo(bytes);
        var remaining = bytes.Length - image.Length;
        var offset = 2;
        while (remaining != 0)
        {
            var chunk = Math.Min(32768, remaining);
            if (remaining - chunk is 1 or 2 or 3) chunk -= 4;
            bytes[offset] = 0xff;
            bytes[offset + 1] = 0xef;
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(offset + 2), (ushort)(chunk - 2));
            offset += chunk;
            remaining -= chunk;
        }
        image.AsSpan(2).CopyTo(bytes.AsSpan(offset));
        return bytes;
    }

    private static async Task<GameSystemResponse> CreateSystemAsync(HttpClient staff)
    {
        using var created = await staff.PostAsJsonAsync("/api/game-systems",
            new CreateGameSystemRequest { Name = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var system = await created.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(system);
        return system;
    }
}
