using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using Verse;

namespace OPR
{
    /// <summary>
    /// 通往可选模组 Simple Sidearms 的反射桥。
    /// 副武器偏好存放在每个 Pawn 自带的 CompSidearmMemory 上（由该模组的 XML Patch
    /// 给所有 Pawn 挂载），因此即使人员被封存在据点容器里、不在任何地图上，
    /// 也能写入/清除偏好，无需生成 Pawn。
    /// 未安装该模组时 IsAvailable 为 false，军械库隐藏副武器入口。
    /// </summary>
    public static class SidearmsBridge
    {
        private static bool probed;
        private static bool available;

        public static bool IsAvailable
        {
            get { Probe(); return available; }
        }

        private static void Probe()
        {
            if (probed) return;
            probed = true;
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (asm.GetType("SimpleSidearms.rimworld.CompSidearmMemory", false) != null)
                    {
                        available = true;
                        return;
                    }
                }
            }
            catch
            {
                available = false;
            }
        }

        private static ThingComp MemoryComp(Pawn pawn)
        {
            if (pawn == null) return null;
            List<ThingComp> comps = pawn.AllComps;
            if (comps == null) return null;
            for (int i = 0; i < comps.Count; i++)
            {
                ThingComp comp = comps[i];
                if (comp != null && comp.GetType().Name == "CompSidearmMemory") return comp;
            }
            return null;
        }

        private static IList RememberedList(ThingComp comp)
        {
            if (comp == null) return null;
            try
            {
                Type t = comp.GetType();

                PropertyInfo prop = t.GetProperty("RememberedWeapons", BindingFlags.Public | BindingFlags.Instance);
                object value = prop != null ? prop.GetValue(comp, null) : null;
                if (value is IList list) return list;

                FieldInfo field = t.GetField("rememberedWeapons",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                return field != null ? field.GetValue(comp) as IList : null;
            }
            catch
            {
                return null;
            }
        }

        public static int Count(Pawn pawn)
        {
            if (!IsAvailable) return 0;
            IList list = RememberedList(MemoryComp(pawn));
            return list != null ? list.Count : 0;
        }

        /// <summary>把一件武器写入该人员的副武器偏好。</summary>
        public static bool WriteMemory(Pawn pawn, Thing weapon, out string error)
        {
            error = null;

            if (!IsAvailable)
            {
                error = "OPR.Armory.Err.SidearmMod".Translate().ToString();
                return false;
            }

            ThingComp comp = MemoryComp(pawn);
            if (comp == null)
            {
                error = "OPR.Armory.Err.SidearmMod".Translate().ToString();
                return false;
            }

            IList list = RememberedList(comp);
            if (list == null)
            {
                error = "OPR.Armory.Err.SidearmWrite".Translate().ToString();
                return false;
            }

            // 先清掉同型号的旧记忆，避免反复指定导致偏好越堆越多
            ForgetWeapon(pawn, weapon.def);

            int before = list.Count;
            try
            {
                Type memoryType = list.GetType().IsGenericType
                    ? list.GetType().GetGenericArguments()[0]
                    : null;
                if (memoryType == null)
                {
                    error = "OPR.Armory.Err.SidearmWrite".Translate().ToString();
                    return false;
                }

                object memory = CreateMemory(memoryType, weapon);
                if (memory == null)
                {
                    error = "OPR.Armory.Err.SidearmWrite".Translate().ToString();
                    return false;
                }

                list.Add(memory);
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] 写入副武器偏好失败：" + ex);
                error = "OPR.Armory.Err.SidearmWrite".Translate().ToString();
                return false;
            }

            if (list.Count <= before)
            {
                error = "OPR.Armory.Err.SidearmWrite".Translate().ToString();
                return false;
            }
            return true;
        }

        /// <summary>
        /// 删除指向某武器的副武器记忆（背包里的实物被拿走时调用，避免“记着却没枪”）。
        /// </summary>
        public static bool ForgetWeapon(Pawn pawn, ThingDef def)
        {
            if (!IsAvailable || pawn == null || def == null) return false;

            IList list = RememberedList(MemoryComp(pawn));
            if (list == null) return false;

            bool removed = false;
            try
            {
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    object memory = list[i];
                    if (memory == null)
                    {
                        list.RemoveAt(i);
                        continue;
                    }

                    if (ReadMemoryDef(memory) == def)
                    {
                        list.RemoveAt(i);
                        removed = true;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] 清除单条副武器记忆失败：" + ex);
            }
            return removed;
        }

        /// <summary>某武器是否已经在副武器偏好里。</summary>
        public static bool HasMemory(Pawn pawn, ThingDef def)
        {
            if (!IsAvailable || pawn == null || def == null) return false;

            IList list = RememberedList(MemoryComp(pawn));
            if (list == null) return false;

            try
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (ReadMemoryDef(list[i]) == def) return true;
                }
            }
            catch
            {
                // 读不出来按“没有”处理
            }
            return false;
        }

        /// <summary>
        /// 读取记忆条目里的武器 def。
        /// 真实类型是 SimpleSidearms.rimworld.ThingDefStuffDefPair（struct），
        /// 字段名为 thing/stuff（已从玩家实际加载的 1.6 SimpleSidearms.dll 反编译核实）。
        /// 下方旧名字仅作兼容旧分支的兜底。
        /// </summary>
        private static object ReadMemoryDef(object memory)
        {
            object value = ReadMember(memory, "thing");
            if (value != null) return value;

            value = ReadMember(memory, "thingDef");
            if (value != null) return value;

            value = ReadMember(memory, "def");
            if (value != null) return value;

            value = ReadMember(memory, "weaponDef");
            if (value != null) return value;

            return ReadMember(memory, "weapon");
        }

        private static object ReadMember(object target, string name)
        {
            if (target == null) return null;
            Type t = target.GetType();

            PropertyInfo prop = t.GetProperty(name,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (prop != null) return prop.GetValue(target, null);

            FieldInfo field = t.GetField(name,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return field != null ? field.GetValue(target) : null;
        }

        public static bool ClearMemory(Pawn pawn)
        {
            if (!IsAvailable) return false;
            try
            {
                IList list = RememberedList(MemoryComp(pawn));
                if (list == null) return false;
                list.Clear();
                return true;
            }
            catch
            {
                return false;
            }
        }

        // ---------- 反射构造 WeaponMemory ----------

        private static object CreateMemory(Type memoryType, Thing weapon)
        {
            QualityCategory quality;
            if (!weapon.TryGetQuality(out quality)) quality = QualityCategory.Normal;

            // 1) 无参构造 + 按成员名填充
            try
            {
                object memory = Activator.CreateInstance(memoryType);
                if (memory != null && FillMembers(memory, weapon, quality)) return memory;
            }
            catch
            {
                // 继续尝试其他构造
            }

            // 2) 按参数表匹配构造器
            try
            {
                foreach (ConstructorInfo ctor in memoryType.GetConstructors())
                {
                    ParameterInfo[] ps = ctor.GetParameters();
                    if (ps.Length == 3
                        && ps[0].ParameterType == typeof(ThingDef)
                        && ps[1].ParameterType == typeof(ThingDef)
                        && ps[2].ParameterType == typeof(QualityCategory))
                    {
                        return ctor.Invoke(new object[] { weapon.def, weapon.Stuff, quality });
                    }
                    if (ps.Length == 2
                        && ps[0].ParameterType == typeof(ThingDef)
                        && ps[1].ParameterType == typeof(ThingDef))
                    {
                        return ctor.Invoke(new object[] { weapon.def, weapon.Stuff });
                    }
                    if (ps.Length == 1 && ps[0].ParameterType == typeof(ThingDef))
                    {
                        return ctor.Invoke(new object[] { weapon.def });
                    }
                }
            }
            catch
            {
                // 忽略，交给调用方提示
            }

            return null;
        }

        private static bool FillMembers(object memory, Thing weapon, QualityCategory quality)
        {
            Type t = memory.GetType();

            // 真实字段（1.6 SimpleSidearms.dll 反编译核实）：thing / stuff
            bool filled = SetMember(t, memory, "thing", weapon.def);
            SetMember(t, memory, "stuff", weapon.Stuff);

            // 兼容旧分支的命名
            if (!filled) filled = SetMember(t, memory, "thingDef", weapon.def);
            SetMember(t, memory, "stuffDef", weapon.Stuff);
            SetMember(t, memory, "quality", quality);
            SetMember(t, memory, "forced", false);

            return filled;
        }

        private static bool SetMember(Type t, object target, string name, object value)
        {
            try
            {
                PropertyInfo prop = t.GetProperty(name,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (prop != null && prop.CanWrite && prop.PropertyType.IsInstanceOfType(value))
                {
                    prop.SetValue(target, value, null);
                    return true;
                }

                FieldInfo field = t.GetField(name,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (field != null && field.FieldType.IsInstanceOfType(value))
                {
                    field.SetValue(target, value);
                    return true;
                }
            }
            catch
            {
                // 单个成员失败不影响其余
            }
            return false;
        }
    }
}
