using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Controllers;

namespace Unrolld.Api.Tests.Controllers;

public sealed class CampaignsControllerTests
{
    private readonly ICampaignService service = Substitute.For<ICampaignService>();
    private readonly CampaignsController sut;

    public CampaignsControllerTests()
    {
        sut = new CampaignsController(service);
    }

    [Fact]
    public async Task Create_OnSuccess_ReturnsCreatedItemAndFilteredQueryRoute()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var request = new CreateCampaignRequest { Name = "Campaign", GameId = Guid.NewGuid(), IsOneshot = true };
        var expected = new CampaignResponse { Id = Guid.NewGuid(), Name = "Campaign", CreatorUserId = "creator", UserIds = ["creator"] };
        service.CreateAsync(request, cancellation.Token).Returns(expected);

        // Act
        var result = await sut.Create(request, cancellation.Token);

        // Assert
        var created = Assert.IsType<CreatedAtActionResult>(result.Result);
        Assert.Equal(nameof(CampaignsController.Query), created.ActionName);
        Assert.Equal(expected.Id, created.RouteValues!["id"]);
        Assert.Same(expected, created.Value);
        await service.Received(1).CreateAsync(request, cancellation.Token);
    }

    [Fact]
    public async Task Query_OnSuccess_ReturnsServiceEnvelope()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var request = new CampaignQueryRequest();
        var expected = new PagedResponse<CampaignResponse>
        {
            Items = [new() { Id = Guid.NewGuid(), Name = "Campaign", CreatorUserId = "creator", UserIds = ["creator"] }],
            Page = 2,
            PageSize = 10,
            TotalCount = 11
        };
        service.QueryAsync(request, cancellation.Token).Returns(expected);

        // Act
        var result = await sut.Query(request, cancellation.Token);

        // Assert
        Assert.Same(expected, result.Value);
        await service.Received(1).QueryAsync(request, cancellation.Token);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetHistory_OnServiceResult_ReturnsPageOrNotFound(bool found)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var id = Guid.NewGuid();
        var request = new CampaignHistoryQueryRequest { Page = 2 };
        var expected = found ? new PagedResponse<CampaignHistoryItem>
        {
            Items = [],
            Page = request.Page,
            PageSize = request.PageSize,
            TotalCount = 3,
        } : null;
        service.GetHistoryAsync(id, request, cancellation.Token).Returns(expected);

        // Act
        var result = await sut.GetHistory(id, request, cancellation.Token);

        // Assert
        if (found)
            Assert.Same(expected, result.Value);
        else
            Assert.IsType<NotFoundResult>(result.Result);
        await service.Received(1).GetHistoryAsync(id, request, cancellation.Token);
    }
}
