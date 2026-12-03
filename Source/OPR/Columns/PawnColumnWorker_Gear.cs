using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 装备列：主武器图标 + 防护最高的三件衣物图标，悬浮显示全部装备名称。
    /// </summary>
    public class PawnColumnWorker_Gear : PawnColumnWorker_OPRBase
    {
        private const float IconSize = 24f;
        private const float IconGap = 2f;
        private const int MaxApparelIcons = 5;

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            ThingWithComps primary = pawn.equipment != null ? pawn.equipment.Primary : null;
            List<Apparel> apparels = pawn.apparel != null
                ? pawn.apparel.WornApparel
                    .OrderByDescending(a => a.GetStatValue(StatDefOf.ArmorRating_Sharp))
                    .Take(MaxApparelIcons)
                    .ToList()
                : new List<Apparel>();

            var tip = new List<string>();
            float x = rect.x + 3f;
            float y = rect.y + (rect.height - IconSize) / 2f;

            if (primary != null)
            {
                Widgets.ThingIcon(new Rect(x, y, IconSize, IconSize), primary);
                tip.Add(primary.LabelCap);
                x += IconSize + IconGap;
            }

            foreach (Apparel apparel in apparels)
            {
                Widgets.ThingIcon(new Rect(x, y, IconSize, IconSize), apparel);
                tip.Add(apparel.LabelCap);
                x += IconSize + IconGap;
            }

            if (primary == null && apparels.Count == 0)
            {
                GenUI.SetLabelAlign(TextAnchor.MiddleLeft);
                GUI.color = new Color(1f, 1f, 1f, 0.4f);
                Widgets.Label(new Rect(rect.x + 4f, rect.y, rect.width - 8f, rect.height), "OPR.Gear.None".Translate());
                GUI.color = Color.white;
                GenUI.ResetLabelAlign();
            }
            else if (tip.Count > 0)
            {
                TooltipHandler.TipRegion(rect, string.Join("\n", tip));
            }

            // 点击装备格 → 打开该人员所在据点的军械库
            if (Widgets.ButtonInvisible(rect))
            {
                WorldObject outpost = RosterPawns.OutpostOf(pawn);
                if (outpost == null)
                {
                    Messages.Message("OPR.Armory.NoOutpost".Translate(), MessageTypeDefOf.RejectInput, false);
                }
                else
                {
                    Find.WindowStack.Add(new Dialog_Armory(outpost, pawn));
                }
            }
        }

        public override int Compare(Pawn a, Pawn b)
        {
            float gearA = GearScore(a);
            float gearB = GearScore(b);
            return gearA.CompareTo(gearB);
        }

        /// <summary>粗略装备评分：主武器市场价值 + 全部衣物的锐防/钝防，用于列排序。</summary>
        private static float GearScore(Pawn pawn)
        {
            float score = 0f;
            if (pawn.equipment != null && pawn.equipment.Primary != null)
            {
                score += pawn.equipment.Primary.MarketValue;
            }
            if (pawn.apparel != null)
            {
                foreach (Apparel apparel in pawn.apparel.WornApparel)
                {
                    score += apparel.GetStatValue(StatDefOf.ArmorRating_Sharp) * 200f;
                    score += apparel.GetStatValue(StatDefOf.ArmorRating_Blunt) * 100f;
                }
            }
            return score;
        }
    }
}
