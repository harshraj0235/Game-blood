namespace LastBench.Core.Input
{
    public enum InputRejectReason
    {
        None,
        StaleSequence,
        UnknownButtons,
        EmoteRateLimited,
    }

    /// <summary>
    /// Server-side, per-player gate for incoming inputs. Rejects replays and out-of-order packets, strips
    /// undefined button bits, clamps the stick to the unit circle and rate-limits emotes (spam protection).
    /// Jump/dive timing is enforced by MovementModel cooldowns, so a modified client cannot jump faster.
    /// </summary>
    public sealed class InputSanitizer
    {
        private readonly int _emoteCooldownTicks;
        private uint _lastSequence;
        private bool _hasSequence;
        private int _lastEmoteTick = int.MinValue / 2;

        public int RejectedCount { get; private set; }

        public InputSanitizer(int emoteCooldownTicks)
        {
            _emoteCooldownTicks = emoteCooldownTicks;
        }

        public InputRejectReason Sanitize(ref PlayerInput input, int tick)
        {
            if (_hasSequence && input.Sequence <= _lastSequence)
            {
                RejectedCount++;
                return InputRejectReason.StaleSequence;
            }
            _hasSequence = true;
            _lastSequence = input.Sequence;

            var reason = InputRejectReason.None;
            const InputButtons known = InputButtons.Jump | InputButtons.Dive | InputButtons.Grab | InputButtons.Emote;
            if ((input.Buttons & ~known) != 0)
            {
                input.Buttons &= known;
                reason = InputRejectReason.UnknownButtons;
            }

            // -128 is representable in sbyte but outside the protocol's [-127, 127] range.
            if (input.MoveX == sbyte.MinValue) input.MoveX = -127;
            if (input.MoveZ == sbyte.MinValue) input.MoveZ = -127;
            int x = input.MoveX, z = input.MoveZ;
            int sq = x * x + z * z;
            if (sq > 127 * 127)
            {
                double m = System.Math.Sqrt(sq);
                input.MoveX = (sbyte)(int)(x * 127 / m);
                input.MoveZ = (sbyte)(int)(z * 127 / m);
            }

            if (input.Has(InputButtons.Emote))
            {
                if (tick - _lastEmoteTick < _emoteCooldownTicks)
                {
                    input.Buttons &= ~InputButtons.Emote;
                    reason = InputRejectReason.EmoteRateLimited;
                }
                else _lastEmoteTick = tick;
            }

            if (reason != InputRejectReason.None) RejectedCount++;
            return reason;
        }
    }
}
