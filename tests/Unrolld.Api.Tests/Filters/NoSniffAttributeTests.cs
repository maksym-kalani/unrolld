using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Unrolld.Api.Filters;

namespace Unrolld.Api.Tests.Filters;

public sealed class NoSniffAttributeTests
{
    [Fact]
    public void OnActionExecuting_OnExistingHeader_SetsNoSniff()
    {
        // Arrange
        var http = new DefaultHttpContext();
        http.Response.Headers.XContentTypeOptions = "old-value";
        var context = new ActionExecutingContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()), [], new Dictionary<string, object?>(), new object());
        var sut = new NoSniffAttribute();

        // Act
        sut.OnActionExecuting(context);

        // Assert
        Assert.Equal("nosniff", http.Response.Headers.XContentTypeOptions.ToString());
    }
}
