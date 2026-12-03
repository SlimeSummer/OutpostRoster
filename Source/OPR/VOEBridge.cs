using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld.Planet;
using Verse;

namespace OPR
{
    /// <summary>
    /// 通往 Vanilla Expanded Framework（Outposts.dll，命名空间 Outposts）的反射桥。
    /// 刻意不使用编译期引用，这样玩家未安装 VOE 时本模组仍可安全加载
    /// （此时只显示殖民地/商队人员，顶部给出提示）。
    /// 所有成员只解析一次并缓存，没有逐帧反射开销。
    /// </summary>
    public static class VOEBridge
    {
        public static bool IsAvailable { get; private set; }

        private static Type outpostType;

        private static PropertyInfo propAllPawns;       // IEnumerable<Pawn>
        private static PropertyInfo propPawnCount;      // int
        private static PropertyInfo propThings;         // IEnumerable<Thing>
        private static FieldInfo fieldName;             // public string Name
        private static MethodInfo methodRemovePawn;     // Pawn RemovePawn(Pawn)
        private static MethodInfo methodAddPawn;        // bool AddPawn(Pawn)
        private static MethodInfo methodAddItem;       // void AddItem(Thing)    —— 官方入库入口
        private static MethodInfo methodTakeItem;      // Thing TakeItem(Thing)  —— 官方出库入口
        private static FieldInfo fieldContainedItems;  // 基类私有 List<Thing> containedItems（真实存储）
        private static MethodInfo methodConvertToCaravan;
        private static Type arrivalAddToOutpostType;   // Outposts.TransportPodsArrivalAction_AddToOutpost

