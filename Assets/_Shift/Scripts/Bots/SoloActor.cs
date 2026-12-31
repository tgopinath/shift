using Shift.Disguise;
using Shift.Match;
using Shift.Movement;
using Shift.Players;
using UnityEngine;

namespace Shift.Bots
{
    /// <summary>One participant of a solo match: the player or a bot. Plain state the solo match owns.</summary>
    public sealed class SoloActor
    {
        public string Name;
        public bool IsLocal;
        public PlayerRoot Root;
        public PlayerMotor Motor;
        public DisguiseController Disguise;
        public CharacterController Body;
        public CharacterAnimator Animator;
        public BotBrain Brain; // null for the player

        public Team Team;
        public bool Captured, Escaped;
        public int Captures, Taunts, Objectives, TimesSeeker;
        public int TauntReadyTick, PaintReadyTick, AbilityReadyTick, CaptureReadyTick;
        public float BoostUntil;
        public int LastSuspiciousTick = int.MinValue / 2;
        public Vector3 LastSuspiciousPosition;
        public byte LastDisguiseId;
        // Shelters and shoves
        public int ShelterReadyTick, ShoveReadyTick, ShoveImmuneUntilTick;
        public int SheltersUsed, Shoves;
        public Shift.Disguise.Shelter Shelter;
        /// <summary>Equipped emote line (taunts and landed shoves); null = the classic phrases.</summary>
        public string EmoteLine;

        public bool IsOut => Captured || Escaped;
        public bool IsActiveHider => Team == Team.Hider && !IsOut;
        public bool IsActiveSeeker => Team == Team.Seeker && !IsOut;
        public Vector3 Position => Root != null ? Root.transform.position : Vector3.zero;
        public bool IsDisguised => Disguise != null && Disguise.IsDisguised;
        public bool IsMoving => Motor != null && Motor.IsMoving;

        public bool SuspiciousWithin(int tick, int ticks) => tick - LastSuspiciousTick <= ticks;
    }
}
