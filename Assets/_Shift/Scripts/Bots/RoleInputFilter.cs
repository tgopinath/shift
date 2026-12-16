using Shift.Match;
using Shift.Players;
using UnityEngine;

namespace Shift.Bots
{
    /// <summary>
    /// Wraps the player's touch/keyboard input in a solo match and applies the same role rules as
    /// the online host: seekers are frozen while hiders hide, only hiders disguise or rotate, only
    /// seekers catch. Catch and ability presses go to the solo match, which decides what happens.
    /// </summary>
    public sealed class RoleInputFilter : IPlayerInputSource
    {
        private readonly IPlayerInputSource _inner;
        private readonly SoloMatch _match;
        private PlayerButtons _previous;

        public RoleInputFilter(IPlayerInputSource inner, SoloMatch match)
        {
            _inner = inner;
            _match = match;
        }

        public RawInput Read()
        {
            var raw = _inner != null ? _inner.Read() : default;
            var me = _match.Local;
            if (me == null) return raw;
            raw = Apply(raw, me.Team, _match.Phase);

            var pressed = raw.Buttons & ~_previous;
            _previous = raw.Buttons;
            if ((pressed & PlayerButtons.Capture) != 0) _match.QueueCapture();
            if ((pressed & PlayerButtons.Ability) != 0) _match.QueueAbility();
            return raw;
        }

        /// <summary>The input a player of this team may use in this phase (pure; tested).</summary>
        public static RawInput Apply(RawInput raw, Team team, MatchPhase phase)
        {
            bool live = phase == MatchPhase.Hiding || phase == MatchPhase.Hunting || phase == MatchPhase.Escape;
            if (!live)
            {
                raw.Buttons &= ~(PlayerButtons.Capture | PlayerButtons.Ability);
                return raw;
            }
            if (team == Team.Seeker)
            {
                if (phase == MatchPhase.Hiding)
                {
                    raw.Move = Vector2.zero;
                    raw.Buttons = PlayerButtons.None;
                    raw.RequestedDisguise = 0;
                    return raw;
                }
                raw.Buttons &= ~(PlayerButtons.Disguise | PlayerButtons.RotateLeft | PlayerButtons.RotateRight);
                raw.RequestedDisguise = 0;
                return raw;
            }
            raw.Buttons &= ~PlayerButtons.Capture;
            return raw;
        }
    }
}
