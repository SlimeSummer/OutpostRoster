using RimWorld;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 身份列：殖民者 / 奴隶 / 囚犯。
    /// </summary>
    public class PawnColumnWorker_Status : PawnColumnWorker_OPRBase
    {
        private static readonly Color SlaveColor = new Color(0.75f, 0.65f, 1f);
        private static readonly Color PrisonerColor = new Color(1f, 0.70f, 0.55f);

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            string key;
            Color color;
            Classify(pawn, out key, out color);

            // 表格 cell 的 rect 是屏幕绝对坐标，必须直接偏移，不能用局部坐标
            GenUI.SetLabelAlign(TextAnchor.MiddleLeft);
            Rect labelRect = new Rect(rect.x + 4f, rect.y, rect.width - 8f, rect.height);
            GUI.color = color;
            Widgets.Label(labelRect, key.Translate());
            GUI.color = Color.white;
            GenUI.ResetLabelAlign();
        }

        public override int Compare(Pawn a, Pawn b)
        {
            Classify(a, out string ka, out _);
            Classify(b, out string kb, out _);
            return string.CompareOrdinal(ka, kb);
        }

        private static void Classify(Pawn pawn, out string translationKey, out Color color)
        {
            if (pawn.IsSlaveOfColony)
            {
                translationKey = "OPR.Status.Slave";
                color = SlaveColor;
            }
            else if (pawn.IsPrisonerOfColony)
            {
                translationKey = "OPR.Status.Prisoner";
                color = PrisonerColor;
            }
            else if (pawn.IsFreeColonist)
            {
                translationKey = "OPR.Status.Colonist";
                color = Color.white;
            }
            else
            {
                translationKey = "OPR.Status.Other";
                color = new Color(1f, 1f, 1f, 0.7f);
            }
        }
    }
}
