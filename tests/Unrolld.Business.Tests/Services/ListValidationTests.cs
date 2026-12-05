using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Models.Users;
using Unrolld.Business.Services;
using Unrolld.Data;

namespace Unrolld.Business.Tests.Services;

public class ListValidationTests
{
    public static IEnumerable<object[]> InvalidRequests()
    {
        foreach (var type in new[] { typeof(GameSystemQueryRequest), typeof(UserQueryRequest), typeof(BanQueryRequest) })
        {
            foreach (var (field, value) in new (string, object)[]
            {
                ("Page", 0), ("Page", -1), ("PageSize", 0), ("PageSize", 101),
                ("SortDirection", (SortDirection)42), ("SortBy", "Name\0")
            })
            {
                var request = (PagedRequest)Activator.CreateInstance(type)!;
                type.GetProperty(field)!.SetValue(request, value);
                yield return [request];
            }
        }
        yield return [new GameSystemQueryRequest { Name = "name\0" }];
        yield return [new UserQueryRequest { Search = "name\0" }];
        yield return [new UserQueryRequest { Role = "User\0" }];
        yield return [new UserQueryRequest { Search = new string('s', 257) }];
        yield return [new UserQueryRequest { Role = new string('r', 257) }];
        yield return [new BanQueryRequest { TargetUserId = "id\0" }];
        yield return [new BanQueryRequest { IssuerUserId = "id\0" }];
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task QueryAsync_OnInvalidInput_RejectsBeforeProviderExecution(PagedRequest request)
    {
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await context.DisposeAsync();

        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
        await Assert.ThrowsAsync<BusinessValidationException>(() => QueryAsync(context, request));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 100)]
    [InlineData(int.MaxValue, 1)]
    public async Task QueryAsync_OnValidPageBounds_PreservesPageMetadata(int page, int size)
    {
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var result = await new GameSystemService(context, NullLogger<GameSystemService>.Instance)
            .GetAllAsync(new GameSystemQueryRequest { Page = page, PageSize = size });
        Assert.Equal(page, result.Page);
        Assert.Equal(size, result.PageSize);
    }

    [Fact]
    public async Task QueryAsync_OnLongNonstoredCatalogSearch_AcceptsWithoutTruncation()
    {
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var request = new GameSystemQueryRequest { Name = new string('x', 2001) };
        var result = await new GameSystemService(context, NullLogger<GameSystemService>.Instance).GetAllAsync(request);
        Assert.Empty(result.Items);
        Assert.Equal(2001, request.Name.Length);
        Assert.Equal(1, result.Page);
        Assert.Equal(20, result.PageSize);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(" PATH ", "% path %")]
    [InlineData(" path ", "% path %")]
    [InlineData("PATH", "%path%")]
    public async Task QueryAsync_OnOptionalNameSearch_AcceptsUnchangedInputWithExpectedPattern(string? search, string? expectedPattern)
    {
        // Arrange
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var request = new GameSystemQueryRequest { Name = search };
        Assert.True(Validator.TryValidateObject(request, new ValidationContext(request), [], true));

        // Act
        var result = await new GameSystemService(context, NullLogger<GameSystemService>.Instance).GetAllAsync(request);

        // Assert
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(search, request.Name);
        Assert.Equal(expectedPattern, PostgresLikePattern.ForLiteralSubstring(request.Name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(" user ")]
    [InlineData("UnrecognizedRole")]
    public async Task QueryAsync_OnOptionalRoleFilter_PreservesExactRoleWithoutAllowlist(string? role)
    {
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var request = new UserQueryRequest { Role = role, Search = new string('s', 256) };

        var result = await new UsersService(context, null!, null!, NullLogger<UsersService>.Instance).QueryAsync(request);

        Assert.Empty(result.Items);
        Assert.Equal(role, request.Role);
        request.Role = new string('r', 256);
        await new UsersService(context, null!, null!, NullLogger<UsersService>.Instance).QueryAsync(request);
    }

    [Fact]
    public async Task QueryAsync_OnUnboundedOptionalHistoryIds_DoesNotInventGuidOrLengthLimits()
    {
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var request = new BanQueryRequest
        {
            TargetUserId = " " + new string('t', 1000) + " ",
            IssuerUserId = "not-a-guid"
        };

        var result = await new BansService(null!, context, NullLogger<BansService>.Instance, null!).QueryAsync(request);

        Assert.Empty(result.Items);
        Assert.Equal(" " + new string('t', 1000) + " ", request.TargetUserId);
        Assert.Equal("not-a-guid", request.IssuerUserId);
    }

    private static async Task QueryAsync(AppDbContext context, PagedRequest request)
    {
        switch (request)
        {
            case GameSystemQueryRequest catalog:
                await new GameSystemService(context, NullLogger<GameSystemService>.Instance).GetAllAsync(catalog);
                break;
            case UserQueryRequest users:
                await new UsersService(context, null!, null!, NullLogger<UsersService>.Instance).QueryAsync(users);
                break;
            case BanQueryRequest bans:
                await new BansService(null!, context, NullLogger<BansService>.Instance, null!).QueryAsync(bans);
                break;
        }
    }
}
