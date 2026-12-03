using System;
using System.Collections.Generic;
using LastBench.Core.Geometry;

namespace LastBench.Core.Modes
{
    public abstract class GameModeBase : IGameModeRules
    {
        protected RoundContext Ctx;
        protected int CurrentTick;
        private List<ModeEvent> _events = new List<ModeEvent>();

        public abstract string ModeId { get; }
        public bool IsFinished { get; protected set; }
        public abstract IBotHints BotHints { get; }

        public virtual void Begin(RoundContext context)
        {
            Ctx = context ?? throw new ArgumentNullException(nameof(context));
            CurrentTick = context.StartTick;
            IsFinished = false;
            for (int i = 0; i < context.Participants.Count; i++)
                context.World.Teleport(context.Participants[i], SpawnFor(i));
        }

        public void Tick(int tick)
        {
            if (IsFinished) return;
            CurrentTick = tick;
            OnTick(tick);
            if (IsFinished) Emit(ModeEventType.RoundEnded, null, 0);
        }

        protected abstract void OnTick(int tick);
        public abstract IReadOnlyList<RoundStanding> GetStandings();

        public virtual float? GroundHeightAt(Vec3 p) => Ctx.Layout.IsOverFloor(p) ? Ctx.Layout.GroundY : (float?)null;

        public List<ModeEvent> DrainEvents()
        {
            var e = _events;
            _events = new List<ModeEvent>();
            return e;
        }

        protected void Emit(ModeEventType type, string playerId, int value) =>
            _events.Add(new ModeEvent { Type = type, Tick = CurrentTick, PlayerId = playerId, Value = value });

        protected Vec3 SpawnFor(int participantIndex)
        {
            var spawns = Ctx.Layout.SpawnPoints;
            return spawns[participantIndex % spawns.Count];
        }

        protected int IndexOf(string playerId)
        {
            for (int i = 0; i < Ctx.Participants.Count; i++) if (Ctx.Participants[i] == playerId) return i;
            return -1;
        }

        protected int ElapsedTicks => CurrentTick - Ctx.StartTick;

        /// <summary>Assigns competition-style placements (ties share a placement) to an already sorted list.</summary>
        protected static List<RoundStanding> AssignPlacements(List<RoundStanding> sorted, Func<RoundStanding, RoundStanding, bool> tied)
        {
            for (int i = 0; i < sorted.Count; i++)
            {
                var s = sorted[i];
                s.Placement = i > 0 && tied(sorted[i - 1], s) ? sorted[i - 1].Placement : i + 1;
                sorted[i] = s;
            }
            return sorted;
        }

        protected static int CeilFraction(int count, float fraction) =>
            System.Math.Max(1, (int)System.Math.Ceiling(count * fraction - 1e-4f));
    }
}
