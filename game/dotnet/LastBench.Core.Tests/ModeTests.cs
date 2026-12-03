using System.Linq;
using LastBench.Core.Config;
using LastBench.Core.Geometry;
using LastBench.Core.Modes;
using Xunit;

namespace LastBench.Core.Tests
{
    public class EscapeTheClassroomTests
    {
        private static (EscapeTheClassroomRules, ScriptedWorld, RoundContext) Setup(int players = 4)
        {
            var w = new ScriptedWorld();
            var ctx = TestUtil.Context(ModeIds.EscapeTheClassroom, w, players);
            var r = new EscapeTheClassroomRules(new EscapeClassroomConfig());
            r.Begin(ctx);
            return (r, w, ctx);
        }

        [Fact]
        public void BeginPlacesEveryoneOnDistinctSpawns()
        {
            var (_, w, ctx) = Setup(12);
            Assert.Equal(12, ctx.Participants.Select(p => w.Pos[p]).Distinct().Count());
        }

        [Fact]
        public void CannotFinishWithoutCheckpointsInOrder()
        {
            var (r, w, ctx) = Setup();
            var cheater = ctx.Participants[0];
            w.Pos[cheater] = ctx.Layout.Finish.Center; // shortcut / teleport straight to the finish
            r.Tick(1);
            Assert.False(r.HasFinished(cheater));

            // Touch checkpoint 2 before 1: still only the first checkpoint counts.
            w.Pos[cheater] = ctx.Layout.Checkpoints[1].Center;
            r.Tick(2);
            Assert.Equal(0, r.NextCheckpointIndex(cheater));
        }

        [Fact]
        public void LegitRunFinishesAndRanksFirst()
        {
            var (r, w, ctx) = Setup();
            var p = ctx.Participants[2];
            int t = 1;
            foreach (var c in ctx.Layout.Checkpoints) { w.Pos[p] = c.Center; r.Tick(t++); }
            w.Pos[p] = ctx.Layout.Finish.Center;
            r.Tick(t++);
            Assert.True(r.HasFinished(p));
            var s = r.GetStandings();
            Assert.Equal(p, s[0].PlayerId);
            Assert.Equal(1, s[0].Placement);
            Assert.True(s[0].Completed);
            Assert.Equal(4, s.Count);
        }

        [Fact]
        public void FallingRespawnsAtLastCheckpoint()
        {
            var (r, w, ctx) = Setup();
            var p = ctx.Participants[0];
            w.Pos[p] = ctx.Layout.Checkpoints[0].Center;
            r.Tick(1);
            w.Pos[p] = new Vec3(0, -20, 31);
            r.Tick(2);
            var cp = ctx.Layout.Checkpoints[0].Center;
            Assert.Equal(cp.Z, w.Pos[p].Z);
            Assert.Equal(0f, w.Pos[p].Y);
            Assert.Contains(r.DrainEvents(), e => e.Type == ModeEventType.Respawned && e.PlayerId == p);
        }

        [Fact]
        public void NaNPositionIsTreatedAsFallNotCrash()
        {
            var (r, w, ctx) = Setup();
            w.Pos[ctx.Participants[0]] = new Vec3(float.NaN, 0, 0);
            r.Tick(1);
            Assert.True(w.Pos[ctx.Participants[0]].IsFinite);
        }

        [Fact]
        public void RoundEndsAtTimeLimit()
        {
            var (r, _, _) = Setup();
            int limit = TestUtil.Clock.SecondsToTicks(new EscapeClassroomConfig().TimeLimitSeconds);
            r.Tick(limit - 1);
            Assert.False(r.IsFinished);
            r.Tick(limit);
            Assert.True(r.IsFinished);
        }
    }

    public class TeacherIsComingTests
    {
        private static (TeacherIsComingRules, ScriptedWorld, RoundContext) Setup()
        {
            var w = new ScriptedWorld();
            var ctx = TestUtil.Context(ModeIds.TeacherIsComing, w, 3);
            var r = new TeacherIsComingRules(new TeacherIsComingConfig());
            r.Begin(ctx);
            return (r, w, ctx);
        }

        private static int AdvanceUntil(TeacherIsComingRules r, TeacherPhase phase, int t)
        {
            while (r.Phase != phase) r.Tick(++t);
            return t;
        }

        [Fact]
        public void PhasesCycleWithWarningBeforeWatching()
        {
            var (r, _, _) = Setup();
            var seen = new System.Collections.Generic.List<TeacherPhase>();
            int t = 0;
            for (int i = 0; i < 30 * 30; i++)
            {
                r.Tick(++t);
                if (seen.Count == 0 || seen[seen.Count - 1] != r.Phase) seen.Add(r.Phase);
            }
            for (int i = 1; i < seen.Count; i++)
            {
                if (seen[i] == TeacherPhase.Watching) Assert.Equal(TeacherPhase.Warning, seen[i - 1]);
            }
            Assert.Contains(TeacherPhase.Watching, seen);
        }

        [Fact]
        public void MovingVisiblePlayerIsCaughtOnlyAfterGrace()
        {
            var (r, w, ctx) = Setup();
            var mover = ctx.Participants[0];
            var hider = ctx.Participants[1];
            var still = ctx.Participants[2];
            int t = AdvanceUntil(r, TeacherPhase.Watching, 0);

            w.Pos[mover] = new Vec3(100, 0, 20);
            w.Vel[mover] = new Vec3(4, 0, 0);
            w.Pos[hider] = ctx.Layout.HideZones[0].Center;
            w.Vel[hider] = new Vec3(4, 0, 0);
            w.Pos[still] = new Vec3(102, 0, 20);

            r.Tick(++t); // inside the grace window
            Assert.Equal(0, r.CaughtCount(mover));

            int grace = TestUtil.Clock.SecondsToTicks(new TeacherIsComingConfig().WatchGraceSeconds);
            for (int i = 0; i < grace; i++) r.Tick(++t);
            Assert.Equal(1, r.CaughtCount(mover));
            Assert.Equal(0, r.CaughtCount(hider));
            Assert.Equal(0, r.CaughtCount(still));
            Assert.True(w.Pos[mover].Z < 5); // sent back to the start
        }

