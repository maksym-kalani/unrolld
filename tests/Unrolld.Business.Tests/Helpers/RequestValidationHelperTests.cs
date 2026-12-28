using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Models.Game;
using Unrolld.Business.Models.Notifications;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Helpers;

public sealed class RequestValidationHelperTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("id\0")]
    public void ValidateId_OnInvalidIdentifier_ReturnsSafeError(string? id)
    {
        // Act
        var error = Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.ValidateId(id));

        // Assert
        Assert.Equal(StringConstants.InvalidIdentifier, error.Message);
    }

    [Fact]
    public void ValidateId_OnUnboundedNonGuidIdentifier_AcceptsValue()
    {
        // Arrange
        var id = "non-guid-" + new string('x', 1024);

        // Act & Assert
        RequestValidationHelper.ValidateId(id);
    }

    public static TheoryData<string> InvalidNormalizedValues => new() { "canary\0", new string('n', 257) };

    [Theory]
    [MemberData(nameof(InvalidNormalizedValues))]
    public void ValidateNormalizedIdentity_OnInvalidResult_ReturnsSafeError(string normalized)
    {
        // Act
        var error = Assert.Throws<BusinessValidationException>(() =>
            RequestValidationHelper.ValidateNormalizedIdentity(() => normalized, "Email"));

        // Assert
        Assert.Equal(string.Format(null, StringConstants.InvalidNormalizedIdentity, "Email"), error.Message);
    }

    [Fact]
    public void ValidateNormalizedIdentity_OnNormalizationFailure_ReturnsSafeError()
    {
        // Act
        var error = Assert.Throws<BusinessValidationException>(() =>
            RequestValidationHelper.ValidateNormalizedIdentity(() => throw new ArgumentException("private"), "UserName"));

        // Assert
        Assert.Equal(string.Format(null, StringConstants.InvalidNormalizedIdentity, "UserName"), error.Message);
    }

    [Fact]
    public void ValidateNormalizedIdentity_OnMaximumLength_AcceptsValue()
    {
        // Arrange
        var normalized = new string('n', 256);

        // Act & Assert
        RequestValidationHelper.ValidateNormalizedIdentity(() => normalized, "Email");
    }

    [Fact]
    public void Validate_OnProfileLinks_UsesCompleteUrlRule()
    {
        // Arrange
        var request = new ReplaceUserProfileLinksRequest
        {
            Links = [new UserProfileLinkRequest { Label = "Profile", Url = "https://example.test/path" }]
        };

        // Act & Assert
        RequestValidationHelper.Validate(request);
    }

    [Fact]
    public void Validate_OnProfileLinkWithFtpUrl_AcceptsBuiltInUrlRule()
    {
        // Arrange
        var request = new ReplaceUserProfileLinksRequest
        {
            Links = [new UserProfileLinkRequest { Label = "Profile", Url = "ftp://example.test" }]
        };

        // Act & Assert
        RequestValidationHelper.Validate(request);
    }

    [Fact]
    public void Validate_OnNullRequest_ReturnsRequiredError()
    {
        // Act
        var error = Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate((object?)null));

        // Assert
        Assert.Equal(StringConstants.RequestRequired, error.Message);
    }

    [Fact]
    public void Validate_OnFailedAnnotations_ReturnsAllErrors()
    {
        // Arrange
        var request = new ExampleRequest();

        // Act
        var error = Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));

        // Assert
        Assert.Contains("Name is required.", error.Message);
        Assert.Contains("Value is required.", error.Message);
    }

    [Fact]
    public void Validate_OnParentAsObjectWithInvalidLaterLink_RejectsRequest()
    {
        // Arrange
        object request = new CreateGameRequest
        {
            Name = "Game",
            Links =
            [
                new() { Name = "Valid", Url = "https://example.test" },
                new() { Name = "Invalid", Url = "/relative" },
            ],
        };

        // Act & Assert
        Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));
    }

    [Fact]
    public void Validate_OnParentAsObjectWithInvalidLaterUpdateLink_RejectsRequest()
    {
        // Arrange
        object request = new UpdateGameRequest
        {
            Name = "Game",
            Links =
            [
                new() { Name = "Valid", Url = "https://example.test" },
                new() { Name = "Invalid", Url = "/relative" },
            ],
        };

        // Act & Assert
        Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));
    }

    [Fact]
    public void Validate_OnNullOrEmptyLinkCollection_AcceptsValue()
    {
        RequestValidationHelper.Validate((IReadOnlyList<GameLinkRequest?>?)null);
        RequestValidationHelper.Validate(Array.Empty<GameLinkRequest?>());
    }

    [Fact]
    public void Validate_OnNullOrInvalidLaterLink_RejectsCollection()
    {
        IReadOnlyList<GameLinkRequest?> nullChild = [new() { Name = "Valid", Url = "https://example.test" }, null];
        IReadOnlyList<GameLinkRequest?> invalidLaterChild =
        [
            new() { Name = "Valid", Url = "https://example.test" },
            new() { Name = "Invalid", Url = "/relative" },
        ];

        Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(nullChild));
        Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(invalidLaterChild));
    }

    [Fact]
    public void Validate_OnValidRequest_AcceptsValue()
    {
        // Arrange
        var request = new ExampleRequest { Name = "name", Value = "value" };

        // Act & Assert
        RequestValidationHelper.Validate(request);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ValidateNormalizedIdentity_OnAbsentNormalizedValue_AcceptsValue(string? normalized)
    {
        // Act & Assert
        RequestValidationHelper.ValidateNormalizedIdentity(() => normalized, "Email");
    }

    [Theory]
    [InlineData("null", true)]
    [InlineData("empty", true)]
    [InlineData("valid", true)]
    [InlineData("invalid-later", false)]
    public void Validate_OnQueryTags_ValidatesEveryTag(string category, bool accepted)
    {
        // Arrange
        var request = new GameQueryRequest
        {
            Tags = category switch
            {
                "null" => null,
                "empty" => [],
                "valid" => ["First", "Second"],
                _ => ["Valid", "bad\0tag"],
            },
        };

        // Act & Assert
        if (accepted)
            RequestValidationHelper.Validate(request);
        else
            Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));
    }

    [Theory]
    [InlineData("null", true)]
    [InlineData("empty", true)]
    [InlineData("null-child", false)]
    [InlineData("invalid-later", false)]
    public void Validate_OnProfileLinkCollection_ValidatesCompleteCollection(string category, bool accepted)
    {
        // Arrange
        var valid = new UserProfileLinkRequest { Label = "Profile", Url = "https://example.test" };
        var request = new ReplaceUserProfileLinksRequest
        {
            Links = category switch
            {
                "null" => null,
                "empty" => [],
                "null-child" => [valid, null],
                _ => [valid, new() { Label = "Invalid", Url = "/relative" }],
            },
        };

        // Act & Assert
        if (accepted)
            RequestValidationHelper.Validate(request);
        else
            Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));
    }

    public static TheoryData<NotificationKind, NotificationContext> ValidNotificationContexts => new()
    {
        { NotificationKind.NewFollower, new() { ActorUserId = "actor" } },
        { NotificationKind.InvitationReceived, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), InvitationId = Guid.NewGuid() } },
        { NotificationKind.InvitationAccepted, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), InvitationId = Guid.NewGuid() } },
        { NotificationKind.InvitationDeclined, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), InvitationId = Guid.NewGuid() } },
        { NotificationKind.SessionDateChanged, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), SessionId = Guid.NewGuid() } },
        { NotificationKind.SessionCancelled, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), SessionId = Guid.NewGuid() } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid() } },
        { NotificationKind.CampaignParticipantLeft, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid() } },
        { NotificationKind.CampaignParticipantRemoved, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), ParticipantUserId = "participant" } },
        { NotificationKind.CampaignMasterChanged, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), PreviousMasterUserId = "previous", NewMasterUserId = "new" } },
    };

    [Theory]
    [MemberData(nameof(ValidNotificationContexts))]
    public void Validate_OnMatchingNotificationContext_AcceptsKindSpecificFields(NotificationKind kind, NotificationContext context)
    {
        // Arrange
        var request = NotificationRequest(kind, context);

        // Act & Assert
        RequestValidationHelper.Validate(request);
    }

    public static TheoryData<NotificationKind, NotificationContext> MismatchedNotificationContexts => new()
    {
        { NotificationKind.CampaignCompleted, new() { ActorUserId = "actor" } },
        { NotificationKind.NewFollower, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid() } },
        { NotificationKind.InvitationReceived, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid() } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), InvitationId = Guid.NewGuid() } },
        { NotificationKind.SessionDateChanged, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid() } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), SessionId = Guid.NewGuid() } },
        { NotificationKind.CampaignParticipantRemoved, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid() } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), ParticipantUserId = "participant" } },
        { NotificationKind.CampaignMasterChanged, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), NewMasterUserId = "new" } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), PreviousMasterUserId = "previous" } },
        { NotificationKind.CampaignMasterChanged, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), PreviousMasterUserId = "previous" } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), NewMasterUserId = "new" } },
    };

    [Theory]
    [MemberData(nameof(MismatchedNotificationContexts))]
    public void Validate_OnMismatchedNotificationContext_ReturnsContextError(NotificationKind kind, NotificationContext context)
    {
        // Arrange
        var request = NotificationRequest(kind, context);

        // Act
        var error = Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));

        // Assert
        Assert.Equal(StringConstants.InvalidNotificationContext, error.Message);
    }

    public static TheoryData<NotificationKind, NotificationContext> EmptyNotificationIds => new()
    {
        { NotificationKind.CampaignCompleted, new() { ActorUserId = "actor", CampaignId = Guid.Empty } },
        { NotificationKind.InvitationReceived, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), InvitationId = Guid.Empty } },
        { NotificationKind.SessionCancelled, new() { ActorUserId = "actor", CampaignId = Guid.NewGuid(), SessionId = Guid.Empty } },
    };

    [Theory]
    [MemberData(nameof(EmptyNotificationIds))]
    public void Validate_OnEmptyNotificationId_ReturnsIdentifierError(NotificationKind kind, NotificationContext context)
    {
        // Arrange
        var request = NotificationRequest(kind, context);

        // Act
        var error = Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));

        // Assert
        Assert.Equal(StringConstants.InvalidIdentifier, error.Message);
    }

    [Theory]
    [InlineData("participant", " ")]
    [InlineData("participant", "id\0")]
    [InlineData("previous", " ")]
    [InlineData("previous", "id\0")]
    [InlineData("new", " ")]
    [InlineData("new", "id\0")]
    public void Validate_OnInvalidNotificationParticipant_ValidatesEachRequiredAccount(string field, string value)
    {
        // Arrange
        var participant = field == "participant";
        var context = new NotificationContext
        {
            ActorUserId = "actor",
            CampaignId = Guid.NewGuid(),
            ParticipantUserId = participant ? value : null,
            PreviousMasterUserId = field switch { "participant" => null, "previous" => value, _ => "previous" },
            NewMasterUserId = field switch { "participant" => null, "new" => value, _ => "new" },
        };
        var request = NotificationRequest(participant ? NotificationKind.CampaignParticipantRemoved : NotificationKind.CampaignMasterChanged, context);

        // Act
        var error = Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));

        // Assert
        Assert.Equal(StringConstants.InvalidIdentifier, error.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("actor\0")]
    public void Validate_OnInvalidNotificationActor_RejectsContext(string? actorId)
    {
        // Arrange
        var request = NotificationRequest(NotificationKind.NewFollower, new NotificationContext { ActorUserId = actorId });

        // Act & Assert
        Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));
    }

    private static CreateNotificationRequest NotificationRequest(NotificationKind kind, NotificationContext context) => new()
    {
        RecipientId = "recipient",
        Title = "Title",
        Description = "Description",
        Kind = kind,
        Context = context,
    };

    private sealed class ExampleRequest
    {
        [Required(ErrorMessage = "Name is required.")]
        public string? Name { get; init; }

        [Required(ErrorMessage = "Value is required.")]
        public string? Value { get; init; }
    }
}
