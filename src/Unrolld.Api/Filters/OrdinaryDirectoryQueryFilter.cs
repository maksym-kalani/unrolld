using Microsoft.AspNetCore.Mvc.Filters;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;

namespace Unrolld.Api.Filters;

public sealed class OrdinaryDirectoryQueryFilter : IResourceFilter
{
    private static readonly HashSet<string> ProtectedFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Email", "NormalizedEmail", "EmailConfirmed", "Role", "Roles", "RoleId", "RoleIds", "RoleName",
        "IsBanned", "Banned", "BannedAt", "BannedUntil", "IncludeBanned", "IsDeleted", "Deleted",
        "DeletedAt", "IncludeDeleted", "DeletedOnly", "Status", "AccountStatus", "BanStatus", "DeletionStatus",
        "IsActive", "ActiveOnly", "Service", "Services", "ServiceId", "ServiceIds", "ServiceName",
        "ServiceFilter", "ServiceFilters", "IsService", "IsServiceAccount", "ServiceAccount",
        "IsStaff", "IsAdmin", "UserRoles", "UserBans", "LockoutEnd", "LockoutEnabled", "IsLockedOut",
        "AccessFailedCount", "PhoneNumber", "PhoneNumberConfirmed", "TwoFactorEnabled", "PasswordHash",
        "SecurityStamp", "ConcurrencyStamp", "NormalizedUserName",
    };

    /// <inheritdoc />
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        foreach (var (key, values) in context.HttpContext.Request.Query)
        {
            var fields = key.Split(['.', '[', ']'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (fields.Any(ProtectedFields.Contains)
                || (fields.Contains("SortBy", StringComparer.OrdinalIgnoreCase)
                    && values.Any(value => value is not null && ProtectedFields.Contains(value.Trim()))))
                throw new AuthorizationException(StringConstants.InsufficientPermissions);
        }
    }

    /// <inheritdoc />
    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
