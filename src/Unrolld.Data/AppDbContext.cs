using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Unrolld.Data.Entities;

namespace Unrolld.Data;

public class AppDbContext : IdentityDbContext<AppUser, IdentityRole, string, IdentityUserClaim<string>, AppUserRole,
    IdentityUserLogin<string>, IdentityRoleClaim<string>, IdentityUserToken<string>>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<GameSystem> GameSystems => Set<GameSystem>();
    public DbSet<GameSystemLink> GameSystemLinks => Set<GameSystemLink>();
    public DbSet<GameSystemTag> GameSystemTags => Set<GameSystemTag>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserBan> UserBans => Set<UserBan>();
    public DbSet<UserProfileLink> UserProfileLinks => Set<UserProfileLink>();
    public DbSet<UserFavoriteGameSystem> UserFavoriteGameSystems => Set<UserFavoriteGameSystem>();
    public DbSet<GameSystemReview> GameSystemReviews => Set<GameSystemReview>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
