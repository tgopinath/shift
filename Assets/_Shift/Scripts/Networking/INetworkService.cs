using System;
using System.Threading.Tasks;

namespace Shift.Networking
{
    public enum NetworkStatus
    {
        Offline,
        Connecting,
        InLobbySession, // connected to a room, waiting room
        InMatch,
        Disconnecting,
        Failed,
    }

    /// <summary>How this peer takes part. Host and DedicatedServer share the same game code.</summary>
    public enum PeerRole
    {
        None,
        Host,
        Client,
        DedicatedServer,
    }

    public readonly struct SessionResult
    {
        public bool Ok { get; }
        public string RoomCode { get; }
        public string Error { get; }

        private SessionResult(bool ok, string roomCode, string error)
        {
            Ok = ok;
            RoomCode = roomCode;
            Error = error;
        }

        public static SessionResult Success(string roomCode) => new SessionResult(true, roomCode, null);
        public static SessionResult Failure(string error) => new SessionResult(false, null, error);
    }

    /// <summary>
    /// The only network API the UI and match flow talk to. The Photon Fusion implementation
    /// lives behind it; an offline implementation backs single-player testing.
    /// </summary>
    public interface INetworkService
    {
        NetworkStatus Status { get; }
        PeerRole Role { get; }
        string RoomCode { get; }
        bool IsAuthority { get; } // host or dedicated server

        event Action<NetworkStatus> StatusChanged;

        Task<SessionResult> HostPrivateAsync(int maxPlayers);
        Task<SessionResult> HostPublicAsync(int maxPlayers);
        Task<SessionResult> JoinByCodeAsync(string code);
        /// <summary>Joins a random open public match, or hosts one if none is available.</summary>
        Task<SessionResult> QuickMatchAsync(int maxPlayers);
        Task LeaveAsync();
    }
}
