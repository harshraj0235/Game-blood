using System;
using System.Linq;
using System.Text;
using LastBench.Core.Config;
using LastBench.Core.Geometry;
using LastBench.Core.Input;
using LastBench.Core.Match;
using LastBench.Core.Modes;
using LastBench.Core.Security;
using LastBench.Core.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace LastBench.Core.Tests
{
    public class FullMatchTests
    {
        private readonly ITestOutputHelper _out;
        public FullMatchTests(ITestOutputHelper output) { _out = output; }

        private const int MaxTicks = 30 * 60 * 12; // 12 minutes of match time at 30 Hz

        private static HeadlessMatchRunner BotMatch(ulong seed)
        {
            var runner = new HeadlessMatchRunner(new GameRulesConfig(), seed) { };
            runner.Session.AllowBotOnlyMatch = true;
            runner.Start(12);
            return runner;
        }

        [Theory]
        [InlineData(1UL)]
        [InlineData(2UL)]
        [InlineData(3UL)]
        public void TwelvePlayerBotMatchCompletesAllThreeModes(ulong seed)
        {
            var runner = BotMatch(seed);
            var result = runner.RunToEnd(MaxTicks);

            Assert.NotNull(result);
            Assert.Equal(12, result.Players.Count);
            Assert.Equal(new[] { ModeIds.EscapeTheClassroom, ModeIds.TeacherIsComing, ModeIds.CrazyObstacleRace }, result.Modes);
            Assert.All(result.Players, p => Assert.Equal(3, p.RoundPlacements.Count));
            Assert.Equal(1, result.Players[0].Placement);
            for (int i = 1; i < result.Players.Count; i++)
                Assert.True(result.Players[i].TotalPoints <= result.Players[i - 1].TotalPoints);

            // Bots must be competent enough to make the modes playable as population fallback.
            int escapeFinishers = runner.Session.RoundHistory[0].Count(s => s.Completed);
            int teacherFinishers = runner.Session.RoundHistory[1].Count(s => s.Completed);
            _out.WriteLine($"seed {seed}: escape finishers {escapeFinishers}, teacher finishers {teacherFinishers}, ticks {runner.Tick}, caught {runner.EventLog.Count(e => e.Type == ModeEventType.Caught)}");
            Assert.True(escapeFinishers >= 6, "too few bots finished Escape the Classroom: " + escapeFinishers);
            Assert.True(teacherFinishers >= 3, "too few bots finished Teacher Is Coming: " + teacherFinishers);
            Assert.Contains(runner.EventLog, e => e.Type == ModeEventType.Eliminated);

            // The authoritative movement validator must not flag legitimate (bot) movement.
            Assert.All(runner.Session.Roster.Slots, s => Assert.Equal(0, runner.Ledger.Strikes(s.PlayerId)));
        }

        [Fact]
        public void SoakFortySeededMatches()
        {
            // Balance + stability soak: every match completes, survival always eliminates someone and
            // legitimate movement never trips the anti-cheat validator.
            for (ulong seed = 1000; seed < 1040; seed++)
            {
                var runner = BotMatch(seed);
                var result = runner.RunToEnd(MaxTicks);
                Assert.True(result != null, "match did not finish, seed " + seed);
                Assert.Contains(runner.EventLog, e => e.Type == ModeEventType.Eliminated);
                Assert.All(runner.Session.Roster.Slots, s => Assert.Equal(0, runner.Ledger.Strikes(s.PlayerId)));
                Assert.True(runner.Tick < 30 * 60 * 8, "match too long: " + runner.Tick + " ticks, seed " + seed);
            }
        }

        [Fact]
        public void SameSeedGivesIdenticalResult()
        {
            var a = BotMatch(99).RunToEnd(MaxTicks).ToCanonicalJson();
            var b = BotMatch(99).RunToEnd(MaxTicks).ToCanonicalJson();
            Assert.Equal(a, b);
            var c = BotMatch(100).RunToEnd(MaxTicks).ToCanonicalJson();
            Assert.NotEqual(a, c);
        }

        [Fact]
        public void HumanSlotsAreFilledWithBotsUpToTarget()
        {
            var runner = new HeadlessMatchRunner(new GameRulesConfig(), 5);
            Assert.Equal(JoinResult.Joined, runner.AddHuman("u1", "Asha"));
            Assert.Equal(JoinResult.Joined, runner.AddHuman("u2", "Kabir"));
            runner.Start(10);
            Assert.Equal(10, runner.Session.Roster.Count);
            Assert.Equal(8, runner.Session.Roster.Slots.Count(s => s.IsBot));
        }
    }

    public class RosterAndReconnectTests
    {
        private static GameRulesConfig Rules() => new GameRulesConfig();

        [Fact]
        public void RosterRejectsDuplicatesOverflowAndLateJoiners()
        {
            var cfg = Rules().Match;
            var roster = new Roster(cfg, new Determinism.TickClock(30));
            for (int i = 0; i < 12; i++) Assert.Equal(JoinResult.Joined, roster.Join("u" + i, "n", 0));
            Assert.Equal(JoinResult.Full, roster.Join("u99", "n", 0));
            Assert.Equal(JoinResult.Duplicate, roster.Join("u3", "n", 0));
            roster.Lock();
            roster.Disconnect("u3", 10);
            Assert.Equal(JoinResult.MatchStarted, roster.Join("stranger", "n", 11));
        }

        [Fact]
        public void LeavingBeforeStartFreesTheSeat()
        {
            var roster = new Roster(Rules().Match, new Determinism.TickClock(30));
            roster.Join("a", "a", 0);
            roster.Disconnect("a", 1);
            Assert.Equal(0, roster.Count);
        }

        [Fact]
        public void DisconnectedPlayerIsAutopilotedAndCanReconnectWithinGrace()
        {
            var runner = new HeadlessMatchRunner(Rules(), 11);
            runner.AddHuman("human", "Meera");
            runner.Start(12);
            for (int i = 0; i < 30 * 20; i++) runner.Step();

            runner.Session.Roster.Disconnect("human", runner.Tick);
            var slot = runner.Session.Roster.Find("human");
            Assert.True(slot.IsAutopiloted);
            var before = runner.World.GetPosition("human");
            for (int i = 0; i < 30 * 10; i++) runner.Step();
            Assert.NotEqual(before, runner.World.GetPosition("human")); // autopilot kept playing

            Assert.Equal(JoinResult.Reconnected, runner.Session.Roster.Join("human", "Meera", runner.Tick));
            Assert.False(slot.IsAutopiloted);
            var result = runner.RunToEnd(30 * 60 * 12);
            Assert.False(result.Find("human").Abandoned);
        }

        [Fact]
        public void GraceExpiryAbandonsAndEndsMatchWhenNoHumansRemain()
        {
            var rules = Rules();
            var runner = new HeadlessMatchRunner(rules, 12);
            runner.AddHuman("solo", "Ravi");
            runner.Start(12);
            for (int i = 0; i < 30 * 5; i++) runner.Step();
            runner.Session.Roster.Disconnect("solo", runner.Tick);
            int grace = runner.Session.Clock.SecondsToTicks(rules.Match.ReconnectGraceSeconds);
            for (int i = 0; i <= grace + 1 && runner.Session.Phase != MatchPhase.MatchResults; i++) runner.Step();

            Assert.Equal(JoinResult.GraceExpired, runner.Session.Roster.Join("solo", "Ravi", runner.Tick));
            Assert.Equal(MatchPhase.MatchResults, runner.Session.Phase);
            Assert.True(runner.Session.EndedEarly);
            Assert.True(runner.Session.Result.Find("solo").Abandoned);
        }
    }

    public class AntiCheatTests
    {
        [Fact]
        public void TeleportHackIsRevertedAndStruck()
        {
            var runner = new HeadlessMatchRunner(new GameRulesConfig(), 21);
            runner.AddHuman("hacker", "x");
            runner.Start(12);
            while (!runner.Session.AcceptsMovement) runner.Step();
            for (int i = 0; i < 10; i++) runner.Step();

            // Simulate a compromised physics state: body suddenly 60 m ahead, right at the finish.
            var s = runner.World.Get("hacker");
            var legit = s.Position;
            s.Position = new Vec3(legit.X, 0, 79);
            runner.World.Set("hacker", s);
            runner.Step();

            Assert.Equal(1, runner.Ledger.Strikes("hacker"));
            Assert.True(runner.World.GetPosition("hacker").Z < 10);
            var escape = (EscapeTheClassroomRules)runner.Session.CurrentRules;
            Assert.False(escape.HasFinished("hacker"));
        }

        [Fact]
        public void ForgedSpeedInputCannotExceedMaxRunSpeed()
        {
            var cfg = new GameRulesConfig();
            var runner = new HeadlessMatchRunner(cfg, 22);
            runner.AddHuman("speeder", "x");
            uint seq = 0;
            // Raw packet with maximal values on both axes and every button bit set.
            runner.HumanInput = (id, tick) => new PlayerInput { Sequence = ++seq, MoveX = 127, MoveZ = 127, Buttons = (InputButtons)0xFF };
            runner.Start(12);
            float maxSeen = 0;
            for (int i = 0; i < 30 * 30; i++)
            {
                runner.Step();
                var st = runner.World.Get("speeder");
                if (st.Grounded && !st.Diving) maxSeen = Math.Max(maxSeen, st.Velocity.HorizontalMagnitude);
            }
            Assert.True(maxSeen <= cfg.Movement.MaxRunSpeed + 0.01f, "speed " + maxSeen);
            Assert.Equal(0, runner.Ledger.Strikes("speeder"));
        }

        [Fact]
        public void ReplayedPacketsAreIgnored()
        {
            var runner = new HeadlessMatchRunner(new GameRulesConfig(), 23);
            runner.AddHuman("replayer", "x");
            // Always resend sequence 1 with full forward input: only the first packet may count.
            runner.HumanInput = (id, tick) => new PlayerInput { Sequence = 1, MoveZ = 127 };
            runner.Start(12);
            while (!runner.Session.AcceptsMovement) runner.Step();
            var start = runner.World.GetPosition("replayer");
            for (int i = 0; i < 60; i++) runner.Step();
            Assert.True(Vec3.HorizontalDistance(start, runner.World.GetPosition("replayer")) < 1.0f);
        }
    }

    public class TokenTests
    {
        private static readonly byte[] Key = Encoding.UTF8.GetBytes("test-only-key-not-a-secret-0123456789");

        [Fact]
        public void JoinTicketRoundTrip()
        {
            var token = JoinTicketCodec.Issue(Key, new JoinTicket { MatchId = "m1", UserId = "u1", ExpiresAtUnix = 2000 });
            Assert.Equal(TicketError.None, JoinTicketCodec.Verify(Key, token, "m1", 1999, out var t));
            Assert.Equal("u1", t.UserId);
            Assert.Equal(TicketError.Expired, JoinTicketCodec.Verify(Key, token, "m1", 2001, out _));
            Assert.Equal(TicketError.WrongMatch, JoinTicketCodec.Verify(Key, token, "m2", 1000, out _));
            Assert.Equal(TicketError.BadSignature, JoinTicketCodec.Verify(Encoding.UTF8.GetBytes("other"), token, "m1", 1000, out _));
        }

        [Theory]
        [InlineData("")]
        [InlineData("abc")]
        [InlineData("a.b.c")]
        [InlineData("!!!.###")]
        public void MalformedTicketsAreRejected(string token)
        {
            var err = JoinTicketCodec.Verify(Key, token, "m1", 0, out _);
            Assert.True(err == TicketError.Malformed || err == TicketError.BadSignature);
        }

        [Fact]
        public void TamperedPayloadFailsSignature()
        {
            var token = JoinTicketCodec.Issue(Key, new JoinTicket { MatchId = "m1", UserId = "u1", ExpiresAtUnix = 2000 });
            var forged = Base64Url.Encode(Encoding.UTF8.GetBytes("v1|m1|admin|9999999999")) + token.Substring(token.IndexOf('.'));
            Assert.Equal(TicketError.BadSignature, JoinTicketCodec.Verify(Key, forged, "m1", 1000, out _));
        }

        /// <summary>Shared vector: backend/nakama/test/tickets.test.mjs asserts the same token from the TypeScript issuer.</summary>
        [Fact]
        public void CrossLanguageVector()
        {
            var token = JoinTicketCodec.Issue(Key, new JoinTicket { MatchId = "match-42", UserId = "user-7", ExpiresAtUnix = 1800000000 });
            Assert.Equal(SharedVector, token);
        }

        public const string SharedVector = "djF8bWF0Y2gtNDJ8dXNlci03fDE4MDAwMDAwMDA.BNqZkie-MFCSxGVdBaJFU6rXOxXRnU62XxCZJLCUx5w"; // computed independently with Python hmac

        [Fact]
        public void MatchResultSignatureCoversCanonicalJson()
        {
            var result = new MatchResult { MatchId = "m\"1", EndedAtUnix = 5, Modes = { "escape_classroom" } };
            result.Players.Add(new PlayerMatchResult { PlayerId = "u1", Placement = 1, TotalPoints = 12, RoundPlacements = { 1 } });
            var json = result.ToCanonicalJson();
            Assert.Equal("{\"v\":1,\"matchId\":\"m\\\"1\",\"region\":\"\",\"endedAt\":5,\"modes\":[\"escape_classroom\"],\"players\":[{\"id\":\"u1\",\"bot\":false,\"abandoned\":false,\"placement\":1,\"points\":12,\"rounds\":[1]}]}", json);
            var sig = MatchResultSigner.Sign(Key, json);
            Assert.True(MatchResultSigner.Verify(Key, json, sig));
            Assert.False(MatchResultSigner.Verify(Key, json.Replace("\"points\":12", "\"points\":99"), sig));
            Assert.False(MatchResultSigner.Verify(Key, json, "not base64!"));
        }
    }
}
