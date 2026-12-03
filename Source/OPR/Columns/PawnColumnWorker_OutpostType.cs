using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 地区类型列：据点显示据点类型（读取 WorldObjectDef 的 label，随 VOE 汉化显示"农场据点"等），
    /// 殖民地显示"殖民地"，商队显示"商队"。支持表头点击排序（按显示文本）。
    /// </summary>
    public class PawnColumnWorker_OutpostType : PawnColumnWorker_OPRBase
    {
        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            string text = TypeText(pawn);
            if (text.NullOrEmpty()) return;

            GenUI.SetLabelAlign(TextAnchor.MiddleLeft);
            Rect labelRect = new Rect(rect.x + 4f, rect.y, rect.width - 8f, rect.height);
            Widgets.Label(labelRect, text);
            GenUI.ResetLabelAlign();
        }

        public override int Compare(Pawn a, Pawn b)
        {
            return string.CompareOrdinal(TypeText(a), TypeText(b));
        }

        /// <summary>单元格与排序共用的显示文本。</summary>
        private static string TypeText(Pawn pawn)
        {
            WorldObject outpost = RosterPawns.OutpostOf(pawn);
            if (outpost != null)
            {
                return outpost.def != null ? outpost.def.LabelCap : null;
            }
            if (pawn.Spawned && pawn.Map != null)
            {
                return "OPR.Type.Colony".Translate();
            }
            return "OPR.Type.Caravan".Translate();
        }
    }
}
