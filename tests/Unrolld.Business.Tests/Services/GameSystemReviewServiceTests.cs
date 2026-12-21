using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.GameSystemReview;
using Unrolld.Business.Services;
using Unrolld.Data;

namespace Unrolld.Business.Tests.Services;

public sealed class GameSystemReviewServiceTests
{
    private readonly GameSystemReviewService sut = new(
        Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>()), Substitute.For<IAuthContext>());

    public static TheoryData<int, string?> InvalidFields => new()
    {
        { 0, "Low" },
        { 6, "High" },
        { 2, null },
        { 3, " \t" },
        { 4, "a\0b" },
        { 5, new string('a', 2001) },
    };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task CreateAsync_OnInvalidFields_RejectsBeforeStorage(int rating, string? text)
    {
        // Arrange
        var request = new CreateGameSystemReviewRequest { Rating = rating, Text = text! };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.CreateAsync(Guid.Empty, request));
    }

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task UpdateAsync_OnInvalidFields_RejectsBeforeStorage(int rating, string? text)
    {
        // Arrange
        var request = new UpdateGameSystemReviewRequest { Rating = rating, Text = text! };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.UpdateAsync(Guid.Empty, Guid.Empty, request));
    }
}