        [Fact]
        public void ExitRequiresPages()
        {
            var (r, w, ctx) = Setup();
            var p = ctx.Participants[0];
            w.Pos[p] = ctx.Layout.Exit.Center;
            r.Tick(1);
            Assert.False(r.HasFinished(p));
            int t = 2;
            for (int i = 0; i < 3; i++) { w.Pos[p] = ctx.Layout.PageZones[i].Center; r.Tick(t++); }
            Assert.Equal(3, r.PagesCollected(p));
            w.Pos[p] = ctx.Layout.Exit.Center;
            r.Tick(t);
            Assert.True(r.HasFinished(p));
            Assert.Equal(p, r.GetStandings()[0].PlayerId);
        }

        [Fact]
        public void SameSeedSameTeacherSchedule()
        {
            string Run()
            {
                var (r, _, _) = Setup();
                var sb = new System.Text.StringBuilder();
                for (int t = 1; t < 2000; t++) { r.Tick(t); sb.Append((int)r.Phase); }
                return sb.ToString();
            }
            Assert.Equal(Run(), Run());
        }
    }

    public class CrazyObstacleRaceTests
    {
        private static (CrazyObstacleRaceRules, ScriptedWorld, RoundContext) Setup(int players)
        {
            var w = new ScriptedWorld();
            var ctx = TestUtil.Context(ModeIds.CrazyObstacleRace, w, players);
            var r = new CrazyObstacleRaceRules(new CrazyObstacleRaceConfig());
            r.Begin(ctx);
            return (r, w, ctx);
        }

        [Fact]
        public void TilesAreWarnedBeforeTheyDrop()
        {
            var (r, _, _) = Setup(4);
            var warnedAt = new System.Collections.Generic.Dictionary<int, int>();
            for (int t = 1; t < 30 * 60; t++)
            {
                r.Tick(t);
                foreach (var e in r.DrainEvents())
                {
                    if (e.Type == ModeEventType.TileWarned) warnedAt[e.Value] = e.Tick;
                    if (e.Type == ModeEventType.TileDropped)
                    {
                        Assert.True(warnedAt.ContainsKey(e.Value), "tile dropped without warning");
                        Assert.True(e.Tick - warnedAt[e.Value] >= TestUtil.Clock.SecondsToTicks(new CrazyObstacleRaceConfig().TileWarningSeconds));
                    }
                }
            }
            Assert.NotEmpty(warnedAt);
        }

        [Fact]
        public void ArenaNeverFullyDisappears()
        {
            var (r, _, _) = Setup(12);
            for (int t = 1; t < 30 * 200; t++) r.Tick(t);
            int solid = Enumerable.Range(0, r.TileCount).Count(i => r.GetTile(i) != TileState.Dropped);
            Assert.True(solid >= 2, "arena must never fully disappear");
        }

        [Fact]
        public void EliminationOrderDecidesPlacementAndSurvivorsTie()
        {
            var (r, w, ctx) = Setup(8);
            var ps = ctx.Participants;
            // Eliminate 6 players one by one (more than the 25% survivor target allows).
            int t = 1;
            for (int i = 0; i < 6; i++)
            {
                w.Pos[ps[i]] = new Vec3(200, -50, 0);
                r.Tick(t++);
                if (r.IsFinished) break;
            }
            Assert.True(r.IsFinished);
            var s = r.GetStandings();
            Assert.Equal(1, s.First(x => x.PlayerId == ps[7]).Placement);
            Assert.Equal(1, s.First(x => x.PlayerId == ps[6]).Placement); // survivors share first place
            Assert.Equal(3, s.First(x => x.PlayerId == ps[5]).Placement); // last eliminated
            Assert.Equal(8, s.First(x => x.PlayerId == ps[0]).Placement); // first eliminated
        }

        [Fact]
        public void DroppedTileHasNoGround()
        {
            var (r, _, _) = Setup(4);
            int t = 1;
            while (Enumerable.Range(0, r.TileCount).All(i => r.GetTile(i) != TileState.Dropped)) r.Tick(t++);
            int dropped = Enumerable.Range(0, r.TileCount).First(i => r.GetTile(i) == TileState.Dropped);
            Assert.Null(r.GroundHeightAt(r.TileCenter(dropped)));
        }

        [Fact]
        public void SweeperHitsGroundedPlayersButNotJumpingOnes()
        {
            var (r, w, ctx) = Setup(2);
            var grounded = ctx.Participants[0];
            var jumper = ctx.Participants[1];
            int t = 1;
            while (!r.SweeperActive) { w.Pos[grounded] = new Vec3(204, 0, 0); w.Pos[jumper] = new Vec3(204, 1.2f, 0.1f); r.Tick(t++); }
            for (int i = 0; i < 30 * 8 && !w.Knocked.Contains(grounded); i++)
            {
                w.Pos[grounded] = new Vec3(204, 0, 0);
                w.Pos[jumper] = new Vec3(204, 1.2f, 0.1f); // permanently "in the air" above the broom
                r.Tick(t++);
            }
            Assert.Contains(grounded, w.Knocked);
            Assert.DoesNotContain(jumper, w.Knocked);
        }
    }
}
