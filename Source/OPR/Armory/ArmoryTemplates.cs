using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace OPR
{
    /// <summary>
    /// 配装模板：把某个据点人员的整套装备（主武器 + 全部穿着 + 携带品）
    /// 记录成一串 defName，之后可一键套用到同一据点的其他人员。
    /// 存储格式：名称|武器def|甲def,甲def|携带def,def
    /// 只记录类型（defName），具体实物从据点库存实时取用。
    /// </summary>
    public static class ArmoryTemplates
    {
        public const char FieldSep = '|';
        public const char ItemSep = ',';

        /// <summary>记录一个人的当前配装（不含名称）。</summary>
        public static string Capture(Pawn pawn)
        {
            if (pawn == null) return FieldSep.ToString() + FieldSep.ToString();

            string weapon = pawn.equipment != null && pawn.equipment.Primary != null
                ? pawn.equipment.Primary.def.defName
                : string.Empty;

            var apparel = new List<string>();
            if (pawn.apparel != null)
            {
                // 先普通穿着，后配件层：配件层最后装，避免与衣服抢层
                foreach (Apparel a in pawn.apparel.WornApparel)
                {
                    if (a == null || a.def == null) continue;
                    if (ArmoryUtil.IsBeltLayer(a.def)) continue;
                    if (!apparel.Contains(a.def.defName)) apparel.Add(a.def.defName);
                }
                foreach (Apparel a in pawn.apparel.WornApparel)
                {
                    if (a == null || a.def == null) continue;
                    if (!ArmoryUtil.IsBeltLayer(a.def)) continue;
                    if (!apparel.Contains(a.def.defName)) apparel.Add(a.def.defName);
                }
            }

            var carry = new List<string>();
            if (pawn.inventory != null)
            {
                foreach (Thing t in pawn.inventory.innerContainer)
                {
                    if (t == null || t.def == null) continue;
                    if (!carry.Contains(t.def.defName)) carry.Add(t.def.defName);
                }
            }

            return weapon + FieldSep.ToString()
                + string.Join(ItemSep.ToString(), apparel.ToArray()) + FieldSep.ToString()
                + string.Join(ItemSep.ToString(), carry.ToArray());
        }

        /// <summary>把模板套用到一个人身上，返回成功/失败件数。</summary>
        public static void Apply(WorldObject outpost, Pawn pawn, string body, out int ok, out int fail)
        {
            ok = 0;
            fail = 0;
            if (pawn == null || body.NullOrEmpty()) return;

            string[] parts = body.Split(FieldSep);
            if (parts.Length < 3) return;

            if (!parts[0].NullOrEmpty())
            {
                if (ApplyDef(outpost, pawn, parts[0])) ok++; else fail++;
            }

            foreach (string defName in parts[1].Split(ItemSep))
            {
                if (defName.NullOrEmpty()) continue;
                if (ApplyDef(outpost, pawn, defName)) ok++; else fail++;
            }

            foreach (string defName in parts[2].Split(ItemSep))
            {
                if (defName.NullOrEmpty()) continue;
                if (ApplyDef(outpost, pawn, defName)) ok++; else fail++;
            }
        }

        private static bool ApplyDef(WorldObject outpost, Pawn pawn, string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null) return false;

            Thing thing = ArmoryUtil.FirstThing(outpost, def);
            if (thing == null) return false;

            string error;
            if (def.IsWeapon)
            {
                return ArmoryEquip.EquipWeapon(outpost, pawn, thing as ThingWithComps, out error);
            }
            if (def.IsApparel)
            {
                return ArmoryEquip.EquipApparel(outpost, pawn, thing as Apparel, out error);
            }
            return ArmoryEquip.EquipCarried(outpost, pawn, thing, out error);
        }

        /// <summary>解析模板条目（名称 + 内容）。</summary>
        public static bool TryParse(string entry, out string name, out string body)
        {
            name = null;
            body = null;
            if (entry.NullOrEmpty()) return false;
            int idx = entry.IndexOf(FieldSep);
            if (idx <= 0) return false;
            name = entry.Substring(0, idx);
            body = entry.Substring(idx + 1);
            return !name.NullOrEmpty();
        }
    }
}
