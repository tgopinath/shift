using System;
using Shift.Match;

namespace Shift.Networking
{
    /// <summary>A quick-chat message as shown to players.</summary>
    public struct ChatLine
    {
        public string Sender;
        public byte MessageId;
        public Team SenderTeam;
        public bool IsLocal;
    }

    /// <summary>
    /// Player actions beyond movement that the HUD asks for: taunt, paint-to-blend, shelters, shoves and quick chat.
    /// Online the Fusion layer sends them to the host, which checks them; offline the solo match does.
    /// </summary>
    public interface IMatchActions
    {
        bool CanTaunt { get; }
        float TauntReady01 { get; }
        void Taunt();

        bool CanPaint { get; }
        float PaintReady01 { get; }
        void Paint();

        /// <summary>Hider: stack nearby props into a wall in front (see ShelterRules). Charges are per match.</summary>
        bool CanBuildShelter { get; }
        int ShelterCharges { get; }
        float ShelterReady01 { get; }
        void BuildShelter();

        /// <summary>Seeker: push hiders and shelters right in front (see ShoveRules).</summary>
        bool CanShove { get; }
        float ShoveReady01 { get; }
        void Shove();

        /// <summary>Sends a preset phrase or sticker (an ID from <see cref="QuickChat"/>; there is no free text).</summary>
        void SendChat(byte messageId);
        event Action<ChatLine> ChatReceived;
    }

    /// <summary>The solo (offline) match, when one is running. Online the HUD uses the registered services instead.</summary>
    public static class LocalMatch
    {
        public static IMatchView View { get; set; }
        public static IMatchActions Actions { get; set; }
    }

    /// <summary>
    /// Kid-safe quick chat: a fixed list of phrases and stickers, sent as IDs. Nothing typed by a
    /// player ever reaches another player, so there's nothing to moderate.
    /// </summary>
    public static class QuickChat
    {
        public struct Entry
        {
            public byte Id;
            public string Text;
            public bool IsSticker;
            public UnityEngine.Color Color; // sticker background
        }

        public static readonly Entry[] All =
        {
            new Entry { Id = 1, Text = "Good luck!" },
            new Entry { Id = 2, Text = "Good game!" },
            new Entry { Id = 3, Text = "Nice catch!" },
            new Entry { Id = 4, Text = "Nice hiding spot!" },
            new Entry { Id = 5, Text = "Follow me" },
            new Entry { Id = 6, Text = "Split up!" },
            new Entry { Id = 7, Text = "Where are they?" },
            new Entry { Id = 8, Text = "Ready?" },
            new Entry { Id = 9, Text = "Thanks!" },
            new Entry { Id = 10, Text = "Oops!" },
            new Entry { Id = 101, Text = "GG", IsSticker = true, Color = new UnityEngine.Color(0.3f, 0.75f, 0.5f) },
            new Entry { Id = 102, Text = "LOL", IsSticker = true, Color = new UnityEngine.Color(1f, 0.71f, 0.28f) },
            new Entry { Id = 103, Text = "WOW", IsSticker = true, Color = new UnityEngine.Color(0.55f, 0.45f, 0.95f) },
            new Entry { Id = 104, Text = "?!", IsSticker = true, Color = new UnityEngine.Color(1f, 0.48f, 0.24f) },
            new Entry { Id = 105, Text = "<3", IsSticker = true, Color = new UnityEngine.Color(0.95f, 0.4f, 0.55f) },
            new Entry { Id = 106, Text = "ZZZ", IsSticker = true, Color = new UnityEngine.Color(0.35f, 0.55f, 0.85f) },
        };

        /// <summary>Minimum time between two messages from one player (the host enforces it).</summary>
        public const float MinIntervalSeconds = 1.5f;

        public static bool IsValid(byte id) => TryGet(id, out _);

        public static bool TryGet(byte id, out Entry entry)
        {
            foreach (var e in All) if (e.Id == id) { entry = e; return true; }
            entry = default;
            return false;
        }
    }
}
