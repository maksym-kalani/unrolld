using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Unrolld.Business.Models.Users;

namespace Unrolld.Business.Tests.Models.Users;

public sealed class UserQueryRequestTests
{
    [Fact]
    public void Serialize_OnOrdinaryRequest_ContainsOnlyPublicControls()
    {
        // Arrange
        var sut = new UserQueryRequest { Search = "name" };

        // Act
        var json = JsonSerializer.SerializeToElement(sut);

        // Assert
        string[] keys = ["Page", "PageSize", "Search", "SortBy", "SortDirection"];
        Assert.Equal(keys,
            json.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("  ", true)]
    [InlineData("name\0", false)]
    public void Validate_OnSearch_RejectsNullBytesWithoutTrimming(string search, bool expected)
    {
        // Arrange
        var sut = new UserQueryRequest { Search = search };

        // Act
        bool valid = Validator.TryValidateObject(sut, new ValidationContext(sut), [], true);

        // Assert
        Assert.Equal(expected, valid);
        Assert.Equal(search, sut.Search);
    }
}
