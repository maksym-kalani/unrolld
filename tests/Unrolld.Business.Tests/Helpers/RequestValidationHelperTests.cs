using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Game;
using Unrolld.Business.Models.Notifications;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Helpers;

public sealed class RequestValidationHelperTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void ValidateId_OnInvalidIdentifier_ReturnsSafeError(long? id)
    {
        // Act
        var error = Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.ValidateId(id));

        // Assert
        Assert.Equal(StringConstants.InvalidIdentifier, error.Message);
    }

    [Fact]
    public void ValidateId_OnMaximumIdentifier_AcceptsValue()
    {
        // Arrange
        var id = long.MaxValue;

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

    public static TheoryData<string[]> InvalidScheduleWeekdays => new()
    {
        { [] },
        { ["Monday", "Monday"] },
        { ["monday"] },
        { ["1"] },
        { [null!] },
    };

    [Theory]
    [MemberData(nameof(InvalidScheduleWeekdays))]
    public void Validate_OnInvalidScheduleWeekdays_RejectsTheNestedRequest(string[] weekdays)
    {
        // Arrange
        var request = new CreateCampaignRequest
        {
            Name = "Campaign",
            GameId = 11L,
            IsOneshot = false,
            Schedule = new UpdateCampaignScheduleRequest { Weekdays = weekdays },
        };

        // Act & Assert
        Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));
    }

    [Theory]
    [MemberData(nameof(InvalidScheduleWeekdays))]
    public void Validate_OnInvalidConversionWeekdays_RejectsTheRequest(string[] weekdays) =>
        Assert.Throws<BusinessValidationException>(() =>
            RequestValidationHelper.Validate(new ConvertCampaignToRecurringRequest { Weekdays = weekdays }));

    public static TheoryData<NotificationKind, NotificationContext> ValidNotificationContexts => new()
    {
        { NotificationKind.NewFollower, new() { ActorUserId = 11L } },
        { NotificationKind.InvitationReceived, new() { ActorUserId = 11L, CampaignId = 170L, InvitationId = 171L } },
        { NotificationKind.InvitationAccepted, new() { ActorUserId = 11L, CampaignId = 172L, InvitationId = 173L } },
        { NotificationKind.InvitationDeclined, new() { ActorUserId = 11L, CampaignId = 174L, InvitationId = 175L } },
        { NotificationKind.SessionDateChanged, new() { ActorUserId = 11L, CampaignId = 176L, SessionId = 177L } },
        { NotificationKind.SessionCancelled, new() { ActorUserId = 11L, CampaignId = 178L, SessionId = 179L } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = 11L, CampaignId = 180L } },
        { NotificationKind.CampaignParticipantLeft, new() { ActorUserId = 11L, CampaignId = 181L } },
        { NotificationKind.CampaignParticipantRemoved, new() { ActorUserId = 11L, CampaignId = 182L, ParticipantUserId = 20L } },
        { NotificationKind.CampaignMasterChanged, new() { ActorUserId = 11L, CampaignId = 183L, PreviousMasterUserId = 18L, NewMasterUserId = 19L } },
        { NotificationKind.CampaignDaysChanged, new() { ActorUserId = 11L, CampaignId = 183L } },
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
        { NotificationKind.CampaignCompleted, new() { ActorUserId = 11L } },
        { NotificationKind.NewFollower, new() { ActorUserId = 11L, CampaignId = 184L } },
        { NotificationKind.InvitationReceived, new() { ActorUserId = 11L, CampaignId = 185L } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = 11L, CampaignId = 186L, InvitationId = 187L } },
        { NotificationKind.SessionDateChanged, new() { ActorUserId = 11L, CampaignId = 188L } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = 11L, CampaignId = 189L, SessionId = 190L } },
        { NotificationKind.CampaignParticipantRemoved, new() { ActorUserId = 11L, CampaignId = 191L } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = 11L, CampaignId = 192L, ParticipantUserId = 20L } },
        { NotificationKind.CampaignMasterChanged, new() { ActorUserId = 11L, CampaignId = 193L, NewMasterUserId = 19L } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = 11L, CampaignId = 194L, PreviousMasterUserId = 18L } },
        { NotificationKind.CampaignMasterChanged, new() { ActorUserId = 11L, CampaignId = 195L, PreviousMasterUserId = 18L } },
        { NotificationKind.CampaignCompleted, new() { ActorUserId = 11L, CampaignId = 196L, NewMasterUserId = 19L } },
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
        { NotificationKind.CampaignCompleted, new() { ActorUserId = 11L, CampaignId = 0L } },
        { NotificationKind.InvitationReceived, new() { ActorUserId = 11L, CampaignId = 197L, InvitationId = 0L } },
        { NotificationKind.SessionCancelled, new() { ActorUserId = 11L, CampaignId = 198L, SessionId = 0L } },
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
    [InlineData("participant", 0L)]
    [InlineData("participant", -1L)]
    [InlineData("previous", 0L)]
    [InlineData("previous", -1L)]
    [InlineData("new", 0L)]
    [InlineData("new", -1L)]
    public void Validate_OnInvalidNotificationParticipant_ValidatesEachRequiredAccount(string field, long value)
    {
        // Arrange
        var participant = field == "participant";
        var context = new NotificationContext
        {
            ActorUserId = 11L,
            CampaignId = 199L,
            ParticipantUserId = participant ? value : null,
            PreviousMasterUserId = field switch { "participant" => null, "previous" => value, _ => 18L },
            NewMasterUserId = field switch { "participant" => null, "new" => value, _ => 19L },
        };
        var request = NotificationRequest(participant ? NotificationKind.CampaignParticipantRemoved : NotificationKind.CampaignMasterChanged, context);

        // Act
        var error = Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));

        // Assert
        Assert.Equal(StringConstants.InvalidIdentifier, error.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1L)]
    public void Validate_OnInvalidNotificationActor_RejectsContext(long? actorId)
    {
        // Arrange
        var request = NotificationRequest(NotificationKind.NewFollower, new NotificationContext { ActorUserId = actorId });

        // Act & Assert
        Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void Validate_OnInvalidLaterNotificationId_RejectsCompleteSelection(long id)
    {
        // Arrange
        var request = new MarkNotificationsAsSeenRequest { NotificationIds = [1L, id] };

        // Act
        var error = Assert.Throws<BusinessValidationException>(() => RequestValidationHelper.Validate(request));

        // Assert
        Assert.Equal(StringConstants.InvalidIdentifier, error.Message);
    }

    private static CreateNotificationRequest NotificationRequest(NotificationKind kind, NotificationContext context) => new()
    {
        RecipientId = 17L,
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
