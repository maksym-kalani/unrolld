using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AspNetRoles",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                NormalizedName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetRoles", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "AspNetRoleClaims",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                RoleId = table.Column<long>(type: "bigint", nullable: false),
                ClaimType = table.Column<string>(type: "text", nullable: true),
                ClaimValue = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetRoleClaims", x => x.Id);
                table.ForeignKey(
                    name: "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "AspNetRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserClaims",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                UserId = table.Column<long>(type: "bigint", nullable: false),
                ClaimType = table.Column<string>(type: "text", nullable: true),
                ClaimValue = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserLogins",
            columns: table => new
            {
                LoginProvider = table.Column<string>(type: "text", nullable: false),
                ProviderKey = table.Column<string>(type: "text", nullable: false),
                ProviderDisplayName = table.Column<string>(type: "text", nullable: true),
                UserId = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserRoles",
            columns: table => new
            {
                UserId = table.Column<long>(type: "bigint", nullable: false),
                RoleId = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserRoles", x => new { x.UserId, x.RoleId });
                table.ForeignKey(
                    name: "FK_AspNetUserRoles_AspNetRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "AspNetRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUsers",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ProfilePictureId = table.Column<long>(type: "bigint", nullable: true),
                DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                UserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                NormalizedUserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                NormalizedEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                EmailConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                PasswordHash = table.Column<string>(type: "text", nullable: true),
                SecurityStamp = table.Column<string>(type: "text", nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "text", nullable: true),
                PhoneNumber = table.Column<string>(type: "text", nullable: true),
                PhoneNumberConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                TwoFactorEnabled = table.Column<bool>(type: "boolean", nullable: false),
                LockoutEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LockoutEnabled = table.Column<bool>(type: "boolean", nullable: false),
                AccessFailedCount = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUsers", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserTokens",
            columns: table => new
            {
                UserId = table.Column<long>(type: "bigint", nullable: false),
                LoginProvider = table.Column<string>(type: "text", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                Value = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                table.ForeignKey(
                    name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Notifications",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                RecipientId = table.Column<long>(type: "bigint", nullable: false),
                Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                Kind = table.Column<string>(type: "character varying(26)", maxLength: 26, nullable: false),
                ActorUserId = table.Column<long>(type: "bigint", nullable: true),
                ParticipantUserId = table.Column<long>(type: "bigint", nullable: true),
                PreviousMasterUserId = table.Column<long>(type: "bigint", nullable: true),
                NewMasterUserId = table.Column<long>(type: "bigint", nullable: true),
                CampaignId = table.Column<long>(type: "bigint", nullable: true),
                InvitationId = table.Column<long>(type: "bigint", nullable: true),
                SessionId = table.Column<long>(type: "bigint", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                SeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Notifications", x => x.Id);
                table.ForeignKey(
                    name: "FK_Notifications_AspNetUsers_RecipientId",
                    column: x => x.RecipientId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "RefreshTokens",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                Token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                RevokedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                RevokeReason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                UserId = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefreshTokens", x => x.Id);
                table.ForeignKey(
                    name: "FK_RefreshTokens_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "UserBans",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                UserId = table.Column<long>(type: "bigint", nullable: false),
                BannedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                BannedUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                BannedByUserId = table.Column<long>(type: "bigint", nullable: true),
                UnbannedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                UnbannedByUserId = table.Column<long>(type: "bigint", nullable: true),
                UnbanReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserBans", x => x.Id);
                table.ForeignKey(
                    name: "FK_UserBans_AspNetUsers_BannedByUserId",
                    column: x => x.BannedByUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_UserBans_AspNetUsers_UnbannedByUserId",
                    column: x => x.UnbannedByUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_UserBans_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "UserFollows",
            columns: table => new
            {
                FollowerId = table.Column<long>(type: "bigint", nullable: false),
                FollowedId = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserFollows", x => new { x.FollowerId, x.FollowedId });
                table.ForeignKey(
                    name: "FK_UserFollows_AspNetUsers_FollowedId",
                    column: x => x.FollowedId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_UserFollows_AspNetUsers_FollowerId",
                    column: x => x.FollowerId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "UserProfileLinks",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                UserId = table.Column<long>(type: "bigint", nullable: false),
                Label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                Position = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserProfileLinks", x => x.Id);
                table.ForeignKey(
                    name: "FK_UserProfileLinks_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CampaignCharacterActivityPeriods",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                CharacterId = table.Column<long>(type: "bigint", nullable: false),
                StartedOn = table.Column<DateOnly>(type: "date", nullable: false),
                StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignCharacterActivityPeriods", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "CampaignCharacters",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                CampaignParticipantId = table.Column<long>(type: "bigint", nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                PictureId = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignCharacters", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "CampaignCompletions",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                CampaignId = table.Column<long>(type: "bigint", nullable: false),
                ActorUserId = table.Column<long>(type: "bigint", nullable: false),
                CompletedOn = table.Column<DateOnly>(type: "date", nullable: false),
                RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                PreviousStatus = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                Cause = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignCompletions", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignCompletions_AspNetUsers_ActorUserId",
                    column: x => x.ActorUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CampaignInvitations",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                CampaignId = table.Column<long>(type: "bigint", nullable: false),
                SenderUserId = table.Column<long>(type: "bigint", nullable: false),
                RecipientUserId = table.Column<long>(type: "bigint", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Decision = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignInvitations", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignInvitations_AspNetUsers_RecipientUserId",
                    column: x => x.RecipientUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignInvitations_AspNetUsers_SenderUserId",
                    column: x => x.SenderUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CampaignLifecycleChanges",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                CampaignId = table.Column<long>(type: "bigint", nullable: false),
                Kind = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                ActorUserId = table.Column<long>(type: "bigint", nullable: false),
                EffectiveOn = table.Column<DateOnly>(type: "date", nullable: false),
                RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                PreviousIsOneshot = table.Column<bool>(type: "boolean", nullable: true),
                NewIsOneshot = table.Column<bool>(type: "boolean", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignLifecycleChanges", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignLifecycleChanges_AspNetUsers_ActorUserId",
                    column: x => x.ActorUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CampaignMasterAssignments",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                CampaignId = table.Column<long>(type: "bigint", nullable: false),
                UserId = table.Column<long>(type: "bigint", nullable: false),
                StartedOn = table.Column<DateOnly>(type: "date", nullable: false),
                StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                StartedByUserId = table.Column<long>(type: "bigint", nullable: false),
                StartCause = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                PreviousAssignmentId = table.Column<long>(type: "bigint", nullable: true),
                EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                EndedByUserId = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignMasterAssignments", x => x.Id);
                table.UniqueConstraint("AK_CampaignMasterAssignments_CampaignId_Id", x => new { x.CampaignId, x.Id });
                table.ForeignKey(
                    name: "FK_CampaignMasterAssignments_AspNetUsers_EndedByUserId",
                    column: x => x.EndedByUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignMasterAssignments_AspNetUsers_StartedByUserId",
                    column: x => x.StartedByUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignMasterAssignments_CampaignMasterAssignments_Campaig~",
                    columns: x => new { x.CampaignId, x.PreviousAssignmentId },
                    principalTable: "CampaignMasterAssignments",
                    principalColumns: ["CampaignId", "Id"],
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CampaignParticipants",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                CampaignId = table.Column<long>(type: "bigint", nullable: false),
                UserId = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignParticipants", x => x.Id);
                table.UniqueConstraint("AK_CampaignParticipants_CampaignId_UserId", x => new { x.CampaignId, x.UserId });
                table.ForeignKey(
                    name: "FK_CampaignParticipants_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CampaignParticipationPeriods",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                ParticipantId = table.Column<long>(type: "bigint", nullable: false),
                StartedOn = table.Column<DateOnly>(type: "date", nullable: false),
                StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                StartedByUserId = table.Column<long>(type: "bigint", nullable: false),
                StartCause = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                EndedByUserId = table.Column<long>(type: "bigint", nullable: true),
                EndCause = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignParticipationPeriods", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignParticipationPeriods_AspNetUsers_EndedByUserId",
                    column: x => x.EndedByUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignParticipationPeriods_AspNetUsers_StartedByUserId",
                    column: x => x.StartedByUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignParticipationPeriods_CampaignParticipants_Participa~",
                    column: x => x.ParticipantId,
                    principalTable: "CampaignParticipants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Campaigns",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                GameId = table.Column<long>(type: "bigint", nullable: false),
                CreatorUserId = table.Column<long>(type: "bigint", nullable: false),
                IsOneshot = table.Column<bool>(type: "boolean", nullable: false),
                Status = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Campaigns", x => x.Id);
                table.ForeignKey(
                    name: "FK_Campaigns_AspNetUsers_CreatorUserId",
                    column: x => x.CreatorUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CampaignSessions",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                CampaignId = table.Column<long>(type: "bigint", nullable: false),
                Date = table.Column<DateOnly>(type: "date", nullable: true),
                IsNotHeld = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignSessions", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignSessions_Campaigns_CampaignId",
                    column: x => x.CampaignId,
                    principalTable: "Campaigns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "GameLinks",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                GameId = table.Column<long>(type: "bigint", nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GameLinks", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Games",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: true),
                LogoId = table.Column<long>(type: "bigint", nullable: true),
                ArtworkId = table.Column<long>(type: "bigint", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Games", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "GameTags",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                GameId = table.Column<long>(type: "bigint", nullable: false),
                Value = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "C")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GameTags", x => x.Id);
                table.ForeignKey(
                    name: "FK_GameTags_Games_GameId",
                    column: x => x.GameId,
                    principalTable: "Games",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Reviews",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                GameId = table.Column<long>(type: "bigint", nullable: false),
                AuthorId = table.Column<long>(type: "bigint", nullable: false),
                Rating = table.Column<int>(type: "integer", nullable: false),
                Text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Reviews", x => x.Id);
                table.ForeignKey(
                    name: "FK_Reviews_AspNetUsers_AuthorId",
                    column: x => x.AuthorId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Reviews_Games_GameId",
                    column: x => x.GameId,
                    principalTable: "Games",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "StoredFiles",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                GameId = table.Column<long>(type: "bigint", nullable: true),
                UploaderId = table.Column<long>(type: "bigint", nullable: false),
                BlobKey = table.Column<Guid>(type: "uuid", nullable: false),
                FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                MediaType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Size = table.Column<long>(type: "bigint", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StoredFiles", x => x.Id);
                table.CheckConstraint("CK_StoredFiles_ParentKind", "(\"Kind\" = 'Picture' AND \"GameId\" IS NULL) OR (\"Kind\" = 'Attachment' AND \"GameId\" IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_StoredFiles_AspNetUsers_UploaderId",
                    column: x => x.UploaderId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_StoredFiles_Games_GameId",
                    column: x => x.GameId,
                    principalTable: "Games",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "UserFavoriteGames",
            columns: table => new
            {
                UserId = table.Column<long>(type: "bigint", nullable: false),
                GameId = table.Column<long>(type: "bigint", nullable: false),
                AddedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserFavoriteGames", x => new { x.UserId, x.GameId });
                table.ForeignKey(
                    name: "FK_UserFavoriteGames_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_UserFavoriteGames_Games_GameId",
                    column: x => x.GameId,
                    principalTable: "Games",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AspNetRoleClaims_RoleId",
            table: "AspNetRoleClaims",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "RoleNameIndex",
            table: "AspNetRoles",
            column: "NormalizedName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserClaims_UserId",
            table: "AspNetUserClaims",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserLogins_UserId",
            table: "AspNetUserLogins",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserRoles_RoleId",
            table: "AspNetUserRoles",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "EmailIndex",
            table: "AspNetUsers",
            column: "NormalizedEmail");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUsers_ProfilePictureId",
            table: "AspNetUsers",
            column: "ProfilePictureId");

        migrationBuilder.CreateIndex(
            name: "UserNameIndex",
            table: "AspNetUsers",
            column: "NormalizedUserName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCharacterActivityPeriods_CharacterId",
            table: "CampaignCharacterActivityPeriods",
            column: "CharacterId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCharacterActivityPeriods_Open",
            table: "CampaignCharacterActivityPeriods",
            column: "CharacterId",
            unique: true,
            filter: "\"EndedAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCharacters_CampaignParticipantId",
            table: "CampaignCharacters",
            column: "CampaignParticipantId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCharacters_PictureId",
            table: "CampaignCharacters",
            column: "PictureId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCompletions_ActorUserId",
            table: "CampaignCompletions",
            column: "ActorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCompletions_CampaignId",
            table: "CampaignCompletions",
            column: "CampaignId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignInvitations_Pending",
            table: "CampaignInvitations",
            columns: ["CampaignId", "RecipientUserId"],
            unique: true,
            filter: "\"Decision\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignInvitations_RecipientUserId_CreatedAt_Id",
            table: "CampaignInvitations",
            columns: ["RecipientUserId", "CreatedAt", "Id"],
            descending: [false, true, false],
            filter: "\"Decision\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignInvitations_SenderUserId",
            table: "CampaignInvitations",
            column: "SenderUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignLifecycleChanges_ActorUserId",
            table: "CampaignLifecycleChanges",
            column: "ActorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignLifecycleChanges_CampaignId",
            table: "CampaignLifecycleChanges",
            column: "CampaignId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignMasterAssignments_CampaignId_PreviousAssignmentId",
            table: "CampaignMasterAssignments",
            columns: ["CampaignId", "PreviousAssignmentId"]);

        migrationBuilder.CreateIndex(
            name: "IX_CampaignMasterAssignments_CampaignId_UserId",
            table: "CampaignMasterAssignments",
            columns: ["CampaignId", "UserId"]);

        migrationBuilder.CreateIndex(
            name: "IX_CampaignMasterAssignments_EndedByUserId",
            table: "CampaignMasterAssignments",
            column: "EndedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignMasterAssignments_Open",
            table: "CampaignMasterAssignments",
            column: "CampaignId",
            unique: true,
            filter: "\"EndedAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignMasterAssignments_StartedByUserId",
            table: "CampaignMasterAssignments",
            column: "StartedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignParticipants_UserId",
            table: "CampaignParticipants",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignParticipationPeriods_EndedByUserId",
            table: "CampaignParticipationPeriods",
            column: "EndedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignParticipationPeriods_Open",
            table: "CampaignParticipationPeriods",
            column: "ParticipantId",
            unique: true,
            filter: "\"EndedAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignParticipationPeriods_StartedByUserId",
            table: "CampaignParticipationPeriods",
            column: "StartedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Campaigns_CreatorUserId",
            table: "Campaigns",
            column: "CreatorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Campaigns_GameId",
            table: "Campaigns",
            column: "GameId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignSessions_CampaignId_Date",
            table: "CampaignSessions",
            columns: ["CampaignId", "Date"]);

        migrationBuilder.CreateIndex(
            name: "IX_GameLinks_GameId",
            table: "GameLinks",
            column: "GameId");

        migrationBuilder.CreateIndex(
            name: "IX_Games_ArtworkId",
            table: "Games",
            column: "ArtworkId");

        migrationBuilder.CreateIndex(
            name: "IX_Games_LogoId",
            table: "Games",
            column: "LogoId");

        migrationBuilder.CreateIndex(
            name: "IX_GameTags_GameId_Value",
            table: "GameTags",
            columns: ["GameId", "Value"],
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Notifications_RecipientId",
            table: "Notifications",
            column: "RecipientId",
            filter: "\"SeenAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Notifications_RecipientId_CreatedAt_Id",
            table: "Notifications",
            columns: ["RecipientId", "CreatedAt", "Id"],
            descending: [false, true, false]);

        migrationBuilder.CreateIndex(
            name: "IX_Notifications_SeenAt",
            table: "Notifications",
            column: "SeenAt",
            filter: "\"SeenAt\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_Token",
            table: "RefreshTokens",
            column: "Token",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_UserId",
            table: "RefreshTokens",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Reviews_AuthorId",
            table: "Reviews",
            column: "AuthorId");

        migrationBuilder.CreateIndex(
            name: "IX_Reviews_GameId_AuthorId",
            table: "Reviews",
            columns: ["GameId", "AuthorId"],
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StoredFiles_BlobKey",
            table: "StoredFiles",
            column: "BlobKey",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StoredFiles_GameId",
            table: "StoredFiles",
            column: "GameId");

        migrationBuilder.CreateIndex(
            name: "IX_StoredFiles_UploaderId",
            table: "StoredFiles",
            column: "UploaderId");

        migrationBuilder.CreateIndex(
            name: "IX_UserBans_BannedByUserId",
            table: "UserBans",
            column: "BannedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_UserBans_UnbannedByUserId",
            table: "UserBans",
            column: "UnbannedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_UserBans_UserId",
            table: "UserBans",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_UserBans_UserId_Active",
            table: "UserBans",
            column: "UserId",
            filter: "\"UnbannedAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_UserFavoriteGames_GameId",
            table: "UserFavoriteGames",
            column: "GameId");

        migrationBuilder.CreateIndex(
            name: "IX_UserFollows_FollowedId_FollowerId",
            table: "UserFollows",
            columns: ["FollowedId", "FollowerId"]);

        migrationBuilder.CreateIndex(
            name: "IX_UserProfileLinks_UserId_Position",
            table: "UserProfileLinks",
            columns: ["UserId", "Position"],
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_AspNetUserClaims_AspNetUsers_UserId",
            table: "AspNetUserClaims",
            column: "UserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_AspNetUserLogins_AspNetUsers_UserId",
            table: "AspNetUserLogins",
            column: "UserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_AspNetUserRoles_AspNetUsers_UserId",
            table: "AspNetUserRoles",
            column: "UserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_AspNetUsers_StoredFiles_ProfilePictureId",
            table: "AspNetUsers",
            column: "ProfilePictureId",
            principalTable: "StoredFiles",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignCharacterActivityPeriods_CampaignCharacters_Charact~",
            table: "CampaignCharacterActivityPeriods",
            column: "CharacterId",
            principalTable: "CampaignCharacters",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignCharacters_CampaignParticipants_CampaignParticipant~",
            table: "CampaignCharacters",
            column: "CampaignParticipantId",
            principalTable: "CampaignParticipants",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignCharacters_StoredFiles_PictureId",
            table: "CampaignCharacters",
            column: "PictureId",
            principalTable: "StoredFiles",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignCompletions_Campaigns_CampaignId",
            table: "CampaignCompletions",
            column: "CampaignId",
            principalTable: "Campaigns",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignInvitations_Campaigns_CampaignId",
            table: "CampaignInvitations",
            column: "CampaignId",
            principalTable: "Campaigns",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignLifecycleChanges_Campaigns_CampaignId",
            table: "CampaignLifecycleChanges",
            column: "CampaignId",
            principalTable: "Campaigns",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignMasterAssignments_CampaignParticipants_CampaignId_U~",
            table: "CampaignMasterAssignments",
            columns: ["CampaignId", "UserId"],
            principalTable: "CampaignParticipants",
            principalColumns: ["CampaignId", "UserId"],
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignMasterAssignments_Campaigns_CampaignId",
            table: "CampaignMasterAssignments",
            column: "CampaignId",
            principalTable: "Campaigns",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignParticipants_Campaigns_CampaignId",
            table: "CampaignParticipants",
            column: "CampaignId",
            principalTable: "Campaigns",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_Campaigns_Games_GameId",
            table: "Campaigns",
            column: "GameId",
            principalTable: "Games",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_GameLinks_Games_GameId",
            table: "GameLinks",
            column: "GameId",
            principalTable: "Games",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_Games_StoredFiles_ArtworkId",
            table: "Games",
            column: "ArtworkId",
            principalTable: "StoredFiles",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_Games_StoredFiles_LogoId",
            table: "Games",
            column: "LogoId",
            principalTable: "StoredFiles",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_StoredFiles_AspNetUsers_UploaderId",
            table: "StoredFiles");

        migrationBuilder.DropForeignKey(
            name: "FK_Games_StoredFiles_ArtworkId",
            table: "Games");

        migrationBuilder.DropForeignKey(
            name: "FK_Games_StoredFiles_LogoId",
            table: "Games");

        migrationBuilder.DropTable(
            name: "AspNetRoleClaims");

        migrationBuilder.DropTable(
            name: "AspNetUserClaims");

        migrationBuilder.DropTable(
            name: "AspNetUserLogins");

        migrationBuilder.DropTable(
            name: "AspNetUserRoles");

        migrationBuilder.DropTable(
            name: "AspNetUserTokens");

        migrationBuilder.DropTable(
            name: "CampaignCharacterActivityPeriods");

        migrationBuilder.DropTable(
            name: "CampaignCompletions");

        migrationBuilder.DropTable(
            name: "CampaignInvitations");

        migrationBuilder.DropTable(
            name: "CampaignLifecycleChanges");

        migrationBuilder.DropTable(
            name: "CampaignMasterAssignments");

        migrationBuilder.DropTable(
            name: "CampaignParticipationPeriods");

        migrationBuilder.DropTable(
            name: "CampaignSessions");

        migrationBuilder.DropTable(
            name: "GameLinks");

        migrationBuilder.DropTable(
            name: "GameTags");

        migrationBuilder.DropTable(
            name: "Notifications");

        migrationBuilder.DropTable(
            name: "RefreshTokens");

        migrationBuilder.DropTable(
            name: "Reviews");

        migrationBuilder.DropTable(
            name: "UserBans");

        migrationBuilder.DropTable(
            name: "UserFavoriteGames");

        migrationBuilder.DropTable(
            name: "UserFollows");

        migrationBuilder.DropTable(
            name: "UserProfileLinks");

        migrationBuilder.DropTable(
            name: "AspNetRoles");

        migrationBuilder.DropTable(
            name: "CampaignCharacters");

        migrationBuilder.DropTable(
            name: "CampaignParticipants");

        migrationBuilder.DropTable(
            name: "Campaigns");

        migrationBuilder.DropTable(
            name: "AspNetUsers");

        migrationBuilder.DropTable(
            name: "StoredFiles");

        migrationBuilder.DropTable(
            name: "Games");
    }
}
