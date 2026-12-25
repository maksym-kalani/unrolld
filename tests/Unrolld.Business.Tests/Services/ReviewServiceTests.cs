using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Review;
using Unrolld.Business.Services;
using Unrolld.Data;

namespace Unrolld.Business.Tests.Services;

public sealed class ReviewServiceTests
{
    private readonly ReviewService sut = new(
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
        var request = new CreateReviewRequest { GameSystemId = Guid.NewGuid(), Rating = rating, Text = text! };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.CreateAsync(request));
    }

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task UpdateAsync_OnInvalidFields_RejectsBeforeStorage(int rating, string? text)
    {
        // Arrange
        var request = new UpdateReviewRequest { Rating = rating, Text = text! };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.UpdateAsync(Guid.Empty, request));
    }
}
