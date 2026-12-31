using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Tests.Models.Common;

public class PagedResponseTests
{
    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(1, 20, 1)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]
    public void TotalPages_OnVariousCounts_RoundsUpToFullPages(int totalCount, int pageSize, int expectedTotalPages)
    {
        // Arrange
        var sut = new PagedResponse<int>
        {
            Items = [],
            Page = 1,
            PageSize = pageSize,
            TotalCount = totalCount,
        };

        // Act & Assert
        Assert.Equal(expectedTotalPages, sut.TotalPages);
    }

    [Theory]
    [InlineData(1, 40, true)]
    [InlineData(2, 40, false)]
    [InlineData(1, 0, false)]
    public void HasNextPage_OnPagePosition_ReportsWhetherAnotherPageExists(int page, int totalCount, bool expected)
    {
        // Arrange
        var sut = new PagedResponse<int> { Items = [], Page = page, PageSize = 20, TotalCount = totalCount };

        // Act & Assert
        Assert.Equal(expected, sut.HasNextPage);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void HasPreviousPage_OnPagePosition_ReportsWhetherEarlierPageExists(int page, bool expected)
    {
        // Arrange
        var sut = new PagedResponse<int> { Items = [], Page = page, PageSize = 20, TotalCount = 40 };

        // Act & Assert
        Assert.Equal(expected, sut.HasPreviousPage);
    }
}
