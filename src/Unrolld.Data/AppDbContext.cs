using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Unrolld.Data.Entities;

namespace Unrolld.Data;

public class AppDbContext : IdentityDbContext<User, IdentityRole, string, IdentityUserClaim<string>, AppUserRole,
    IdentityUserLogin<string>, IdentityRoleClaim<string>, IdentityUserToken<string>>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Game> Games => Set<Game>();
    public DbSet<GameLink> GameLinks => Set<GameLink>();
    public DbSet<GameTag> GameTags => Set<GameTag>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<CampaignCharacter> CampaignCharacters => Set<CampaignCharacter>();
    public DbSet<CampaignCharacterActivityPeriod> CampaignCharacterActivityPeriods => Set<CampaignCharacterActivityPeriod>();
    public DbSet<CampaignInvitation> CampaignInvitations => Set<CampaignInvitation>();
    public DbSet<CampaignParticipant> CampaignParticipants => Set<CampaignParticipant>();
    public DbSet<CampaignParticipationPeriod> CampaignParticipationPeriods => Set<CampaignParticipationPeriod>();
    public DbSet<CampaignMasterAssignment> CampaignMasterAssignments => Set<CampaignMasterAssignment>();
    public DbSet<CampaignCompletion> CampaignCompletions => Set<CampaignCompletion>();
    public DbSet<CampaignLifecycleChange> CampaignLifecycleChanges => Set<CampaignLifecycleChange>();
    public DbSet<CampaignSession> CampaignSessions => Set<CampaignSession>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserBan> UserBans => Set<UserBan>();
    public DbSet<UserProfileLink> UserProfileLinks => Set<UserProfileLink>();
    public DbSet<UserFavoriteGame> UserFavoriteGames => Set<UserFavoriteGame>();
    public DbSet<UserFollow> UserFollows => Set<UserFollow>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<Notification> Notifications => Set<Notification>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
