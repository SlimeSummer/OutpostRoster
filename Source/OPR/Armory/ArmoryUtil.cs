using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 军械库通用规则：层/部位解析、穿戴冲突判定、负重计算、属性预览文本。
    /// 全部只读逻辑，不修改任何游戏状态。
    /// </summary>
    public static class ArmoryUtil
    {
        /// <summary>装备槽位展示的层顺序（对应原版 ApparelLayerDef.defName）。</summary>
        private static readonly string[] LayerOrder = { "OnSkin", "Middle", "Shell", "Belt" };

        /// <summary>部位行的展示顺序（对应原版 BodyPartGroupDef.defName）。</summary>
        private static readonly string[] GroupOrder =
        {
            "Torso", "Head", "Neck", "Arms", "Hands", "Legs",
            "Feet", "Waist", "Eyes", "UpperHead", "Shoulders", "FullBody", "Teeth"
        };

        private static List<ApparelLayerDef> layers;
        private static List<BodyPartGroupDef> groups;

        public static List<ApparelLayerDef> SlotLayers
        {
            get { Ensure(); return layers; }
        }

        private static void Ensure()
        {
            if (layers != null) return;

            layers = new List<ApparelLayerDef>();
            foreach (string name in LayerOrder)
            {
                ApparelLayerDef def = DefDatabase<ApparelLayerDef>.GetNamedSilentFail(name);
                if (def != null) layers.Add(def);
            }

            groups = new List<BodyPartGroupDef>();
            foreach (string name in GroupOrder)
            {
                BodyPartGroupDef def = DefDatabase<BodyPartGroupDef>.GetNamedSilentFail(name);
                if (def != null) groups.Add(def);
            }
        }

        public static List<BodyPartGroupDef> PreferredGroups
        {
            get { Ensure(); return groups; }
        }

        /// <summary>该装备是否位于配件层（护盾腰带、跳跃背包、烟雾背包等）。</summary>
        public static bool IsBeltLayer(ThingDef def)
        {
            return def != null && def.IsApparel && def.apparel != null
                && def.apparel.layers.Any(l => l != null && l.defName == "Belt");
        }

        public static bool InLayer(Apparel apparel, ApparelLayerDef layer)
        {
            return apparel != null && apparel.def != null && apparel.def.apparel != null
                && layer != null && apparel.def.apparel.layers.Contains(layer);
        }

        public static bool Covers(Apparel apparel, BodyPartGroupDef group)
        {
            return apparel != null && apparel.def != null && apparel.def.apparel != null
                && group != null && apparel.def.apparel.bodyPartGroups.Contains(group);
        }

        /// <summary>
        /// 找出与候选装备互斥的已穿戴装备。
        /// 直接使用原版 ApparelUtility.CanWearTogether 判定，避免自写的“层 + 部位组同名”
        /// 漏掉 Head/UpperHead 这类父子部位关系（漏判会导致原版 Wear 内部直接把旧件丢掉）。
        /// </summary>
        public static List<Apparel> ConflictsOf(Pawn pawn, ThingDef candidate)
        {
            var result = new List<Apparel>();
            if (pawn == null || pawn.apparel == null || candidate == null) return result;
            if (!candidate.IsApparel || candidate.apparel == null) return result;

            BodyDef body = pawn.RaceProps != null ? pawn.RaceProps.body : null;

            foreach (Apparel worn in pawn.apparel.WornApparel)
            {
                if (worn == null || worn.def == null || worn.def.apparel == null) continue;

                bool canWearTogether;
                try
                {
                    canWearTogether = body != null
                        ? ApparelUtility.CanWearTogether(worn.def, candidate, body)
                        : ManualCanWear(worn.def, candidate);
                }
                catch
                {
                    canWearTogether = ManualCanWear(worn.def, candidate);
                }

                if (!canWearTogether) result.Add(worn);
            }
            return result;
        }

        /// <summary>退化判定：同层且部位组有交集即互斥。</summary>
        private static bool ManualCanWear(ThingDef a, ThingDef b)
        {
            if (a == null || b == null || a.apparel == null || b.apparel == null) return true;
            bool sameLayer = a.apparel.layers.Intersect(b.apparel.layers).Any();
            bool overlap = a.apparel.bodyPartGroups.Intersect(b.apparel.bodyPartGroups).Any();
            return !(sameLayer && overlap);
        }

        /// <summary>该行是否覆盖这件装备（额部并入头部行，避免同一件头盔出现两次）。</summary>
        public static bool RowCovers(BodyPartGroupDef row, ThingDef apparelDef)
        {
            if (row == null || apparelDef == null || apparelDef.apparel == null) return false;

            foreach (BodyPartGroupDef g in apparelDef.apparel.bodyPartGroups)
            {
                if (g == row) return true;
                if (row.defName == "Head" && g != null && g.defName == "UpperHead") return true;
            }
            return false;
        }

        /// <summary>把 UpperHead 归并到 Head，避免同一部位出现两行。</summary>
        private static BodyPartGroupDef NormalizeGroup(BodyPartGroupDef group)
        {
            if (group == null) return null;
            if (group.defName != "UpperHead") return group;
            BodyPartGroupDef head = DefDatabase<BodyPartGroupDef>.GetNamedSilentFail("Head");
            return head ?? group;
        }

        /// <summary>当前人员实际会显示的部位行：已穿戴 + 库存可穿 + 基础行。</summary>
        public static List<BodyPartGroupDef> BuildRows(Pawn pawn, IEnumerable<ThingDef> stockDefs)
        {
            Ensure();

            var used = new HashSet<BodyPartGroupDef>();
            if (pawn != null && pawn.apparel != null)
            {
                foreach (Apparel apparel in pawn.apparel.WornApparel)
                {
                    if (apparel == null || apparel.def == null || apparel.def.apparel == null) continue;
                    foreach (BodyPartGroupDef g in apparel.def.apparel.bodyPartGroups) used.Add(NormalizeGroup(g));
                }
            }
            if (stockDefs != null)
            {
                foreach (ThingDef def in stockDefs)
                {
                    if (def == null || !def.IsApparel || def.apparel == null) continue;
                    foreach (BodyPartGroupDef g in def.apparel.bodyPartGroups) used.Add(NormalizeGroup(g));
                }
            }

            var rows = groups.Where(used.Contains).ToList();
            rows.AddRange(used.Where(g => g != null && !rows.Contains(g)));

            // 完全没有任何衣物时也让玩家看到基础槽位
            if (rows.Count == 0)
            {
                foreach (BodyPartGroupDef def in groups)
                {
                    rows.Add(def);
                    if (rows.Count >= 2) break;
                }
            }
            return rows;
        }

        /// <summary>从据点库存中找到指定 def 的第一件实体物品。</summary>
        public static Thing FirstThing(WorldObject outpost, ThingDef def)
        {
            if (outpost == null || def == null) return null;
            foreach (Thing thing in VOEBridge.ThingsOf(outpost))
            {
                if (thing == null || thing.Destroyed || thing is Pawn) continue;
                if (thing.def == def) return thing;
            }
            return null;
        }

        /// <summary>背包当前负重。</summary>
        public static float InventoryMass(Pawn pawn)
        {
            if (pawn == null || pawn.inventory == null) return 0f;
            float mass = 0f;
            foreach (Thing thing in pawn.inventory.innerContainer)
            {
                if (thing == null || thing.Destroyed) continue;
                mass += thing.GetStatValue(StatDefOf.Mass) * thing.stackCount;
            }
            return mass;
        }

        /// <summary>人员的携带重量上限（公斤）。</summary>
        public static float Capacity(Pawn pawn)
        {
            if (pawn == null) return 0f;
            return pawn.GetStatValue(StatDefOf.CarryingCapacity);
        }

        public static bool HasRoom(Pawn pawn, Thing thing)
        {
            if (pawn == null || thing == null) return false;
            float mass = thing.GetStatValue(StatDefOf.Mass) * Mathf.Max(1, thing.stackCount);
            return InventoryMass(pawn) + mass <= Capacity(pawn) + 0.001f;
        }

        /// <summary>底部对比条文本：价值 / 关键属性 / 重量。</summary>
        public static string Preview(Thing thing)
        {
            if (thing == null) return "";
            var sb = new StringBuilder();

            sb.Append("OPR.Armory.Stat.Value".Translate().ToString());
            sb.Append(' ').Append(Mathf.RoundToInt(thing.MarketValue));

            if (thing.def.IsApparel)
            {
                AppendPercent(sb, "OPR.Armory.Stat.Sharp", StatDefOf.ArmorRating_Sharp, thing);
                AppendPercent(sb, "OPR.Armory.Stat.Blunt", StatDefOf.ArmorRating_Blunt, thing);
            }
            else if (thing.def.IsWeapon)
            {
                VerbProperties verb = thing.def.Verbs != null ? thing.def.Verbs.FirstOrDefault() : null;
                if (verb != null)
                {
                    sb.Append("   ").Append("OPR.Armory.Stat.Range".Translate().ToString());
                    sb.Append(' ').Append(Mathf.RoundToInt(verb.range));
                }
            }

            sb.Append("   ").Append("OPR.Armory.Stat.Mass".Translate().ToString());
            sb.Append(' ').Append(thing.GetStatValue(StatDefOf.Mass).ToString("0.0"));
            return sb.ToString();
        }

        private static void AppendPercent(StringBuilder sb, string key, StatDef stat, Thing thing)
        {
            if (stat == null) return;
            sb.Append("   ").Append(key.Translate().ToString());
            sb.Append(' ').Append(Mathf.RoundToInt(thing.GetStatValue(stat) * 100f)).Append('%');
        }

        /// <summary>武器悬浮信息：伤害、DPS、连发、射程、预热/冷却、命中率、价值、重量。</summary>
        public static string WeaponTooltip(Thing weapon)
        {
            if (weapon == null) return "";

            var sb = new StringBuilder();
            sb.AppendLine(weapon.LabelCap.ToString());

            VerbProperties verb = weapon.def.Verbs != null ? weapon.def.Verbs.FirstOrDefault() : null;
            if (verb == null)
            {
                AppendLine(sb, "OPR.Armory.Stat.Value", Mathf.RoundToInt(weapon.MarketValue).ToString());
                AppendLine(sb, "OPR.Armory.Stat.Mass", weapon.GetStatValue(StatDefOf.Mass).ToString("0.0"));
                return sb.ToString();
            }

            if (weapon.def.IsMeleeWeapon)
            {
                AppendLine(sb, "OPR.Armory.Stat.Damage", verb.meleeDamageBaseAmount.ToString());
                AppendLine(sb, "OPR.Armory.Stat.Cooldown", verb.defaultCooldownTime.ToString("0.00") + "s");
            }
            else
            {
                // 1.7：枪械本身没有 projectile，伤害在“弹体 def”的 ProjectileProperties 上
                float damage = 0f;
                try
                {
                    ThingDef projectileDef = verb.defaultProjectile;
                    if (projectileDef != null && projectileDef.projectile != null)
                    {
                        damage = projectileDef.projectile.GetDamageAmount(projectileDef, null, new StringBuilder());
                    }
                }
                catch
                {
                    damage = 0f;
                }

                float cooldown = weapon.GetStatValue(StatDefOf.RangedWeapon_Cooldown);
                int burst = Mathf.Max(1, verb.burstShotCount);
                float cycle = verb.warmupTime + cooldown
                    + Mathf.Max(0, burst - 1) * verb.ticksBetweenBurstShots / 60f;
                float dps = cycle > 0.001f ? damage * burst / cycle : 0f;

                string damageLine = Mathf.RoundToInt(damage).ToString();
                if (burst > 1) damageLine += "  x" + burst;
                AppendLine(sb, "OPR.Armory.Stat.Damage", damageLine);
                AppendLine(sb, "OPR.Armory.Stat.Dps", dps.ToString("0.0"));

                AppendLine(sb, "OPR.Armory.Stat.Range", Mathf.RoundToInt(verb.range).ToString());
                AppendLine(sb, "OPR.Armory.Stat.Warmup", verb.warmupTime.ToString("0.00") + "s");
                AppendLine(sb, "OPR.Armory.Stat.Cooldown", cooldown.ToString("0.00") + "s");

                string acc = "OPR.Armory.Stat.AccTouch".Translate().ToString() + " "
                    + Mathf.RoundToInt(weapon.GetStatValue(StatDefOf.AccuracyTouch) * 100f) + "%   "
                    + "OPR.Armory.Stat.AccShort".Translate().ToString() + " "
                    + Mathf.RoundToInt(weapon.GetStatValue(StatDefOf.AccuracyShort) * 100f) + "%   "
                    + "OPR.Armory.Stat.AccMedium".Translate().ToString() + " "
                    + Mathf.RoundToInt(weapon.GetStatValue(StatDefOf.AccuracyMedium) * 100f) + "%   "
                    + "OPR.Armory.Stat.AccLong".Translate().ToString() + " "
                    + Mathf.RoundToInt(weapon.GetStatValue(StatDefOf.AccuracyLong) * 100f) + "%";
                AppendLine(sb, "OPR.Armory.Stat.Accuracy", acc);
            }

            AppendLine(sb, "OPR.Armory.Stat.Value", Mathf.RoundToInt(weapon.MarketValue).ToString());
            AppendLine(sb, "OPR.Armory.Stat.Mass", weapon.GetStatValue(StatDefOf.Mass).ToString("0.0"));
            sb.Append("OPR.Armory.RightClick".Translate().ToString());
            return sb.ToString();
        }

        private static void AppendLine(StringBuilder sb, string key, string value)
        {
            sb.Append(key.Translate().ToString()).Append(": ").AppendLine(value);
        }

        /// <summary>该层的显示文本；没有对应翻译时退回 Def 自己的标签。</summary>
        public static string LayerLabel(ApparelLayerDef layer)
        {
            if (layer == null) return "OPR.Armory.Layer.Other".Translate().ToString();

            string key = "OPR.Armory.Layer." + layer.defName;
            string translated = key.Translate().ToString();
            return translated == key ? layer.LabelCap.ToString() : translated;
        }

        /// <summary>技能等级；没有技能系统或该技能被禁用时返回 -1。</summary>
        public static int SkillLevel(Pawn pawn, string skillDefName)
        {
            if (pawn == null || pawn.skills == null) return -1;
            SkillDef def = DefDatabase<SkillDef>.GetNamedSilentFail(skillDefName);
            if (def == null) return -1;
            SkillRecord record = pawn.skills.GetSkill(def);
            return record != null ? record.Level : -1;
        }

        /// <summary>品质星级（普通及以下不显示）。</summary>
        public static string QualityStars(Thing thing)
        {
            if (thing == null) return "";
            QualityCategory quality;
            if (!thing.TryGetQuality(out quality)) return "";
            int stars = Mathf.Clamp((int)quality - (int)QualityCategory.Good, 0, 5);
            if (stars <= 0) return "";
            return new string('\u2605', stars);
        }

        /// <summary>
        /// 底部对比文本：候选装备相对“当前占位装备”的差值，带颜色箭头。
        /// reference 为 null 时只显示绝对值。
        /// </summary>
        public static string CompareText(Thing candidate, Thing reference)
        {
            if (candidate == null) return "";

            var sb = new StringBuilder();
            sb.Append(candidate.LabelCap.ToString());

            AppendDelta(sb, "OPR.Armory.Stat.Value", candidate.MarketValue,
                reference != null ? reference.MarketValue : -1f, false);

            if (candidate.def.IsApparel)
            {
                AppendDelta(sb, "OPR.Armory.Stat.Sharp", candidate.GetStatValue(StatDefOf.ArmorRating_Sharp) * 100f,
                    reference != null ? reference.GetStatValue(StatDefOf.ArmorRating_Sharp) * 100f : -1f, true);
                AppendDelta(sb, "OPR.Armory.Stat.Blunt", candidate.GetStatValue(StatDefOf.ArmorRating_Blunt) * 100f,
                    reference != null ? reference.GetStatValue(StatDefOf.ArmorRating_Blunt) * 100f : -1f, true);
            }
            else if (candidate.def.IsWeapon)
            {
                VerbProperties verb = candidate.def.Verbs != null ? candidate.def.Verbs.FirstOrDefault() : null;
                VerbProperties refVerb = reference != null && reference.def.Verbs != null
                    ? reference.def.Verbs.FirstOrDefault()
                    : null;
                if (verb != null)
                {
                    AppendDelta(sb, "OPR.Armory.Stat.Range", verb.range,
                        refVerb != null ? refVerb.range : -1f, false);
                }
            }

            AppendDelta(sb, "OPR.Armory.Stat.Mass", candidate.GetStatValue(StatDefOf.Mass),
                reference != null ? reference.GetStatValue(StatDefOf.Mass) : -1f, false);

            return sb.ToString();
        }

        private static void AppendDelta(StringBuilder sb, string key, float value, float reference, bool percent)
        {
            sb.Append("   ").Append(key.Translate().ToString()).Append(' ');
            sb.Append(percent ? Mathf.RoundToInt(value) + "%" : Mathf.RoundToInt(value).ToString());

            if (reference < 0f) return;

            float delta = value - reference;
            if (Mathf.Abs(delta) < 0.5f) return;

            string arrow = delta > 0f ? "\u25b2" : "\u25bc";
            string color = delta > 0f ? "#8FE08F" : "#FF8C7C";
            string shown = percent ? Mathf.RoundToInt(Mathf.Abs(delta)) + "%" : Mathf.RoundToInt(Mathf.Abs(delta)).ToString();
            sb.Append(" <color=").Append(color).Append('>').Append(arrow).Append(shown).Append("</color>");
        }

        public static bool CompatibleWithCell(Pawn pawn, ThingDef def, BodyPartGroupDef group, ApparelLayerDef layer)
        {
            if (pawn == null || def == null || !def.IsApparel || def.apparel == null) return false;
            if (!RowCovers(group, def)) return false;
            if (layer != null) return def.apparel.layers.Contains(layer);
            // “其他”列：不属于任何已知层
            return !SlotLayers.Any(l => def.apparel.layers.Contains(l));
        }
    }
}
