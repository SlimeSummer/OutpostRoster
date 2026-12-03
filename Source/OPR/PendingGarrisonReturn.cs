using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace OPR
{
    /// <summary>
    /// 一次"走到地图边缘再空投回据点"的进行中流程。
    /// 创建时给人员下达原版离图任务（LordJob_ExitMapNear，与商队出发同机制，
    /// 会自动寻路、健康成员会抬走倒地成员）；Tick 中监测人员离图，
    /// 每有一人离开边缘（此时才真正具备发射条件）即从原据点扣燃料，
    /// 并从世界层发射一个回收舱飞往原据点。
    /// 奴隶等特殊身份不受玩家离图 Lord 控制（会在边缘无限徘徊），
    /// 因此在边缘滞留超时后强制其消失并发射回收舱。
    /// 随存档深保存（lord/工作随地图存档恢复，本对象只负责继续监测与发射）。
    /// </summary>
    public class PendingGarrisonReturn : IExposable
    {
        /// <summary>边缘滞留强制消失的 tick 数（读模组设置 forceExitHours，默认 1 小时 = 2500 tick）。</summary>
        private static int ForceExitTicks
        {
            get { return (int)(OPR_Settings.forceExitHours * 2500f); }
        }

        /// <summary>无论人在哪，启动送回后超过此时长仍活着未离图就强制消失（固定为边缘超时的 4 倍）。</summary>
        private static int AbsoluteTimeoutTicks
        {
            get { return ForceExitTicks * 4; }
        }

        private MapParent mapParent;
        private PlanetTile originTile;
        private WorldObject home;
        private List<Pawn> pawns = new List<Pawn>();
        private IntVec3 exitCell = IntVec3.Invalid;
        private int fuelPerPawn;

        /// <summary>本流程已进行的 tick 数（不存档，读档后重新计时）。</summary>
        private int elapsed;

        /// <summary>各人员在地图边缘累计滞留的 tick 数（累计不重置，不存档）。</summary>
        private readonly Dictionary<Pawn, int> edgeTicks = new Dictionary<Pawn, int>();

        public PendingGarrisonReturn() { }

        public PendingGarrisonReturn(List<Pawn> pawns, Map map, WorldObject home, int fuelPerPawn)
        {
            this.pawns = new List<Pawn>(pawns);
            this.mapParent = map.Parent;
            this.originTile = map.Tile;
            this.home = home;
            this.fuelPerPawn = fuelPerPawn;

            // 出发点选在"朝目标据点方向"的地图边缘
            Rot4 rot = Find.WorldGrid.GetRotFromTo(map.Tile, home.Tile);
            exitCell = CellFinder.RandomEdgeCell(rot, map);

            foreach (Pawn p in this.pawns)
            {
                if (p.drafter != null) p.drafter.Drafted = false;
                p.jobs?.ClearQueuedJobs();
            }
            LordMaker.MakeNewLord(Faction.OfPlayer,
                new LordJob_ExitMapNear(exitCell, LocomotionUrgency.Jog), map, this.pawns);
        }

        /// <summary>由 GarrisonTracker 每世界 tick 调用；全部人员离开（或死亡）后返回 true。</summary>
        public bool Tick()
        {
            elapsed++;
            for (int i = pawns.Count - 1; i >= 0; i--)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || p.Destroyed)
                {
                    pawns.RemoveAt(i);
                    continue;
                }

                if (p.Spawned)
                {
                    // 奴隶等身份不受离图 Lord 控制，会沿边缘徘徊反复改路径——
                    // 徘徊时会短暂走出判定范围，因此边缘计时改为"累计"（不重置），
                    // 累计满 1 小时强制消失；另有 4 小时总超时兜底（即使一直不在边缘）
                    if (NearMapEdge(p))
                    {
                        int stuck;
                        edgeTicks.TryGetValue(p, out stuck);
                        edgeTicks[p] = stuck + 1;
                    }
                    if (edgeTicks.TryGetValue(p, out int t) && t >= ForceExitTicks
                        || elapsed >= AbsoluteTimeoutTicks)
                    {
                        pawns.RemoveAt(i);
                        ForceExit(p);
                        LaunchOne(p);
                    }
                    continue;
                }

                // LordJob 离图完成时 pawn 不再 Spawned，才具备发射条件
                pawns.RemoveAt(i);
                LaunchOne(p);
            }
            return pawns.Count == 0;
        }

        /// <summary>距地图边缘 6 格以内视为"在边缘"。</summary>
        private static bool NearMapEdge(Pawn p)
        {
            Map m = p.Map;
            if (m == null) return false;
            const int margin = 6;
            return p.Position.x <= margin || p.Position.z <= margin
                || p.Position.x >= m.Size.x - 1 - margin
                || p.Position.z >= m.Size.z - 1 - margin;
        }

        /// <summary>强制离图：脱离 lord 后直接消失（用于不受原版离图任务控制的人员）。</summary>
        private static void ForceExit(Pawn p)
        {
            Lord lord = p.GetLord();
            if (lord != null)
            {
                lord.Notify_PawnLost(p, PawnLostCondition.Vanished);
            }
            p.DeSpawn(DestroyMode.Vanish);
        }

        /// <summary>人员已离图（正常或强制）后：取出收容、扣燃料、发射回收舱、发消息。</summary>
        private void LaunchOne(Pawn p)
        {
            // 走出据点地图边缘时可能被 VOE 自动收回该据点容器（而非成为世界 pawn）；
            // 若发生，先从收容据点取出，避免被错误加入访问中的据点
            foreach (WorldObject op in VOEBridge.AllOutposts())
            {
                if (VOEBridge.ThingsOf(op).Contains(p))
                {
                    VOEBridge.RemovePawn(op, p);
                    break;
                }
            }

            // 此刻才真正扣燃料。库存不足时扣光现有库存仍发射（人已离图，不能滞留在世界层）
            bool enough = BatchOps.ConsumeFuel(home, fuelPerPawn);
            BatchOps.LaunchReturnPods(new List<Pawn> { p }, originTile, home);
            if (enough)
            {
                Messages.Message("OPR.Garrison.Returned".Translate(1), MessageTypeDefOf.PositiveEvent, false);
            }
            else
            {
                Messages.Message("OPR.Garrison.ReturnedFuelShort".Translate(
                    VOEBridge.OutpostName(home), fuelPerPawn), MessageTypeDefOf.NegativeEvent, false);
            }
        }

        public void ExposeData()
        {
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Values.Look(ref originTile, "originTile");
            Scribe_References.Look(ref home, "home");
            Scribe_Collections.Look(ref pawns, "pawns", LookMode.Reference);
            Scribe_Values.Look(ref exitCell, "exitCell", IntVec3.Invalid);
            Scribe_Values.Look(ref fuelPerPawn, "fuelPerPawn");
            if (pawns == null) pawns = new List<Pawn>();
        }
    }
}
