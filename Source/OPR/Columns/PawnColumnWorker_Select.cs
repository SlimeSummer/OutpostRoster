using RimWorld;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 复选框列：用于多选人员进行批量操作（撤回商队 / 空投）。
    /// 选中状态存于 BatchOps（会话级，按 thingIDNumber 记录，表格刷新后仍保留）。
    /// </summary>
    public class PawnColumnWorker_Select : PawnColumnWorker_OPRBase
    {
        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            int id = pawn.thingIDNumber;
            bool on = BatchOps.Selected.Contains(id);
            bool before = on;
            Rect boxRect = new Rect(rect.x + (rect.width - 24f) / 2f, rect.y + (rect.height - 24f) / 2f, 24f, 24f);
            Widgets.Checkbox(boxRect.position, ref on);
            if (on != before)
            {
                if (on)
                {
                    BatchOps.Selected.Add(id);
                }
                else
                {
                    BatchOps.Selected.Remove(id);
                }
            }
        }
    }
}
