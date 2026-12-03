using System.Collections.Generic;
using System.Linq;
using RimWorld.Planet;
using Verse;

namespace OPR
{
    /// <summary>
    /// 名册数据源：汇总所有据点、殖民地地图与商队中的己方人类（殖民者/囚犯/奴隶）。
    /// 数据按游戏刻做短期缓存（默认每 120 tick 重建一次），避免每帧遍历世界物体。
    /// </summary>
    public static class RosterPawns
    {
        private const int RebuildIntervalTicks = 120;

        private static List<Pawn> cached;
        private static Dictionary<Pawn, WorldObject> outpostOf;
        private static Dictionary<Pawn, Caravan> caravanOf;
        private static int lastBuildTick = -999999;

        /// <summary>每次重建都会 +1，窗口据此判断是否需要让表格刷新。</summary>
        public static int Version { get; private set; }

        public static List<Pawn> All
        {
            get
            {
                EnsureFresh();
                return cached;
            }
        }

        public static void SetDirty()
        {
            cached = null;
        }

        public static void EnsureFresh()
        {
            int now = Find.TickManager.TicksGame;
            if (cached != null && now - lastBuildTick < RebuildIntervalTicks) return;
            Rebuild();
        }

        private static void Rebuild()
        {
            var list = new List<Pawn>();
            var seen = new HashSet<int>();

            outpostOf = new Dictionary<Pawn, WorldObject>();
            caravanOf = new Dictionary<Pawn, Caravan>();

            // 1) 据点里的人物（名册的核心关注对象，排在最前）
            foreach (WorldObject outpost in VOEBridge.AllOutposts())
            {
                foreach (Pawn pawn in VOEBridge.AllPawnsOf(outpost))
                {
                    if (AddHumanlike(pawn, list, seen))
                    {
                        outpostOf[pawn] = outpost;
                    }
                }
            }

            // 2) 各张地图上的：自由殖民者、囚犯、奴隶
            foreach (Map map in Find.Maps)
            {
                foreach (Pawn pawn in map.mapPawns.FreeColonists)
                {
                    AddHumanlike(pawn, list, seen);
                }
                foreach (Pawn pawn in map.mapPawns.PrisonersOfColony)
                {
                    AddHumanlike(pawn, list, seen);
                }
                foreach (Pawn pawn in map.mapPawns.SlavesOfColonySpawned)
                {
                    AddHumanlike(pawn, list, seen);
                }
            }

            // 3) 商队中的人物
            foreach (Caravan caravan in Find.WorldObjects.AllWorldObjects.OfType<Caravan>())
            {
                foreach (Pawn pawn in caravan.PawnsListForReading)
                {
                    if (AddHumanlike(pawn, list, seen))
                    {
                        caravanOf[pawn] = caravan;
                    }
                }
            }

            cached = list;
            lastBuildTick = Find.TickManager.TicksGame;
            Version++;
        }

        private static bool AddHumanlike(Pawn pawn, List<Pawn> list, HashSet<int> seen)
        {
            if (pawn == null || pawn.Dead || pawn.RaceProps == null || !pawn.RaceProps.Humanlike)
            {
                return false;
            }
            if (!seen.Add(pawn.thingIDNumber))
            {
                return false;
            }
            list.Add(pawn);
            return true;
        }

        /// <summary>人物当前所在位置的短名称（据点名/殖民地名/商队名）。</summary>
        public static string LocationLabel(Pawn pawn)
        {
            EnsureFresh();

            if (pawn.Spawned && pawn.Map != null)
            {
                return pawn.Map.Parent != null ? pawn.Map.Parent.LabelShortCap : "?";
            }
            if (outpostOf != null && outpostOf.TryGetValue(pawn, out WorldObject outpost) && outpost != null)
            {
                return VOEBridge.OutpostName(outpost);
            }
            if (caravanOf != null && caravanOf.TryGetValue(pawn, out Caravan caravan) && caravan != null)
            {
                return caravan.LabelShortCap;
            }
            return "OPR.Location.World".Translate();
        }

        /// <summary>人物所在的据点；不在任何据点时返回 null。</summary>
        public static WorldObject OutpostOf(Pawn pawn)
        {
            EnsureFresh();
            return outpostOf != null && outpostOf.TryGetValue(pawn, out WorldObject outpost) ? outpost : null;
        }

        /// <summary>人物所在的商队；不在任何商队时返回 null。</summary>
        public static Caravan CaravanOf(Pawn pawn)
        {
            EnsureFresh();
            return caravanOf != null && caravanOf.TryGetValue(pawn, out Caravan caravan) ? caravan : null;
        }

        /// <summary>点击位置列时镜头跳转的目标；返回 null 表示无可跳转目标。</summary>
        public static WorldObject JumpTarget(Pawn pawn)
        {
            EnsureFresh();

            if (pawn.Spawned && pawn.Map != null)
            {
                return pawn.Map.Parent;
            }
            if (outpostOf != null && outpostOf.TryGetValue(pawn, out WorldObject outpost) && outpost != null)
            {
                return outpost;
            }
            if (caravanOf != null && caravanOf.TryGetValue(pawn, out Caravan caravan) && caravan != null)
            {
                return caravan;
            }
            return null;
        }
    }
}
