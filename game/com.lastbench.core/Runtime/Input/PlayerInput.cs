using System;

namespace LastBench.Core.Input
{
    [Flags]
    public enum InputButtons : byte
    {
        None = 0,
        Jump = 1,
        Dive = 2,
        Grab = 4,
        Emote = 8,
    }

    /// <summary>
    /// The only gameplay data a client sends. Movement is world-space (the client applies its camera yaw before
    /// sending) and quantized to sbyte, which keeps packets small and makes NaN/Infinity impossible.
    /// Bots produce the same struct, so they go through the exact same server path as humans.
    /// </summary>
    [Serializable]
    public struct PlayerInput
    {
        public uint Sequence;
        public sbyte MoveX;
        public sbyte MoveZ;
        public InputButtons Buttons;
        public byte EmoteId;

        public const float Scale = 127f;

        public float MoveXf => MoveX / Scale;
        public float MoveZf => MoveZ / Scale;

        public static PlayerInput FromAxes(uint sequence, float x, float z, InputButtons buttons = InputButtons.None)
        {
            float mag = (float)System.Math.Sqrt(x * x + z * z);
            if (float.IsNaN(mag)) { x = 0; z = 0; }
            else if (mag > 1f) { x /= mag; z /= mag; }
            return new PlayerInput
            {
                Sequence = sequence,
                MoveX = Quantize(x),
                MoveZ = Quantize(z),
                Buttons = buttons,
            };
        }

        private static sbyte Quantize(float v)
        {
            if (float.IsNaN(v)) return 0;
            int q = (int)(v * Scale); // truncate toward zero so a unit vector never quantizes outside the unit circle
            if (q > 127) q = 127;
            if (q < -127) q = -127;
            return (sbyte)q;
        }

        public bool Has(InputButtons b) => (Buttons & b) != 0;
    }
}
