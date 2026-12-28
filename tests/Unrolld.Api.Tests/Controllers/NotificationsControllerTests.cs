using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;
using Unrolld.Controllers;

namespace Unrolld.Api.Tests.Controllers;

public sealed class NotificationsControllerTests
{
    private readonly INotificationsService service = Substitute.For<INotificationsService>();
    private readonly NotificationsController sut;

    public NotificationsControllerTests()
    {
        sut = new NotificationsController(service);
    }

    [Fact]
    public async Task Query_OnSuccess_ReturnsServiceEnvelope()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var request = new NotificationQueryRequest();
        var expected = new PagedResponse<NotificationResponse>
        {
            Items = [new()
            {
                Id = Guid.NewGuid(),
                Title = "New follower",
                Description = "A user followed you.",
                Kind = "NewFollower",
                Context = new NotificationContext { ActorUserId = "actor" }
            }],
            Page = 1,
            PageSize = 20,
            TotalCount = 1
        };
        service.QueryAsync(request, cancellation.Token).Returns(expected);

        // Act
        var result = await sut.Query(request, cancellation.Token);

        // Assert
        Assert.Same(expected, result.Value);
        await service.Received(1).QueryAsync(request, cancellation.Token);
    }

    [Fact]
    public async Task CountUnseen_OnSuccess_WrapsServiceCount()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        service.CountUnseenAsync(cancellation.Token).Returns(7);

        // Act
        var result = await sut.CountUnseen(cancellation.Token);

        // Assert
        Assert.Equal(7, Assert.IsType<UnseenNotificationCountResponse>(result.Value).Count);
        await service.Received(1).CountUnseenAsync(cancellation.Token);
    }

    [Fact]
    public async Task MarkAsSeen_OnSuccess_ForwardsSelectionAndReturnsNoContent()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var request = new MarkNotificationsAsSeenRequest { NotificationIds = [Guid.NewGuid(), Guid.NewGuid()] };

        // Act
        var result = await sut.MarkAsSeen(request, cancellation.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await service.Received(1).MarkAsSeenAsync(request, cancellation.Token);
    }
}
