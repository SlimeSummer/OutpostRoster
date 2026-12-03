using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace OPR
{
    /// <summary>
    /// 一条临时派遣记录：人员 + 其所属据点。深保存；
    /// pawn 与据点均用交叉引用（Scribe_References），
    /// 因此人员在运输舱内、殖民地图上、读档后都能正确解析。
    /// </summary>
    public class GarrisonEntry : IExposable
    {
        public Pawn pawn;
        public WorldObject home;

        public GarrisonEntry() { }

        public GarrisonEntry(Pawn pawn, WorldObject home)
        {
            this.pawn = pawn;
            this.home = home;
        }

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_References.Look(ref home, "home");
        }
    }

    /// <summary>
    /// 临时派遣（驻防）标记组件：记录"某人空投时隶属哪个据点"。
    /// 由 RimWorld 的 WorldComponent 自动发现机制实例化（无需 XML 注册），
    /// 通过 ExposeData 随存档持久化。
    /// 直接持有 Pawn 引用而非 thingIDNumber 反查——WorldPawns 只登记不在地图上的
    /// 人员，落地殖民地图后反查会失败导致标记被误删。
    /// </summary>
    public class GarrisonTracker : WorldComponent
    {
        private static GarrisonTracker cached;

        public GarrisonTracker(World world) : base(world)
        {
            cached = this;
        }

        public static GarrisonTracker Current
        {
            get
            {
                if (cached == null && Find.World != null)
                {
                    cached = Find.World.GetComponent<GarrisonTracker>();
                }
                return cached;
            }
        }

        private List<GarrisonEntry> entries = new List<GarrisonEntry>();

        /// <summary>进行中的"走到边缘再空投返回"流程。</summary>
        private List<PendingGarrisonReturn> pendingReturns = new List<PendingGarrisonReturn>();

        /// <summary>启动一次送回：人员开始走向地图边缘，离图后自动空投回据点（燃料离图时扣）。</summary>
        public void StartReturn(List<Pawn> pawns, Map map, WorldObject home, int fuelPerPawn)
        {
            pendingReturns.Add(new PendingGarrisonReturn(pawns, map, home, fuelPerPawn));
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            for (int i = pendingReturns.Count - 1; i >= 0; i--)
            {
                if (pendingReturns[i].Tick())
                {
                    pendingReturns.RemoveAt(i);
                    RosterPawns.SetDirty();
                }
            }
        }

        public void Mark(Pawn pawn, WorldObject outpost)
        {
            if (pawn == null || outpost == null) return;
            entries.RemoveAll(e => e.pawn == pawn);
            entries.Add(new GarrisonEntry(pawn, outpost));
        }

        public void Unmark(Pawn pawn)
        {
            if (pawn != null) entries.RemoveAll(e => e.pawn == pawn);
        }

        public bool IsMarked(Pawn pawn)
        {
            return pawn != null && entries.Any(e => e.pawn == pawn);
        }

        /// <summary>读取某人的所属据点；未标记返回 null。</summary>
        public WorldObject HomeOutpostOf(Pawn pawn)
        {
            if (pawn == null) return null;
            GarrisonEntry entry = entries.FirstOrDefault(e => e.pawn == pawn);
            return entry?.home;
        }

        /// <summary>
        /// 当前有效的临时派遣名单：过滤掉死亡/销毁/据点已废弃的条目，
        /// 无效条目同时从记录中清除。
        /// 注意：直接用 Pawn 引用判断，不查 WorldPawns（它不含地图上的人员）。
        /// </summary>
        public List<KeyValuePair<Pawn, WorldObject>> ActiveEntries()
        {
            var result = new List<KeyValuePair<Pawn, WorldObject>>();
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                GarrisonEntry e = entries[i];
                bool pawnInvalid = e.pawn == null || e.pawn.Dead || e.pawn.Destroyed;
                bool homeInvalid = e.home == null || e.home.Destroyed || !Find.WorldObjects.Contains(e.home);
                if (pawnInvalid || homeInvalid)
                {
                    entries.RemoveAt(i);
                    continue;
                }
                result.Add(new KeyValuePair<Pawn, WorldObject>(e.pawn, e.home));
            }
            return result;
        }

        public int ActiveCount()
        {
            return ActiveEntries().Count;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref entries, "garrisonEntries", LookMode.Deep);
            Scribe_Collections.Look(ref pendingReturns, "pendingReturns", LookMode.Deep);
            if (entries == null) entries = new List<GarrisonEntry>();
            if (pendingReturns == null) pendingReturns = new List<PendingGarrisonReturn>();
        }
    }
}
