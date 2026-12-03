using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 军械库的装备变更操作。所有方法都在“据点人员未生成”的前提下工作：
    /// 旧装备不丢到地图，而是回到据点库存；新装备从据点库存取出。
    /// 返回 false 时通过 error 输出可翻译的失败原因，不改动任何状态。
    /// </summary>
    public static class ArmoryEquip
    {
        // ==================== 穿戴 ====================

        public static bool EquipApparel(WorldObject outpost, Pawn pawn, Apparel apparel, out string error)
        {
            error = null;
            if (pawn == null || pawn.apparel == null)
            {
                error = "OPR.Armory.Err.NoApparel".Translate().ToString();
                return false;
            }
            if (apparel == null || !apparel.def.IsApparel)
            {
                error = "OPR.Armory.Err.NotApparel".Translate().ToString();
                return false;
            }
            if (!ApparelUtility.HasPartsToWear(pawn, apparel.def))
            {
                error = "OPR.Armory.Err.NoParts".Translate(pawn.LabelShortCap).ToString();
                return false;
            }
            if (IsBiocodedForOther(apparel, pawn))
            {
                error = "OPR.Armory.Err.Biocoded".Translate().ToString();
                return false;
            }

            // 1) 先把新装备拿到手，避免旧装备已脱下但新装备又拿不到
            if (!VOEBridge.TakeThing(outpost, apparel))
            {
                error = "OPR.Armory.Err.TakeFailed".Translate().ToString();
                return false;
            }

            // 2) 让出冲突位置（旧衣物回库存；失败则回滚新装备）
            foreach (Apparel conflict in ArmoryUtil.ConflictsOf(pawn, apparel.def))
            {
                if (!RemoveApparel(outpost, pawn, conflict))
                {
                    VOEBridge.PutThing(outpost, apparel);
                    error = "OPR.Armory.Err.PutFailed".Translate().ToString();
                    return false;
                }
            }

            // 3) 再确认一次没有残留冲突：否则原版 Wear 可能把旧件直接吞掉
            if (ArmoryUtil.ConflictsOf(pawn, apparel.def).Count > 0)
            {
                VOEBridge.PutThing(outpost, apparel);
                error = "OPR.Armory.Err.PutFailed".Translate().ToString();
                return false;
            }

            try
            {
                pawn.apparel.Wear(apparel, false);
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] 穿戴失败：" + ex);
            }

            if (!pawn.apparel.WornApparel.Contains(apparel))
            {
                // 未生成人员没有地图，“丢弃旧衣物”的原版流程可能失败：退化为直接登记
                ForceWear(pawn, apparel);
            }

            if (!pawn.apparel.WornApparel.Contains(apparel))
            {
                VOEBridge.PutThing(outpost, apparel);
                error = "OPR.Armory.Err.EquipFailed".Translate().ToString();
                return false;
            }
            return true;
        }

        /// <summary>兜底穿戴：直接登记到穿戴列表并通知装备者，不依赖地图。</summary>
        private static void ForceWear(Pawn pawn, Apparel apparel)
        {
            try
            {
                if (!pawn.apparel.WornApparel.Contains(apparel))
                {
                    pawn.apparel.WornApparel.Add(apparel);
                }

                // WornApparel 是 Tracker 私有 ThingOwner(wornApparel) 的内部列表：
                // 手动登记后要把持有者指回该 ThingOwner，保持引擎持有关系一致
                if (apparel.holdingOwner == null)
                {
                    apparel.holdingOwner = TrackerOwner(pawn);
                }

                MethodInfo notify = typeof(Apparel).GetMethod(
                    "Notify_PawnEquipped",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null,
                    new[] { typeof(Pawn) },
                    null);
                if (notify != null) notify.Invoke(apparel, new object[] { pawn });
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] 兜底穿戴失败：" + ex);
            }
        }

        private static FieldInfo trackerOwnerField;

        /// <summary>Pawn_ApparelTracker 的私有 ThingOwner(wornApparel)。</summary>
        private static ThingOwner TrackerOwner(Pawn pawn)
        {
            try
            {
                if (trackerOwnerField == null)
                {
                    trackerOwnerField = typeof(Pawn_ApparelTracker).GetField("wornApparel",
                        BindingFlags.NonPublic | BindingFlags.Instance);
                }
                return trackerOwnerField != null ? trackerOwnerField.GetValue(pawn.apparel) as ThingOwner : null;
            }
            catch
            {
                return null;
            }
        }

        public static bool RemoveApparel(WorldObject outpost, Pawn pawn, Apparel apparel)
        {
            if (pawn == null || pawn.apparel == null || apparel == null) return false;
            if (!pawn.apparel.WornApparel.Contains(apparel)) return false;

            // 1.7 的 Pawn_ApparelTracker.Remove 会销毁未生成人员的衣物（装备直接消失），
            // 因此自己摘列表，只把物品放回据点库存。
            // WornApparel 属性返回的是 Tracker 内部 ThingOwner 的 innerList，
            // 直接 Remove 会残留过期的 holdingOwner 引用，必须一并清掉，
            // 否则后续 PutThing 清理持有者时会触发 RemoveAt(-1) 崩溃（卸载要点两次的根因）。
            pawn.apparel.WornApparel.Remove(apparel);
            apparel.holdingOwner = null;

            if (VOEBridge.PutThing(outpost, apparel))
            {
                NotifyApparelChanged(pawn, apparel, false);
                return true;
            }

            Log.Warning("[OPR] 放回据点库存失败：" + apparel.LabelCap
                + " | outpost=" + (outpost != null ? outpost.def.defName : "null")
                + " | holdingOwner=" + (apparel.holdingOwner != null ? apparel.holdingOwner.GetType().Name : "null"));

            // 回滚：重新穿回，并恢复持有关系
            pawn.apparel.WornApparel.Add(apparel);
            if (apparel.holdingOwner == null) apparel.holdingOwner = TrackerOwner(pawn);
            return false;
        }

        /// <summary>通知原版衣橱刷新属性缓存（方法名随版本可能不同，找不到就跳过）。</summary>
        private static void NotifyApparelChanged(Pawn pawn, Apparel apparel, bool added)
        {
            try
            {
                string methodName = added ? "Notify_ApparelAdded" : "Notify_ApparelRemoved";
                MethodInfo method = pawn.apparel.GetType().GetMethod(
                    methodName,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null,
                    new[] { typeof(Apparel) },
                    null);
                if (method != null) method.Invoke(pawn.apparel, new object[] { apparel });
            }
            catch
            {
                // 通知失败不影响物品安全
            }
        }

        // ==================== 武器 ====================

        public static bool EquipWeapon(WorldObject outpost, Pawn pawn, ThingWithComps weapon, out string error)
        {
            error = null;
            if (pawn == null || pawn.equipment == null)
            {
                error = "OPR.Armory.Err.NoApparel".Translate().ToString();
                return false;
            }
            if (weapon == null || !weapon.def.IsWeapon)
            {
                error = "OPR.Armory.Err.NoWeapon".Translate().ToString();
                return false;
            }
            if (IsBiocodedForOther(weapon, pawn))
            {
                error = "OPR.Armory.Err.Biocoded".Translate().ToString();
                return false;
            }

            if (pawn.equipment.Primary != null)
            {
                RemoveWeapon(outpost, pawn);
            }

            if (!VOEBridge.TakeThing(outpost, weapon))
            {
                error = "OPR.Armory.Err.TakeFailed".Translate().ToString();
                return false;
            }

            try
            {
                pawn.equipment.AddEquipment(weapon);
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] 装备武器失败：" + ex);
            }

            if (pawn.equipment.Primary != weapon)
            {
                VOEBridge.PutThing(outpost, weapon);
                error = "OPR.Armory.Err.EquipFailed".Translate().ToString();
                return false;
            }
            return true;
        }

        public static bool RemoveWeapon(WorldObject outpost, Pawn pawn)
        {
            if (pawn == null || pawn.equipment == null) return false;
            ThingWithComps primary = pawn.equipment.Primary;
            if (primary == null) return false;

            pawn.equipment.Remove(primary);
            if (VOEBridge.PutThing(outpost, primary)) return true;

            try { pawn.equipment.AddEquipment(primary); } catch { }
            return false;
        }

        // ==================== 携带品 ====================

        public static bool EquipCarried(WorldObject outpost, Pawn pawn, Thing thing, out string error)
        {
            error = null;
            if (pawn == null || pawn.inventory == null)
            {
                error = "OPR.Armory.Err.NoApparel".Translate().ToString();
                return false;
            }
            if (thing == null)
            {
                error = "OPR.Armory.Err.TakeFailed".Translate().ToString();
                return false;
            }
            if (!ArmoryUtil.HasRoom(pawn, thing))
            {
                error = "OPR.Armory.Err.Overweight".Translate(
                    Mathf.RoundToInt(thing.GetStatValue(StatDefOf.Mass) * Mathf.Max(1, thing.stackCount)),
                    Mathf.RoundToInt(Mathf.Max(0f, ArmoryUtil.Capacity(pawn) - ArmoryUtil.InventoryMass(pawn)))).ToString();
                return false;
            }

            if (!VOEBridge.TakeThing(outpost, thing))
            {
                error = "OPR.Armory.Err.TakeFailed".Translate().ToString();
                return false;
            }

            // 1.7：ThingOwner.TryAdd 返回 int（放入数量），不再用返回值判定成败，改为事后校验
            pawn.inventory.innerContainer.TryAdd(thing, thing.stackCount, false);
            if (!pawn.inventory.innerContainer.Contains(thing))
            {
                VOEBridge.PutThing(outpost, thing);
                error = "OPR.Armory.Err.EquipFailed".Translate().ToString();
                return false;
            }
            return true;
        }

        public static bool RemoveCarried(WorldObject outpost, Pawn pawn, Thing thing)
        {
            if (pawn == null || pawn.inventory == null || thing == null) return false;
            if (!pawn.inventory.innerContainer.Contains(thing)) return false;

            pawn.inventory.innerContainer.Remove(thing);
            if (!VOEBridge.PutThing(outpost, thing))
            {
                pawn.inventory.innerContainer.TryAdd(thing, thing.stackCount, false);
                return false;
            }

            // 拿走的若是副武器，同时清掉对应偏好，避免“记忆里有枪、背包里没枪”
            if (thing.def != null && thing.def.IsWeapon)
            {
                SidearmsBridge.ForgetWeapon(pawn, thing.def);
            }
            return true;
        }

        // ==================== 副武器（Simple Sidearms） ====================

        public static bool SetSidearm(WorldObject outpost, Pawn pawn, Thing weapon, out string error)
        {
            error = null;
            if (weapon == null || !weapon.def.IsWeapon)
            {
                error = "OPR.Armory.Err.NoWeapon".Translate().ToString();
                return false;
            }
            if (!SidearmsBridge.IsAvailable)
            {
                error = "OPR.Armory.Err.SidearmMod".Translate().ToString();
                return false;
            }
            if (SidearmsBridge.HasMemory(pawn, weapon.def))
            {
                error = "OPR.Armory.Err.SidearmExists".Translate().ToString();
                return false;
            }
            if (!ArmoryUtil.HasRoom(pawn, weapon))
            {
                error = "OPR.Armory.Err.Overweight".Translate(
                    Mathf.RoundToInt(weapon.GetStatValue(StatDefOf.Mass)),
                    Mathf.RoundToInt(Mathf.Max(0f, ArmoryUtil.Capacity(pawn) - ArmoryUtil.InventoryMass(pawn)))).ToString();
                return false;
            }
            if (!VOEBridge.TakeThing(outpost, weapon))
            {
                error = "OPR.Armory.Err.TakeFailed".Translate().ToString();
                return false;
            }
            pawn.inventory.innerContainer.TryAdd(weapon, weapon.stackCount, false);
            if (!pawn.inventory.innerContainer.Contains(weapon))
            {
                VOEBridge.PutThing(outpost, weapon);
                error = "OPR.Armory.Err.EquipFailed".Translate().ToString();
                return false;
            }

            string writeError;
            if (!SidearmsBridge.WriteMemory(pawn, weapon, out writeError))
            {
                // 武器已经进了背包，只是偏好没写进去：如实告知，不回滚
                error = writeError;
                return false;
            }
            return true;
        }

        public static bool ClearSidearms(Pawn pawn)
        {
            return SidearmsBridge.ClearMemory(pawn);
        }

        // ==================== 内部 ====================

        private static bool IsBiocodedForOther(Thing thing, Pawn pawn)
        {
            if (thing == null || pawn == null) return false;
            ThingWithComps withComps = thing as ThingWithComps;
            if (withComps == null) return false;
            CompBiocodable comp = withComps.TryGetComp<CompBiocodable>();
            if (comp == null) return false;

            // 反射读取，避免不同版本的成员命名差异导致编译失败
            try
            {
                Type t = comp.GetType();

                object biocoded = null;
                PropertyInfo p = t.GetProperty("Biocoded", BindingFlags.Public | BindingFlags.Instance);
                if (p != null) biocoded = p.GetValue(comp, null);

                if (!(biocoded is bool) || !(bool)biocoded) return false;

                object owner = null;
                PropertyInfo ownerProp = t.GetProperty("BiocodedPawn", BindingFlags.Public | BindingFlags.Instance);
                if (ownerProp != null) owner = ownerProp.GetValue(comp, null);
                if (owner == null)
                {
                    FieldInfo ownerField = t.GetField("biocodedPawn", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (ownerField != null) owner = ownerField.GetValue(comp);
                }

                return owner is Pawn other && other != pawn;
            }
            catch
            {
                return false;
            }
        }
    }
}
