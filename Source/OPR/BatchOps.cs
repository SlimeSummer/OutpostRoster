using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// M2 批量操作：基于复选框列的选中集合，提供
    /// 1) 转移人员（RemovePawn → MakeCaravan → 自动出发，弹世界地图选目的地）
    /// 2) 空投舱（RemovePawn → TravellingTransporters，严格规则：需运输舱研究 + 据点库存扣燃料；
    ///    燃料费率与最大距离读模组设置：基准每人每格 fuelPerPawnPerTile（默认 10）、
    ///    普通据点最大 maxAirdropRange（默认 60）；勾选"防御据点补丁"后防御据点燃料半价且不限距离；
    ///    选点时鼠标旁实时显示燃料需求）
    /// 3) 临时派遣（驻防）：空投时勾选"临时派遣"即记录人员所属据点，
    ///    之后可通过"临时人员"窗口随时空投送回（消耗原据点燃料）或留下。
    /// 参考 VEF Outpost_Defensive 的原版空投实现。
    /// 跨据点混合选择时按据点分组分别执行。
    /// </summary>
    public static class BatchOps
    {
        /// <summary>选中的人员（thingIDNumber 集合），会话级。</summary>
        public static HashSet<int> Selected = new HashSet<int>();

        /// <summary>工具栏"临时派遣"复选框状态；只对空投舱生效，空投执行后自动复位。</summary>
        public static bool TempDispatch;

        public static void ClearSelection()
        {
            Selected.Clear();
        }

        /// <summary>某据点的空投燃料费率（防御据点补丁生效时半价，向下取整最低 1）。</summary>
        public static int FuelRateFor(WorldObject outpost)
        {
            if (OPR_Settings.defensivePatch && VOEBridge.IsDefensiveOutpost(outpost))
            {
                return Mathf.Max(1, OPR_Settings.fuelPerPawnPerTile / 2);
            }
            return OPR_Settings.fuelPerPawnPerTile;
        }

        /// <summary>某据点是否在空投射程内（防御据点补丁生效时不限距离）。</summary>
        public static bool InAirdropRange(WorldObject outpost, PlanetTile destTile)
        {
            if (OPR_Settings.defensivePatch && VOEBridge.IsDefensiveOutpost(outpost)) return true;
            return (int)Find.WorldGrid.ApproxDistanceInTiles(outpost.Tile, destTile) <= OPR_Settings.maxAirdropRange;
        }

        /// <summary>当前选中且位于据点中的人员数量（工具栏按钮显示用）。</summary>
        public static int OutpostPawnCount()
        {
            int n = 0;
            foreach (Pawn pawn in RosterPawns.All)
            {
                if (Selected.Contains(pawn.thingIDNumber) && RosterPawns.OutpostOf(pawn) != null)
                {
                    n++;
                }
            }
            return n;
        }

        /// <summary>把选中且在据点中的人员按所属据点分组；无有效选择时返回空字典。</summary>
        private static Dictionary<WorldObject, List<Pawn>> GroupsByOutpost()
        {
            var groups = new Dictionary<WorldObject, List<Pawn>>();
            foreach (Pawn pawn in RosterPawns.All)
            {
                if (!Selected.Contains(pawn.thingIDNumber)) continue;
                WorldObject outpost = RosterPawns.OutpostOf(pawn);
                if (outpost == null) continue;
                if (!groups.TryGetValue(outpost, out List<Pawn> list))
                {
                    list = new List<Pawn>();
                    groups[outpost] = list;
                }
                list.Add(pawn);
            }
            return groups;
        }

        /// <summary>运输舱研究是否完成。</summary>
        public static bool ResearchReady
        {
            get
            {
                ResearchProjectDef def = DefDatabase<ResearchProjectDef>.GetNamed("TransportPod", false);
                return def != null && def.IsFinished;
            }
        }

        /// <summary>按各组费率估算把所有选中组空投到 destTile 的总燃料需求。</summary>
        private static int FuelEstimate(Dictionary<WorldObject, List<Pawn>> groups, PlanetTile destTile)
        {
            int total = 0;
            foreach (KeyValuePair<WorldObject, List<Pawn>> group in groups)
            {
                int dist = (int)Find.WorldGrid.ApproxDistanceInTiles(group.Key.Tile, destTile);
                total += group.Value.Count * FuelRateFor(group.Key) * dist;
            }
            return total;
        }

        /// <summary>选点时显示在鼠标旁的燃料需求文本（含超范围提示）。</summary>
        private static string TargeterLabel(Dictionary<WorldObject, List<Pawn>> groups, PlanetTile destTile)
        {
            int blocked = groups.Count(g => !InAirdropRange(g.Key, destTile));
            if (blocked == groups.Count)
            {
                // 全部出发组都超范围：只显示红色警告
                return ColoredText.Colorize(
                    "OPR.Airdrop.OutOfRange".Translate(OPR_Settings.maxAirdropRange), ColorLibrary.RedReadable);
            }
            string text = "OPR.Targeter.Fuel".Translate(FuelEstimate(groups, destTile)).ToString();
            if (blocked > 0)
            {
                text += "\n" + ColoredText.Colorize(
                    "OPR.Airdrop.PartialOutOfRange".Translate(blocked), ColorLibrary.RedReadable);
            }
            return text;
        }

        /// <summary>地图层选落点时在鼠标旁绘制燃料需求（Targeter.onGuiAction）。</summary>
        private static void DrawFuelLabel(Dictionary<WorldObject, List<Pawn>> groups, PlanetTile destTile)
        {
            Text.Font = GameFont.Small;
            Vector2 pos = Event.current.mousePosition;
            Rect rect = new Rect(pos.x + 20f, pos.y + 8f, 160f, Text.LineHeight);
            Widgets.Label(rect, "OPR.Targeter.Fuel".Translate(FuelEstimate(groups, destTile)).ToString());
        }

        /// <summary>公共入口：确认后执行 next（含"撤出最后一人将废弃据点"确认框）。</summary>
        private static void ConfirmThen(Dictionary<WorldObject, List<Pawn>> groups, Action next)
        {
            var dismissed = groups.Where(g => VOEBridge.PawnCountOf(g.Key) - g.Value.Count <= 0).ToList();
            if (dismissed.Count > 0)
            {
                string names = string.Join("、", dismissed.Select(g => VOEBridge.OutpostName(g.Key)).ToArray());
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "OPR.Recall.LastConfirm".Translate(names),
                    next,
                    true));
            }
            else
            {
                next();
            }
        }

        // ==================== 转移人员 ====================

        public static void BeginRecall()
        {
            Dictionary<WorldObject, List<Pawn>> groups = GroupsByOutpost();
            if (groups.Count == 0)
            {
                Messages.Message("OPR.Batch.None".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            ConfirmThen(groups, delegate
            {
                // 跳到出发据点所在格（会切换到世界视图），随后进入目标选择
                CameraJumper.TryJump(new GlobalTargetInfo(groups.First().Key.Tile));
                Messages.Message("OPR.Targeter.Recall".Translate(), MessageTypeDefOf.NeutralEvent, false);
                Find.WorldTargeter.BeginTargeting(
                    delegate (GlobalTargetInfo target)
                    {
                        if (!target.IsValid) return false;
                        ExecuteRecall(groups, target.Tile);
                        return true;
                    },
                    false, null, false, null, null,
                    delegate (GlobalTargetInfo target)
                    {
                        // CanReach 已排除海洋等不可通行区域
                        return target.IsValid &&
                               Find.WorldReachability.CanReach(groups.First().Key.Tile, target.Tile);
                    });
            });
        }

        private static void ExecuteRecall(Dictionary<WorldObject, List<Pawn>> groups, PlanetTile destTile)
        {
            int sent = 0;
            foreach (KeyValuePair<WorldObject, List<Pawn>> group in groups.ToList())
            {
                var caravanPawns = new List<Pawn>();
                foreach (Pawn pawn in group.Value)
                {
                    caravanPawns.Add(VOEBridge.RemovePawn(group.Key, pawn));
                }
                // 目标格为玩家定居点时商队自动入城；否则商队走到该格待命
                Caravan caravan = CaravanMaker.MakeCaravan(caravanPawns, Faction.OfPlayer, group.Key.Tile, true);
                if (Find.WorldObjects.SettlementAt(destTile) is Settlement settlement && settlement.Visitable)
                {
                    caravan.pather.StartPath(destTile, new CaravanArrivalAction_Enter(settlement));
                }
                else
                {
                    caravan.pather.StartPath(destTile, null);
                }
                sent += caravanPawns.Count;
            }

            AfterOperation("OPR.Recall.Sent".Translate(sent));
        }

        // ==================== 空投舱 ====================

        public static void BeginAirdrop()
        {
            if (!ResearchReady)
            {
                Messages.Message("OPR.Airdrop.NeedResearch".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            Dictionary<WorldObject, List<Pawn>> groups = GroupsByOutpost();
            if (groups.Count == 0)
            {
                Messages.Message("OPR.Batch.None".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            ConfirmThen(groups, delegate
            {
                CameraJumper.TryJump(new GlobalTargetInfo(groups.First().Key.Tile));
                Messages.Message("OPR.Targeter.Airdrop".Translate(), MessageTypeDefOf.NeutralEvent, false);
                Find.WorldTargeter.BeginTargeting(
                    delegate (GlobalTargetInfo target)
                    {
                        // 目标1：VOE 据点 → 空投后直接加入该据点
                        if (target.HasWorldObject && VOEBridge.IsOutpost(target.WorldObject))
                        {
                            ExecuteAirdrop(groups, target.Tile, null, target.WorldObject, null);
                            return true;
                        }
                        // 目标2：有殖民者的玩家地图 → 进入地图选择具体落点
                        if (target.HasWorldObject && target.WorldObject is MapParent parent &&
                            parent.HasMap && parent.Map.mapPawns.AnyFreeColonistSpawned)
                        {
                            CameraJumper.TryJump(parent.Map.Center, parent.Map);
                            Find.Targeter.BeginTargeting(
                                TargetingParameters.ForDropPodsDestination(),
                                delegate (LocalTargetInfo localTarget)
                                {
                                    ExecuteAirdrop(groups, target.Tile, localTarget.Cell, null, parent);
                                },
                                delegate
                                {
                                    // 地图层选落点：鼠标旁实时显示燃料需求
                                    DrawFuelLabel(groups, target.Tile);
                                });
                            return true;
                        }
                        return false;
                    },
                    false, null, false, null,
                    delegate (GlobalTargetInfo t)
                    {
                        // 世界层选点（extraLabelGetter）：鼠标旁实时显示燃料需求与超范围警告
                        return t.IsValid ? TargeterLabel(groups, t.Tile) : "";
                    },
                    delegate (GlobalTargetInfo target)
                    {
                        // 目标类型合法 + 至少一个出发组在射程内
                        return target.HasWorldObject &&
                               groups.Any(g => InAirdropRange(g.Key, target.Tile)) &&
                               (VOEBridge.IsOutpost(target.WorldObject) ||
                                (target.WorldObject is MapParent parent && parent.HasMap &&
                                 parent.Map.mapPawns.AnyFreeColonistSpawned));
                    });
            });
        }

        private static void ExecuteAirdrop(Dictionary<WorldObject, List<Pawn>> groups, PlanetTile destTile,
            IntVec3? landCell, WorldObject destOutpost, MapParent parent)
        {
            int sent = 0;
            var skipped = new List<string>();

            foreach (KeyValuePair<WorldObject, List<Pawn>> group in groups.ToList())
            {
                WorldObject outpost = group.Key;
                if (!InAirdropRange(outpost, destTile))
                {
                    skipped.Add("OPR.Airdrop.SkippedRange".Translate(
                        VOEBridge.OutpostName(outpost), OPR_Settings.maxAirdropRange));
                    continue;
                }
                int dist = (int)Find.WorldGrid.ApproxDistanceInTiles(outpost.Tile, destTile);
                int fuelNeeded = group.Value.Count * FuelRateFor(outpost) * dist;
                int fuelHave = FuelIn(outpost);
                if (fuelHave < fuelNeeded)
                {
                    skipped.Add("OPR.Airdrop.NotEnoughFuel".Translate(VOEBridge.OutpostName(outpost), fuelNeeded, fuelHave));
                    continue;
                }
                TakeFuel(outpost, fuelNeeded);

                // 与 VEF Outpost_Defensive 相同的发射流程（1.6：Transporters 系统）
                TravellingTransporters pods = (TravellingTransporters)WorldObjectMaker.MakeWorldObject(
                    WorldObjectDefOf.TravellingTransporters);
                pods.Tile = outpost.Tile;
                pods.SetFaction(Faction.OfPlayer);
                pods.destinationTile = destTile;
                pods.arrivalAction = destOutpost != null
                    ? VOEBridge.MakeAddToOutpostAction(destOutpost)
                    : new TransportersArrivalAction_LandInSpecificCell(parent, landCell.Value);
                foreach (Pawn pawn in group.Value)
                {
                    var info = new ActiveTransporterInfo
                    {
                        SingleContainedThing = VOEBridge.RemovePawn(outpost, pawn),
                        leaveSlag = false,
                        openDelay = 30
                    };
                    pods.AddTransporter(info, false);
                    // 临时派遣：落地到玩家地图时记录所属据点，便于日后送回
                    if (TempDispatch && parent != null)
                    {
                        GarrisonTracker.Current.Mark(pawn, outpost);
                    }
                }
                Find.WorldObjects.Add(pods);
                sent += group.Value.Count;
            }

            string text = "OPR.Airdrop.Sent".Translate(sent);
            if (skipped.Count > 0)
            {
                text += "\n" + string.Join("\n", skipped.ToArray());
            }
            AfterOperation(text);
        }

        // ==================== 临时派遣（驻防送回）====================

        /// <summary>管理窗口用：按所属据点分组的临时派遣名单（已过滤死亡/据点废弃条目）。</summary>
        public static Dictionary<WorldObject, List<Pawn>> GarrisonGroups()
        {
            var groups = new Dictionary<WorldObject, List<Pawn>>();
            if (GarrisonTracker.Current == null) return groups;
            foreach (KeyValuePair<Pawn, WorldObject> kv in GarrisonTracker.Current.ActiveEntries())
            {
                if (!groups.TryGetValue(kv.Value, out List<Pawn> list))
                {
                    list = new List<Pawn>();
                    groups[kv.Value] = list;
                }
                list.Add(kv.Key);
            }
            return groups;
        }

        public static int GarrisonCount()
        {
            return GarrisonTracker.Current?.ActiveCount() ?? 0;
        }

        /// <summary>单人送回的燃料需求；pawn 不在任何地图上时返回 -1。</summary>
        public static int GarrisonReturnFuel(Pawn pawn, WorldObject homeOutpost)
        {
            if (pawn?.Map == null || homeOutpost == null) return -1;
            int dist = (int)Find.WorldGrid.ApproxDistanceInTiles(pawn.Map.Tile, homeOutpost.Tile);
            return FuelRateFor(homeOutpost) * dist;
        }

        /// <summary>该人员当前是否可被送回（已生成在任何已加载地图上，含访问中的据点地图）。</summary>
        public static bool CanReturnNow(Pawn pawn)
        {
            return pawn != null && pawn.Spawned && pawn.Map != null;
        }

        /// <summary>
        /// 单人送回（管理窗口"送回"按钮）：通过预检查后人员开始走向地图边缘，
        /// 燃料在其走出边缘、回收舱发射时才实际扣除。
        /// 返回 null 表示流程已启动；否则返回失败原因文本（调用方弹消息）。
        /// </summary>
        public static string TryReturnOne(Pawn pawn, WorldObject homeOutpost)
        {
            if (homeOutpost == null || homeOutpost.Destroyed || !Find.WorldObjects.Contains(homeOutpost))
            {
                GarrisonTracker.Current.Unmark(pawn);
                return "OPR.Garrison.OriginGone".Translate();
            }
            if (!CanReturnNow(pawn))
            {
                return "OPR.Garrison.NotOnMap".Translate();
            }
            int fuel = GarrisonReturnFuel(pawn, homeOutpost);
            int have = FuelIn(homeOutpost);
            if (have < fuel)
            {
                return "OPR.Airdrop.NotEnoughFuel".Translate(VOEBridge.OutpostName(homeOutpost), fuel, have);
            }
            Map map = pawn.Map;
            GarrisonTracker.Current.Unmark(pawn);
            GarrisonTracker.Current.StartReturn(new List<Pawn> { pawn }, map, homeOutpost, fuel);
            RosterPawns.SetDirty();
            Messages.Message("OPR.Garrison.WalkingToEdge".Translate(1), MessageTypeDefOf.PositiveEvent, false);
            return null;
        }

        /// <summary>全部送回：按据点分组预检查，按所在地图分批出发；燃料在走出边缘时扣除；燃料不足的批次留下。</summary>
        public static void ReturnAllGarrisoned()
        {
            Dictionary<WorldObject, List<Pawn>> groups = GarrisonGroups();
            int started = 0;
            int offMap = 0;
            var failed = new List<string>();

            foreach (KeyValuePair<WorldObject, List<Pawn>> kv in groups)
            {
                WorldObject home = kv.Key;
                var onMap = kv.Value.Where(CanReturnNow).ToList();
                offMap += kv.Value.Count - onMap.Count;
                if (onMap.Count == 0) continue;

                foreach (IGrouping<Map, Pawn> mapGroup in onMap.GroupBy(p => p.Map))
                {
                    List<Pawn> batch = mapGroup.ToList();
                    int fuelPerPawn = batch[0] != null
                        ? GarrisonReturnFuel(batch[0], home)
                        : 0;
                    int total = batch.Sum(p => Mathf.Max(0, GarrisonReturnFuel(p, home)));
                    int have = FuelIn(home);
                    if (have < total)
                    {
                        failed.Add("OPR.Airdrop.NotEnoughFuel".Translate(VOEBridge.OutpostName(home), total, have));
                        continue;
                    }
                    foreach (Pawn p in batch)
                    {
                        GarrisonTracker.Current.Unmark(p);
                    }
                    GarrisonTracker.Current.StartReturn(batch, mapGroup.Key, home, fuelPerPawn);
                    started += batch.Count;
                }
            }

            if (started == 0 && failed.Count == 0 && offMap > 0)
            {
                Messages.Message("OPR.Garrison.NotOnMap".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (started > 0)
            {
                Messages.Message("OPR.Garrison.WalkingToEdge".Translate(started), MessageTypeDefOf.PositiveEvent, false);
            }
            if (offMap > 0)
            {
                Messages.Message("OPR.Garrison.OffMapNote".Translate(offMap), MessageTypeDefOf.NeutralEvent, false);
            }
            foreach (string f in failed)
            {
                Messages.Message(f, MessageTypeDefOf.RejectInput, false);
            }
            TempDispatch = false;
            ClearSelection();
            RosterPawns.SetDirty();
            MainTabWindow_Roster.Current?.ForceDataRefresh();
        }

        /// <summary>转正：摘除临时派遣标记，成为正式居民。</summary>
        public static void KeepAsResident(Pawn pawn)
        {
            GarrisonTracker.Current.Unmark(pawn);
            Messages.Message("OPR.Garrison.Kept".Translate(pawn.LabelShortCap), MessageTypeDefOf.PositiveEvent, false);
        }

        /// <summary>
        /// 人员已走出地图边缘后，从该世界格发射回收舱飞往所属据点。
        /// 由 PendingGarrisonReturn 在监测到人员离图时调用（此时 pawn 已是世界 pawn，无需 DeSpawn）。
        /// </summary>
        public static void LaunchReturnPods(List<Pawn> pawns, PlanetTile originTile, WorldObject homeOutpost)
        {
            TravellingTransporters pods = (TravellingTransporters)WorldObjectMaker.MakeWorldObject(
                WorldObjectDefOf.TravellingTransporters);
            pods.Tile = originTile;
            pods.SetFaction(Faction.OfPlayer);
            pods.destinationTile = homeOutpost.Tile;
            pods.arrivalAction = VOEBridge.MakeAddToOutpostAction(homeOutpost);
            foreach (Pawn pawn in pawns)
            {
                var info = new ActiveTransporterInfo
                {
                    SingleContainedThing = pawn,
                    leaveSlag = false,
                    openDelay = 30
                };
                pods.AddTransporter(info, false);
            }
            Find.WorldObjects.Add(pods);
        }

        // ==================== 燃料 ====================

        private static int FuelIn(WorldObject outpost)
        {
            int n = 0;
            foreach (Thing thing in VOEBridge.ThingsOf(outpost))
            {
                if (thing.def == ThingDefOf.Chemfuel && !thing.Destroyed)
                {
                    n += thing.stackCount;
                }
            }
            return n;
        }

        /// <summary>据点库存燃料（管理窗口显示用）。</summary>
        public static int FuelStockOf(WorldObject outpost)
        {
            return FuelIn(outpost);
        }

        private static void TakeFuel(WorldObject outpost, int amount)
        {
            int need = amount;
            foreach (Thing thing in VOEBridge.ThingsOf(outpost).ToList())
            {
                if (need <= 0) break;
                if (thing.def != ThingDefOf.Chemfuel || thing.Destroyed) continue;
                if (thing.stackCount <= need)
                {
                    need -= thing.stackCount;
                    thing.Destroy();
                }
                else
                {
                    thing.SplitOff(need).Destroy();
                    need = 0;
                }
            }
        }

        /// <summary>
        /// 实际扣除燃料（回收舱发射时调用）。库存足额返回 true；
        /// 不足时扣光全部现有库存并返回 false（调用方仍应完成发射）。
        /// </summary>
        public static bool ConsumeFuel(WorldObject outpost, int amount)
        {
            int have = FuelIn(outpost);
            TakeFuel(outpost, have < amount ? have : amount);
            return have >= amount;
        }

        // ==================== 收尾 ====================

        private static void AfterOperation(string message)
        {
            TempDispatch = false;   // 临时派遣复选框每次执行后自动复位，防止误标
            ClearSelection();
            RosterPawns.SetDirty();
            MainTabWindow_Roster.Current?.ForceDataRefresh();
            Messages.Message(message, MessageTypeDefOf.PositiveEvent, false);
        }
    }
}
