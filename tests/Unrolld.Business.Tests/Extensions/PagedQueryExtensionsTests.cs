using System.Linq.Expressions;
using NSubstitute;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Extensions;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Services;

namespace Unrolld.Business.Tests.Extensions;

public sealed class PagedQueryExtensionsTests
{
    private readonly SortMap<string> sortMap = new SortMap<string>("Name", SortDirection.Asc, name => name)
        .Add("Name", name => name);

    [Fact]
    public async Task ToPagedResponseAsync_OnOffsetOverflow_ReturnsValidationError()
    {
        // Arrange
        var query = Array.Empty<string>().AsQueryable();
        var request = new PagedRequest { Page = int.MaxValue, PageSize = PagedRequest.MaxPageSize };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() =>
            query.ToPagedResponseAsync(request, sortMap, name => name, CancellationToken.None));

        // Assert
        Assert.Equal(StringConstants.PageTooLarge, error.Message);
    }

    [Fact]
    public async Task ToPagedResponseAsync_OnUnknownSortField_ReturnsValidationError()
    {
        // Arrange
        var query = Array.Empty<string>().AsQueryable();
        var request = new PagedRequest { SortBy = "Unsupported" };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() =>
            query.ToPagedResponseAsync(request, sortMap, name => name, CancellationToken.None));

        // Assert
        Assert.Contains("Unsupported", error.Message);
    }

    [Theory]
    [InlineData(null, SortDirection.Desc, "OrderBy")]
    [InlineData("Name", SortDirection.Asc, "OrderBy")]
    [InlineData("Name", SortDirection.Desc, "OrderByDescending")]
    public async Task ToPagedResponseAsync_OnSelectedRows_MapsEveryItemAndUsesRequestedOrDefaultSort(string? field, SortDirection direction, string expectedOrder)
    {
        // Arrange
        var query = new MockQuery<string>("first", "second");
        query.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(9));
        var request = new PagedRequest { Page = 2, PageSize = 3, SortBy = field, SortDirection = direction };
        using var cancellation = new CancellationTokenSource();
        string[] expected = ["mapped:first", "mapped:second"];

        // Act
        var result = await query.Rows.ToPagedResponseAsync(request, sortMap, value => "mapped:" + value, cancellation.Token);

        // Assert
        Assert.Equal((2, 3, 9), (result.Page, result.PageSize, result.TotalCount));
        Assert.Equal(expected, result.Items);
        query.Provider.Received(1).CreateQuery<string>(Arg.Is<Expression>(expression => expression is MethodCallExpression && ((MethodCallExpression)expression).Method.Name == expectedOrder));
        await query.Provider.Received(1).ExecuteAsync<Task<int>>(Arg.Any<Expression>(), cancellation.Token);
    }

    [Fact]
    public async Task ToPagedResponseAsync_OnEmptyProjectedRows_ReturnsEmptyPageWithoutCallingMapper()
    {
        // Arrange
        var query = new MockQuery<string>();
        query.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(0));
        var mapped = Substitute.For<Func<string, string>>();
        Expression<Func<string, string>> projection = value => value;

        // Act
        var result = await query.Rows.ToPagedResponseAsync(new PagedRequest(), sortMap, projection, mapped, CancellationToken.None);

        // Assert
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
        mapped.DidNotReceive()(Arg.Any<string>());
    }
}
