using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Models.Users;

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
        object request = new CreateGameSystemRequest
        {
            Name = "System",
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
        object request = new UpdateGameSystemRequest
        {
            Name = "System",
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
        RequestValidationHelper.Validate((IReadOnlyList<GameSystemLinkRequest?>?)null);
        RequestValidationHelper.Validate(Array.Empty<GameSystemLinkRequest?>());
    }

    [Fact]
    public void Validate_OnNullOrInvalidLaterLink_RejectsCollection()
    {
        IReadOnlyList<GameSystemLinkRequest?> nullChild = [new() { Name = "Valid", Url = "https://example.test" }, null];
        IReadOnlyList<GameSystemLinkRequest?> invalidLaterChild =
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

    private sealed class ExampleRequest
    {
        [Required(ErrorMessage = "Name is required.")]
        public string? Name { get; init; }

        [Required(ErrorMessage = "Value is required.")]
        public string? Value { get; init; }
    }
}
