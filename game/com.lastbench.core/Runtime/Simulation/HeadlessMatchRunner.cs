using System;
using System.Collections.Generic;
using LastBench.Core.Bots;
using LastBench.Core.Determinism;
using LastBench.Core.Input;
using LastBench.Core.Match;
using LastBench.Core.Geometry;
using LastBench.Core.Modes;
using LastBench.Core.Movement;
using LastBench.Core.Validation;

namespace LastBench.Core.Simulation
{
    /// <summary>Simple world for tests and local soak runs: characters on flat floors with holes, no obstacles.</summary>
    public sealed class HeadlessWorld : IPlayerWorld
    {
        private readonly Dictionary<string, CharacterState> _states = new Dictionary<string, CharacterState>();
        public Action<string, Vec3> OnTeleport;

        public CharacterState Get(string id) => _states.TryGetValue(id, out var s) ? s : default;
        public void Set(string id, CharacterState s) => _states[id] = s;

        public Vec3 GetPosition(string playerId) => Get(playerId).Position;
        public Vec3 GetVelocity(string playerId) => Get(playerId).Velocity;

        public void Teleport(string playerId, Vec3 position)
        {
            var s = Get(playerId);
            s.Position = position;
            s.Velocity = Vec3.Zero;
            s.Grounded = true;
            s.Diving = false;
            _states[playerId] = s;
            OnTeleport?.Invoke(playerId, position);
        }

        public int TickRate = 30;

        public void Knockback(string playerId, Vec3 velocity, float stunSeconds)
        {
            var s = Get(playerId);
            s.Velocity = velocity;
            s.Grounded = false;
            s.Diving = false;
            s.RecoverTicks = System.Math.Max(s.RecoverTicks, (int)(stunSeconds * TickRate));
            _states[playerId] = s;
        }
    }

    /// <summary>
    /// Runs a complete server-authoritative match without an engine: the same MatchSession, rules, bots, input
    /// sanitizer and movement validator the dedicated server uses. Used by automated tests (12-player matches,
    /// disconnect/reconnect, cheating attempts) and for balancing via thousands of seeded matches.
    /// </summary>
    public sealed class HeadlessMatchRunner
    {
        private readonly Dictionary<string, BotBrain> _brains = new Dictionary<string, BotBrain>();
        private readonly Dictionary<string, InputSanitizer> _sanitizers = new Dictionary<string, InputSanitizer>();
        private readonly GameRulesConfig _rules;
        private int _brainsRound = -1;

        public MatchSession Session { get; }
        public HeadlessWorld World { get; } = new HeadlessWorld();
        public MovementValidator Validator { get; }
        public AntiCheatLedger Ledger { get; } = new AntiCheatLedger();
        public List<ModeEvent> EventLog { get; } = new List<ModeEvent>();
        public int Tick { get; private set; }

        /// <summary>Input source for connected humans in tests. Return null for "no packet this tick".</summary>
        public Func<string, int, PlayerInput?> HumanInput;

        public HeadlessMatchRunner(GameRulesConfig rules, ulong seed, string matchId = "local-match")
        {
            _rules = rules;
            Session = new MatchSession(matchId, seed, rules, SchoolMapLayouts.For, World);
            Validator = new MovementValidator(rules.Movement);
            World.TickRate = rules.Match.TickRate;
            World.OnTeleport = (id, pos) => Validator.Reset(id, pos);
        }

        public JoinResult AddHuman(string id, string name) => Session.Roster.Join(id, name, Tick);

        public void Start(int fillTo) => Session.Start(Tick, fillTo);

        private BotBrain BrainFor(PlayerSlot slot, int index)
        {
            if (!_brains.TryGetValue(slot.PlayerId, out var b))
            {
                b = new BotBrain(DeterministicRandom.Derive(Session.Seed, 0xB0000 + (ulong)index), slot.BotProfile ?? BotProfile.Normal(), _rules.Match.TickRate);
                _brains[slot.PlayerId] = b;
            }
            return b;
        }

        private InputSanitizer SanitizerFor(string id)
        {
            if (!_sanitizers.TryGetValue(id, out var s))
            {
                s = new InputSanitizer(Session.Clock.SecondsToTicks(1.5f));
                _sanitizers[id] = s;
            }
            return s;
        }

        public void Step()
        {
            Tick++;
            if (Session.AcceptsMovement)
            {
                if (_brainsRound != Session.RoundIndex)
                {
                    foreach (var b in _brains.Values) b.ResetForNewRound();
                    _brainsRound = Session.RoundIndex;
                }
                var rules = Session.CurrentRules;
                float dt = Session.Clock.DeltaTime;
                var slots = Session.Roster.Slots;
                for (int i = 0; i < slots.Count; i++)
                {
                    var slot = slots[i];
                    var state = World.Get(slot.PlayerId);
                    PlayerInput input;
                    if (slot.IsAutopiloted)
                    {
                        input = BrainFor(slot, i).Think(slot.PlayerId, Tick, state.Position, rules.BotHints,
                            p => rules.GroundHeightAt(p).HasValue);
                    }
                    else
                    {
                        var maybe = HumanInput?.Invoke(slot.PlayerId, Tick);
                        input = maybe ?? default;
                        if (maybe.HasValue && SanitizerFor(slot.PlayerId).Sanitize(ref input, Tick) == InputRejectReason.StaleSequence)
                            input = default;
                    }

                    MovementModel.ApplyInput(ref state, input, _rules.Movement, dt, _rules.Match.TickRate);
                    MovementModel.Integrate(ref state, dt, rules.GroundHeightAt(state.Position));
                    World.Set(slot.PlayerId, state);

                    if (Validator.Check(slot.PlayerId, state.Position, dt, out var lastGood) != MovementViolation.None)
                    {
                        Ledger.Strike(slot.PlayerId);
                        World.Teleport(slot.PlayerId, lastGood);
                    }
                }
            }
            Session.Tick(Tick);
            EventLog.AddRange(Session.DrainEvents());
        }

        /// <summary>Steps until match results are available or <paramref name="maxTicks"/> elapse.</summary>
        public MatchResult RunToEnd(int maxTicks)
        {
            for (int i = 0; i < maxTicks && Session.Phase != MatchPhase.MatchResults && Session.Phase != MatchPhase.Closed; i++)
                Step();
            return Session.Result;
        }
    }
}
