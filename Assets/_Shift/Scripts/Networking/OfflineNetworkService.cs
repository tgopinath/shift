using System;
using System.Threading.Tasks;

namespace Shift.Networking
{
    /// <summary>
    /// Single-device implementation: "hosting" succeeds locally with this peer as authority, and
    /// joining fails with a clear message. Used for the single-player prototype and for tests.
    /// </summary>
    public sealed class OfflineNetworkService : INetworkService
    {
        public NetworkStatus Status { get; private set; } = NetworkStatus.Offline;
        public PeerRole Role { get; private set; } = PeerRole.None;
        public string RoomCode { get; private set; }
        public bool IsAuthority => Role == PeerRole.Host || Role == PeerRole.DedicatedServer;

        public event Action<NetworkStatus> StatusChanged;

        public Task<SessionResult> HostPrivateAsync(int maxPlayers) => Host(Networking.RoomCode.Generate());
        public Task<SessionResult> HostPublicAsync(int maxPlayers) => Host(null);
        public Task<SessionResult> QuickMatchAsync(int maxPlayers) => Host(null);

        public Task<SessionResult> JoinByCodeAsync(string code) =>
            Task.FromResult(SessionResult.Failure("Joining a room needs an internet connection (offline mode)."));

        public Task LeaveAsync()
        {
            Role = PeerRole.None;
            RoomCode = null;
            SetStatus(NetworkStatus.Offline);
            return Task.CompletedTask;
        }

        private Task<SessionResult> Host(string code)
        {
            if (Status != NetworkStatus.Offline)
                return Task.FromResult(SessionResult.Failure("Already in a session."));
            Role = PeerRole.Host;
            RoomCode = code;
            SetStatus(NetworkStatus.InLobbySession);
            return Task.FromResult(SessionResult.Success(code));
        }

        private void SetStatus(NetworkStatus s)
        {
            if (Status == s) return;
            Status = s;
            StatusChanged?.Invoke(s);
        }
    }
}
