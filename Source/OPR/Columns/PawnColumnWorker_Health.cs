using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 健康列：意识百分比（按状态着色，倒地显红），悬浮查看疼痛、主要身体能力与伤病列表。
    /// </summary>
    public class PawnColumnWorker_Health : PawnColumnWorker_OPRBase
    {
        private static readonly Color GoodColor = new Color(0.65f, 1f, 0.65f);
        private static readonly Color WarnColor = new Color(1f, 0.85f, 0.4f);
        private static readonly Color BadColor = new Color(1f, 0.5f, 0.45f);

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            float consciousness = Cap(pawn, PawnCapacityDefOf.Consciousness);

            GenUI.SetLabelAlign(TextAnchor.MiddleLeft);
            Rect labelRect = new Rect(rect.x + 4f, rect.y, rect.width - 8f, rect.height);

            if (pawn.Downed)
            {
                GUI.color = BadColor;
                Widgets.Label(labelRect, "OPR.Health.Downed".Translate());
            }
            else
            {
                GUI.color = ColorFor(consciousness);
                Widgets.Label(labelRect, Mathf.RoundToInt(consciousness * 100f) + "%");
            }
            GUI.color = Color.white;
            GenUI.ResetLabelAlign();

            TooltipHandler.TipRegion(rect, BuildTooltip(pawn));
        }

        public override int Compare(Pawn a, Pawn b)
        {
            // 疼痛高者排后面；疼痛相同再比意识
            float painA = a.health != null ? a.health.hediffSet.PainTotal : 0f;
            float painB = b.health != null ? b.health.hediffSet.PainTotal : 0f;
            int cmp = painB.CompareTo(painA);
            if (cmp != 0) return cmp;
            return Cap(a, PawnCapacityDefOf.Consciousness).CompareTo(Cap(b, PawnCapacityDefOf.Consciousness));
        }

        private static float Cap(Pawn pawn, PawnCapacityDef cap)
        {
            if (pawn.health == null || cap == null) return 1f;
            return pawn.health.capacities.GetLevel(cap);
        }

        private static Color ColorFor(float consciousness)
        {
            if (consciousness < 0.6f) return BadColor;
            if (consciousness < 0.9f) return WarnColor;
            return GoodColor;
        }

        private static string BuildTooltip(Pawn pawn)
        {
            var sb = new StringBuilder();
            if (pawn.health == null) return "";

            sb.AppendLine("OPR.Health.Pain".Translate() + ": " + Mathf.RoundToInt(pawn.health.hediffSet.PainTotal * 100f) + "%");
            sb.AppendLine("OPR.Health.Consciousness".Translate() + ": " + Mathf.RoundToInt(Cap(pawn, PawnCapacityDefOf.Consciousness) * 100f) + "%");
            sb.AppendLine("OPR.Health.Moving".Translate() + ": " + Mathf.RoundToInt(Cap(pawn, PawnCapacityDefOf.Moving) * 100f) + "%");
            sb.AppendLine("OPR.Health.Manipulation".Translate() + ": " + Mathf.RoundToInt(Cap(pawn, PawnCapacityDefOf.Manipulation) * 100f) + "%");
            sb.AppendLine("OPR.Health.Sight".Translate() + ": " + Mathf.RoundToInt(Cap(pawn, PawnCapacityDefOf.Sight) * 100f) + "%");

            var seen = new HashSet<string>();
            var hediffLines = new List<string>();
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
                if (!hediff.Visible) continue;
                if (seen.Add(hediff.LabelCap))
                {
                    hediffLines.Add(hediff.LabelCap);
                }
            }

            sb.AppendLine();
            sb.AppendLine("OPR.Health.Hediffs".Translate() + ":");
            if (hediffLines.Count == 0)
            {
                sb.Append("OPR.Health.None".Translate());
            }
            else
            {
                sb.Append(string.Join("\n", hediffLines.ToArray()));
            }
            return sb.ToString();
        }
    }
}
