using UnityEngine;

namespace Shift.Networking.Fusion
{
    /// <summary>What the network layer spawns and loads. Lives in Resources so the service can find it.</summary>
    [CreateAssetMenu(menuName = "SHIFT/Network Content", fileName = "ShiftNetworkContent")]
    public sealed class NetworkContent : ScriptableObject
    {
        public const string ResourcePath = "ShiftNetworkContent";

        public GameObject playerPrefab;
        public GameObject sessionPrefab;
        [Tooltip("Build index of the match scene (Night Bazaar).")]
        public int gameSceneBuildIndex = 1;
        [Tooltip("Build index of the title scene, loaded after leaving a session.")]
        public int titleSceneBuildIndex = 0;
        [Range(2, 30)] public int maxPlayers = 16;
        [Range(2, 30)] public int minPlayersToStart = 2;
        public Shift.Match.MatchSettings matchSettings;
        public Shift.Abilities.AbilitySet abilities;
        public GameObject smokePrefab;
        public GameObject devicePrefab;
        public GameObject decoyPrefab;
        [Tooltip("Transparent unlit material for scan rings, pings and smoke.")]
        public Material fxMaterial;
    }
}
