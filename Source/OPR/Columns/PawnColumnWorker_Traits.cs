using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 特性列：以间隔点连接全部特性，悬浮显示完整特性列表。
    /// </summary>
    public class PawnColumnWorker_Traits : PawnColumnWorker_OPRBase
    {
        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            List<string> labels = TraitLabels(pawn);

            GUI.BeginGroup(rect);
            Rect labelRect = new Rect(4f, 0f, rect.width - 8f, rect.height);
            GenUI.SetLabelAlign(TextAnchor.MiddleLeft);
            if (labels.Count == 0)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.4f);
                Widgets.Label(labelRect, "-");
                GUI.color = Color.white;
            }
            else
            {
                Widgets.Label(labelRect, string.Join(" · ", labels).Truncate(labelRect.width));
            }
            GenUI.ResetLabelAlign();
            GUI.EndGroup();

            if (labels.Count > 0)
            {
                TooltipHandler.TipRegion(rect, string.Join("\n", labels));
            }
        }

        public override int Compare(Pawn a, Pawn b)
        {
            return string.CompareOrdinal(
                string.Join(",", TraitLabels(a)),
                string.Join(",", TraitLabels(b)));
        }

        private static List<string> TraitLabels(Pawn pawn)
        {
            var result = new List<string>();
            if (pawn.story != null && pawn.story.traits != null)
            {
                foreach (Trait trait in pawn.story.traits.allTraits)
                {
                    result.Add(trait.LabelCap);
                }
            }
            return result;
        }
    }
}
