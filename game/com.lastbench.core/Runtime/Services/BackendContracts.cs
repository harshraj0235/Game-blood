using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LastBench.Core.Input;

namespace LastBench.Core.Services
{
    // Provider-neutral contracts. The game talks to these interfaces only; NakamaBackendService (Unity client
    // package) and the network transport adapter implement them, so a provider can be swapped without
    // touching gameplay or UI code.

    public sealed class AuthSession
    {
        public string UserId;
        public string Username;
        public bool IsNewAccount;
    }

    public sealed class PlayerProfile
    {
        public string UserId;
        public string DisplayName;
        public int Level;
        public long Xp;
        public long XpForNextLevel;
        public long Coins;
        public int Wins;
        public int MatchesPlayed;
        public string CharacterId;
        public List<string> EquippedCosmetics = new List<string>();
        public List<string> OwnedCosmetics = new List<string>();
        public bool TutorialCompleted;
    }

    public enum CosmeticSlot { Character, Hat, Outfit, Backpack, Emote, Trail }

    /// <summary>Cosmetics are purely visual: there is deliberately no field that could affect gameplay.</summary>
    public sealed class CatalogItem
    {
        public string Id;
        public CosmeticSlot Slot;
        public int PriceCoins;
        public int UnlockLevel;
        public bool IsDefault;
    }

    public sealed class PurchaseResult
    {
        public bool Success;
        public string Error;
        public long CoinsAfter;
    }

    public enum LeaderboardScope { GlobalWeekly, FriendsWeekly }

    public sealed class LeaderboardEntry
    {
        public string UserId;
        public string DisplayName;
        public long Score;
        public int Rank;
    }

    public sealed class RoomInfo
    {
        public string Code;
        public string HostUserId;
        public List<string> MemberIds = new List<string>();
        public int MaxPlayers;
    }

    /// <summary>Where to connect for a match, plus the backend-signed join ticket the game server verifies.</summary>
    public sealed class MatchAssignment
    {
        public string MatchId;
        public string ServerAddress;
        public int ServerPort;
        public string JoinTicket;
        public long TicketExpiresAtUnix;
    }

    public enum ReportReason { Cheating, OffensiveName, Harassment, Griefing, Other }

    public interface IBackendService
    {
        Task<AuthSession> AuthenticateDeviceAsync(string deviceId, CancellationToken ct);
        Task<PlayerProfile> GetProfileAsync(CancellationToken ct);
        Task<PlayerProfile> SetDisplayNameAsync(string displayName, CancellationToken ct);
        Task<PlayerProfile> CompleteTutorialAsync(CancellationToken ct);
        Task<IReadOnlyList<CatalogItem>> GetCatalogAsync(CancellationToken ct);
        Task<PurchaseResult> PurchaseCosmeticAsync(string itemId, CancellationToken ct);
        Task<PlayerProfile> EquipAsync(IReadOnlyList<string> itemIds, CancellationToken ct);
        Task<IReadOnlyList<LeaderboardEntry>> GetLeaderboardAsync(LeaderboardScope scope, int limit, CancellationToken ct);
        Task<RoomInfo> CreatePrivateRoomAsync(CancellationToken ct);
        Task<RoomInfo> JoinPrivateRoomAsync(string code, CancellationToken ct);
        Task LeavePrivateRoomAsync(string code, CancellationToken ct);
        Task<MatchAssignment> StartPrivateRoomAsync(string code, CancellationToken ct);
        Task<string> StartMatchmakingAsync(CancellationToken ct);
        Task CancelMatchmakingAsync(string ticket, CancellationToken ct);
        /// <summary>Reconnect support: returns the match the player is still assigned to, with a fresh ticket.</summary>
        Task<MatchAssignment> GetActiveMatchAsync(CancellationToken ct);
        Task ReportPlayerAsync(string userId, ReportReason reason, string matchId, CancellationToken ct);
        Task BlockPlayerAsync(string userId, CancellationToken ct);
        Task UnblockPlayerAsync(string userId, CancellationToken ct);
        Task<IReadOnlyList<string>> GetBlockedAsync(CancellationToken ct);
    }

    /// <summary>Gameplay transport, implemented per networking provider (see NETWORKING.md).</summary>
    public interface IMatchTransport
    {
        bool IsConnected { get; }
        Task ConnectAsync(MatchAssignment assignment, CancellationToken ct);
        void SendInput(PlayerInput input);
        Task DisconnectAsync();
    }

    /// <summary>
    /// Analytics with an allowlist of event names and no free-form personal data. The implementation drops
    /// events when the player has not consented (see SECURITY.md, privacy).
    /// </summary>
    public interface IAnalytics
    {
        void Track(string eventName, IReadOnlyDictionary<string, string> properties = null);
    }

    public static class AnalyticsEvents
    {
        public const string TutorialStarted = "tutorial_started";
        public const string TutorialCompleted = "tutorial_completed";
        public const string MatchmakingStarted = "matchmaking_started";
        public const string MatchmakingCancelled = "matchmaking_cancelled";
        public const string MatchStarted = "match_started";
        public const string MatchCompleted = "match_completed";
        public const string MatchAbandoned = "match_abandoned";
        public const string ReconnectAttempt = "reconnect_attempt";
        public const string ReconnectSucceeded = "reconnect_succeeded";
        public const string PrivateRoomCreated = "private_room_created";
        public const string PrivateRoomJoined = "private_room_joined";
        public const string CosmeticPurchased = "cosmetic_purchased";
        public const string PlayerReported = "player_reported";
        public const string SettingsChanged = "settings_changed";

        public static readonly string[] All =
        {
            TutorialStarted, TutorialCompleted, MatchmakingStarted, MatchmakingCancelled, MatchStarted,
            MatchCompleted, MatchAbandoned, ReconnectAttempt, ReconnectSucceeded, PrivateRoomCreated,
            PrivateRoomJoined, CosmeticPurchased, PlayerReported, SettingsChanged,
        };
    }
}
