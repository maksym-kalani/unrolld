using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Data;
using Unrolld.Data.Entities;
using Xunit.Abstractions;

namespace Unrolld.Business.Tests.Models;

public class RequestFieldInventoryTests(ITestOutputHelper output)
{
    [Fact]
    public void RequestFields_OnInventory_HaveExplicitStorageAndValidationContracts()
    {
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=metadata_only").Options);
        var requests = typeof(RegisterRequest).Assembly.GetTypes()
            .Where(t => t.IsClass && t.Name.EndsWith("Request", StringComparison.Ordinal)).OrderBy(t => t.FullName).ToArray();
        var inventory = new List<object>();
        foreach (var request in requests)
        {
            foreach (var property in request.GetProperties().OrderBy(p => p.Name))
            {
                var storage = StorageFor(request.Name, property.Name);
                var maximum = property.GetCustomAttribute<MaxLengthAttribute>()?.Length
                    ?? property.GetCustomAttribute<StringLengthAttribute>()?.MaximumLength;
                if (property.PropertyType == typeof(string))
                    Assert.NotNull(property.GetCustomAttribute<NoNullByteAttribute>());
                if (property.Name.Contains("Password", StringComparison.Ordinal))
                {
                    var bounds = property.GetCustomAttribute<StringLengthAttribute>();
                    Assert.NotNull(bounds);
                    Assert.Equal(8, bounds.MinimumLength);
                    Assert.Equal(128, bounds.MaximumLength);
                }
                if (property.PropertyType.IsEnum)
                    Assert.NotNull(property.GetCustomAttribute<EnumDataTypeAttribute>());
                var mapped = storage.Select(s =>
                {
                    var modelProperty = context.Model.FindEntityType(s.Entity)!.FindProperty(s.Property)!;
                    if (s.EnforceMaximum)
                        Assert.Equal(modelProperty.GetMaxLength(), maximum);
                    return new
                    {
                        Entity = s.Entity.Name,
                        s.Property,
                        Maximum = modelProperty.GetMaxLength(),
                        StoreType = modelProperty.GetColumnType(),
                        modelProperty.IsNullable,
                        s.EnforceMaximum
                    };
                }).ToArray();
                inventory.Add(new
                {
                    Request = request.Name,
                    Field = property.Name,
                    Type = property.PropertyType.Name,
                    Required = property.IsDefined(typeof(RequiredAttribute)),
                    Maximum = maximum,
                    Minimum = property.GetCustomAttribute<StringLengthAttribute>()?.MinimumLength,
                    NulRejected = property.IsDefined(typeof(NoNullByteAttribute)),
                    Storage = mapped,
                    Rules = property.GetCustomAttributes<ValidationAttribute>().Select(a => a.GetType().Name).ToArray()
                });
            }
        }
        Assert.Equal(15, requests.Length);
        output.WriteLine(JsonSerializer.Serialize(inventory));
    }

    [Fact]
    public void IdentityIds_OnMappedStorage_AreUnboundedTextRatherThanInventedGuidOrLengthRules()
    {
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=metadata_only").Options);
        foreach (var (entity, property) in new[]
        {
            (typeof(AppUser), "Id"), (typeof(UserBan), "UserId"),
            (typeof(UserBan), "BannedByUserId"), (typeof(UserBan), "UnbannedByUserId")
        })
        {
            var mapped = context.Model.FindEntityType(entity)!.FindProperty(property)!;
            Assert.Null(mapped.GetMaxLength());
            Assert.Equal("text", mapped.GetColumnType());
        }
        Assert.Equal("uuid", context.Model.FindEntityType(typeof(GameSystem))!.FindProperty("Id")!.GetColumnType());
    }

    private static (Type Entity, string Property, bool EnforceMaximum)[] StorageFor(string request, string field)
    {
        if (field is "Page" or "PageSize" or "SortBy" or "SortDirection")
            return [];
        return (request, field) switch
        {
            (_, "UserName") => [(typeof(AppUser), "UserName", true), (typeof(AppUser), "NormalizedUserName", true)],
            (_, "Email") => [(typeof(AppUser), "Email", true), (typeof(AppUser), "NormalizedEmail", true)],
            (_, "Password" or "NewPassword" or "CurrentPassword") => [(typeof(AppUser), "PasswordHash", false)],
            ("AssignRoleRequest", "Role") => [(typeof(IdentityRole), "Name", true), (typeof(IdentityRole), "NormalizedName", true)],
            ("UserQueryRequest", "Role") => [(typeof(IdentityRole), "Name", true)],
            ("UserQueryRequest", "Search") => [(typeof(AppUser), "UserName", true), (typeof(AppUser), "Email", true)],
            ("UserQueryRequest", "IsBanned" or "IsDeleted") => [],
            ("CreateGameSystemRequest" or "UpdateGameSystemRequest", "Name" or "Description" or "CoverImageUrl") =>
                [(typeof(GameSystem), field, true)],
            ("GameSystemQueryRequest", "Name") => [(typeof(GameSystem), "Name", false)],
            ("BanUserRequest" or "UnbanUserRequest", "UserId" or "Reason" or "UnbanReason" or "BannedUntil") =>
                [(typeof(UserBan), field, true)],
            ("BanQueryRequest", "TargetUserId") => [(typeof(UserBan), "UserId", true)],
            ("BanQueryRequest", "IssuerUserId") => [(typeof(UserBan), "BannedByUserId", true)],
            ("BanQueryRequest", "ActiveOnly") => [],
            ("RefreshTokenRequest", "RefreshToken") => [(typeof(RefreshToken), "Token", false)],
            ("RefreshTokenRequest", "UserId") => [(typeof(RefreshToken), "UserId", true)],
            ("ResetPasswordRequest", "Token") => [],
            _ => throw new InvalidOperationException($"Missing request-field inventory: {request}.{field}")
        };
    }
}