        public static void TryInit()
        {
            try
            {
                outpostType = FindType("Outposts.Outpost");
                if (outpostType == null)
                {
                    IsAvailable = false;
                    return;
                }

                propAllPawns = outpostType.GetProperty("AllPawns");
                propPawnCount = outpostType.GetProperty("PawnCount");
                propThings = outpostType.GetProperty("Things");
                fieldName = outpostType.GetField("Name", BindingFlags.Public | BindingFlags.Instance);
                methodRemovePawn = outpostType.GetMethod("RemovePawn", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(Pawn) }, null);
                methodAddPawn = outpostType.GetMethod("AddPawn", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(Pawn) }, null);
                methodAddItem = outpostType.GetMethod("AddItem", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(Thing) }, null);
                methodTakeItem = outpostType.GetMethod("TakeItem", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(Thing) }, null);
                fieldContainedItems = FindFieldUpHierarchy(outpostType, "containedItems");
                methodConvertToCaravan = outpostType.GetMethod("ConvertToCaravan", BindingFlags.Public | BindingFlags.Instance);

                IsAvailable = propAllPawns != null;
                // 1.6 改名 TransportersArrivalAction_AddToOutpost；旧版为 TransportPodsArrivalAction_AddToOutpost
                arrivalAddToOutpostType = FindType("Outposts.TransportersArrivalAction_AddToOutpost")
                    ?? FindType("Outposts.TransportPodsArrivalAction_AddToOutpost");
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] VOE 反射桥初始化失败：" + ex);
                IsAvailable = false;
            }
        }

        private static Type FindType(string fullName)
        {
            Type t = Type.GetType(fullName + ", Outposts", false);
            if (t != null) return t;

            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    t = asm.GetType(fullName, false);
                    if (t != null) return t;
                }
                catch
                {
                    // 个别程序集 GetType 可能抛异常，跳过即可
                }
            }
            return null;
        }

        /// <summary>
        /// 沿继承链查找字段。运行时的据点是 VOE 子类（如 VOE.Outpost_Town），
        /// containedItems 是基类 Outposts.Outpost 的私有字段，
        /// Type.GetFields 不会返回基类私有字段，必须逐层向上找。
        /// </summary>
        private static FieldInfo FindFieldUpHierarchy(Type type, string name)
        {
            for (Type t = type; t != null && t != typeof(object); t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null) return f;
            }
            return null;
        }

        /// <summary>读取据点真实库存列表（containedItems）。失败返回 null。</summary>
        private static List<Thing> ContainedItemsOf(WorldObject outpost)
        {
            if (outpost == null || fieldContainedItems == null) return null;
            try { return fieldContainedItems.GetValue(outpost) as List<Thing>; }
            catch { return null; }
        }

        public static bool IsOutpost(WorldObject wo)
        {
            return wo != null && outpostType != null && outpostType.IsInstanceOfType(wo);
        }

        /// <summary>
        /// 是否为防御据点（VOE 的 Outpost_Defensive 及其子类）。
        /// 沿继承链按类名查找，其他 mod 对防御据点的继承扩展也能识别。
        /// </summary>
        public static bool IsDefensiveOutpost(WorldObject wo)
        {
            if (wo == null) return false;
            for (Type t = wo.GetType(); t != null; t = t.BaseType)
            {
                if (t.Name == "Outpost_Defensive") return true;
            }
            return false;
        }

        public static IEnumerable<WorldObject> AllOutposts()
        {
            if (!IsAvailable) return Enumerable.Empty<WorldObject>();
            return Find.WorldObjects.AllWorldObjects.Where(IsOutpost);
        }

        public static IEnumerable<Pawn> AllPawnsOf(WorldObject outpost)
        {
            if (outpost == null || propAllPawns == null) return Enumerable.Empty<Pawn>();
            try
            {
                return propAllPawns.GetValue(outpost, null) as IEnumerable<Pawn> ?? Enumerable.Empty<Pawn>();
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] AllPawns 读取失败：" + ex);
                return Enumerable.Empty<Pawn>();
            }
        }

        public static int PawnCountOf(WorldObject outpost)
        {
            if (outpost == null || propPawnCount == null) return 0;
            try { return (int)propPawnCount.GetValue(outpost, null); }
            catch { return 0; }
        }

        public static string OutpostName(WorldObject outpost)
        {
            if (outpost == null) return null;
            string n = fieldName != null ? fieldName.GetValue(outpost) as string : null;
            return n.NullOrEmpty() ? outpost.LabelShortCap : n;
        }

        public static IEnumerable<Thing> ThingsOf(WorldObject outpost)
        {
            if (outpost == null || propThings == null) return Enumerable.Empty<Thing>();
            try
            {
                return propThings.GetValue(outpost, null) as IEnumerable<Thing> ?? Enumerable.Empty<Thing>();
            }
            catch { return Enumerable.Empty<Thing>(); }
        }

        /// <summary>
        /// 从据点库存中取出物品（军械库换装使用）。
        /// 优先调用官方 Outpost.TakeItem(Thing)，失败时直接操作 containedItems 列表。
        /// </summary>
        public static bool TakeThing(WorldObject outpost, Thing thing)
        {
            if (outpost == null || thing == null || thing.Destroyed) return false;
            try
            {
                // 物品挂在某个 ThingOwner 里时（正常情况不会）先摘出
                if (thing.holdingOwner != null && thing.holdingOwner.Remove(thing)) return true;

                // 官方入口：Thing TakeItem(Thing)
                if (methodTakeItem != null)
                {
                    object removed = methodTakeItem.Invoke(outpost, new object[] { thing });
                    if (removed == thing || (removed == null && !ContainsThing(outpost, thing)))
                    {
                        return true;
                    }
                    if (removed != null) return true;
                }

                // 兜底：直接从 containedItems 移除
                List<Thing> items = ContainedItemsOf(outpost);
                if (items != null && items.Remove(thing))
                {
                    return true;
                }

                return !ContainsThing(outpost, thing);
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] 从据点取出物品失败：" + ex);
                return false;
            }
        }

        /// <summary>
        /// 把物品放回据点库存（军械库卸下装备使用）。
        /// 优先调用官方 Outpost.AddItem(Thing)，失败时直接写入 containedItems 列表。
        /// 无法放入时返回 false，调用方负责回滚。
        /// </summary>
        public static bool PutThing(WorldObject outpost, Thing thing)
        {
            if (outpost == null || thing == null || thing.Destroyed) return false;
            try
            {
                if (thing.Spawned) thing.DeSpawn();

                // 摘出旧持有者。注意：从 WornApparel（Tracker 内部列表）直接移除过的物品
                // 会残留过期的 holdingOwner，此时 ThingOwner.Remove 会抛
                // ArgumentOutOfRangeException（RemoveAt(-1)）。捕获后清掉过期引用继续走。
                ThingOwner holder = thing.holdingOwner;
                if (holder != null)
                {
                    try
                    {
                        holder.Remove(thing);
                    }
                    catch
                    {
                        thing.holdingOwner = null;
                    }
                }

                // 官方入口：void AddItem(Thing)
                if (methodAddItem != null)
                {
                    methodAddItem.Invoke(outpost, new object[] { thing });
                    if (ContainsThing(outpost, thing)) return true;
                }

                // 兜底：直接写入 containedItems（基类私有字段，需沿继承链取）
                List<Thing> items = ContainedItemsOf(outpost);
                if (items != null)
                {
                    if (!items.Contains(thing)) items.Add(thing);
                    if (items.Contains(thing)) return true;
                }

                Log.WarningOnce("[OPR] 无法把物品放回据点库存：" + thing.LabelCap, 823720);
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] 放回据点库存失败：" + ex);
            }
            return false;
        }

        /// <summary>该物品当前是否真的在据点库存里（按引用比较）。</summary>
        public static bool ContainsThing(WorldObject outpost, Thing thing)
        {
            if (outpost == null || thing == null) return false;
            try
            {
                foreach (Thing t in ThingsOf(outpost))
                {
                    if (t == thing) return true;
                }
            }
            catch
            {
                // 忽略：读取失败按“不在库存”处理
            }
            return false;
        }

        /// <summary>调用真实的 Outpost.RemovePawn(Pawn)（M2 调派功能使用）。</summary>
        public static Pawn RemovePawn(WorldObject outpost, Pawn pawn)
        {
            if (outpost == null || pawn == null || methodRemovePawn == null) return pawn;
            return (Pawn)methodRemovePawn.Invoke(outpost, new object[] { pawn });
        }

        /// <summary>调用真实的 Outpost.AddPawn(Pawn)，返回是否成功。</summary>
        public static bool AddPawn(WorldObject outpost, Pawn pawn)
        {
            if (outpost == null || pawn == null || methodAddPawn == null) return false;
            try { return (bool)methodAddPawn.Invoke(outpost, new object[] { pawn }); }
            catch (Exception ex)
            {
                Log.Warning("[OPR] AddPawn 调用失败：" + ex);
                return false;
            }
        }

        /// <summary>整个据点打包为商队（VOE 原版逻辑，含物资转运，会销毁据点物体）。</summary>
        public static bool ConvertToCaravan(WorldObject outpost)
        {
            if (outpost == null || methodConvertToCaravan == null) return false;
            try
            {
                methodConvertToCaravan.Invoke(outpost, null);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] ConvertToCaravan 调用失败：" + ex);
                return false;
            }
        }

        /// <summary>
        /// 构造 VOE 的（Transporters/TransportPods）ArrivalAction_AddToOutpost（空投抵达后直接加入目标据点）。
        /// VOE 不在或构造失败时返回 null。
        /// </summary>
        public static TransportersArrivalAction MakeAddToOutpostAction(WorldObject outpost)
        {
            if (outpost == null || arrivalAddToOutpostType == null) return null;
            try
            {
                return Activator.CreateInstance(arrivalAddToOutpostType, outpost) as TransportersArrivalAction;
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] AddToOutpost 到达动作构造失败：" + ex);
                return null;
            }
        }
    }
}
