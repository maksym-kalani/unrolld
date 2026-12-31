import type { Id } from './client.ts'

export type User = { id: Id; userName: string; profilePictureId?: Id | null }
export type Link = { label: string; url: string }
export type GameLink = { name: string; url: string }
export type Profile = User & { createdAt: string; roles: string[]; links: Link[]; favorites: GameSummary[]; wishlist: GameSummary[]; isFollowing: boolean }
export type StaffUser = User & { createdAt: string; email?: string; roles?: string[]; isBanned: boolean; isDeleted: boolean; links?: Link[] }
export type Ban = { id: Id; userId: Id; userEmail: string; bannedAt: string; bannedUntil?: string; reason: string; bannedByEmail?: string; unbannedAt?: string; unbannedByEmail?: string; unbanReason?: string; isActive: boolean }
export type GameSummary = { gameId: Id; name: string; logoId?: Id | null }
export type Statistics = { masterSessionCount: Id; playerSessionCount: Id; gameCount: Id; campaignCount: Id }
export type RecapRank = { position: number; count: Id; gameId?: Id; campaignId?: Id; userId?: Id; tag?: string }
export type RecapMonth = { year: number; month: number }
export type RecapMonthlySessions = RecapMonth & { sessionCount: Id }
export type Recap = {
  id: Id; year: number; periodStartDate: string; periodEndDateExclusive: string; generatedAt: string
  metrics: {
    playActivity: { sessionCount: Id; gameCount: Id; campaignCount: Id; topGames: RecapRank[]; topCampaigns: RecapRank[]; topTags: RecapRank[] }
    sessionRoles: { masterSessionCount: Id; playerSessionCount: Id; topMasters: RecapRank[] }
    sharedPlay: { coPlayerCount: Id; topCoPlayers: RecapRank[] }
    calendarActivity: { monthlySessions: RecapMonthlySessions[]; mostActiveMonths: RecapMonth[]; activeMonthCount: number; averageSessionsPerWeek: number; longestWeekStreak: number }
    catalogInterests: { favoriteAdditionCount: Id; wishlistAdditionCount: Id }; reviews: { reviewCount: Id }
  }
}
export type Schedule = { weekdays: string[]; trackingStartDate: string }
export type Campaign = { id: Id; name: string; pictureId?: Id | null; gameId: Id; gameLogoId?: Id | null; isOneshot: boolean; status: string; createdAt: string; creatorUserId: Id; masterUserId: Id | null; userIds: Id[]; schedule?: Schedule | null }
export type Session = { id: Id; date: string | null; masterUserId: Id | null; status: string; isExplicitlyCancelled: boolean; attendedUserIds: Id[]; absentUserIds: Id[] }
export type Invitation = { createdAtLocal: string; id: Id; campaignId: Id; campaignName: string; campaignStatus: string; createdAt: string; senderUserId: Id; senderUsername?: string | null; senderProfilePictureId?: Id; gameLogoId?: Id }
export type Character = { id: Id; name: string; userId: Id; isActive: boolean; pictureId?: Id | null }
export type EventContext = { campaignId?: Id; campaignName?: string; characterId?: Id; sessionId?: Id; userId?: Id; reviewId?: Id; gameId?: Id; gameName?: string; gameLogoId?: Id | null; actorUserId?: Id; recapId?: Id; year?: number; [property: string]: unknown }
export type CampaignEvent = { kind: string; actorUserId: Id; effectiveOn: string; recordedAt: string; context: EventContext }
export type FeedEvent = Omit<User, 'id'> & { userId: Id; kind: string; playedOn?: string | null; recordedAt?: string | null; recordedAtLocal?: string | null; context: EventContext }
export type Notification = { createdAtLocal: string; actor?: User; participant?: User; newMaster?: User; campaignName?: string; gameLogoId?: Id; id: Id; title: string; description: string; kind: string; context: EventContext; createdAt: string; isSeen: boolean; pendingInvitation?: Invitation }
export type Rating = { averageRating?: number | null; ratingCount?: Id }
export type Game = { id: Id; name: string; description?: string | null; links: GameLink[]; tags: string[]; logoId?: Id | null; artworkId?: Id | null; createdAt: string; ratingSummary?: Rating; favoriteCount?: Id; wishlistCount?: Id; deleted_at?: string | null }
export type Attachment = { id: Id; fileName: string; size: Id; extension: string; uploaderId?: Id }
export type GameDetail = Game & { attachments: Attachment[] }
export type Review = { id: Id; rating: number; text: string; authorId: Id; author?: User; gameId: Id; gameName: string; gameLogoId: Id | null; createdAt: string }
