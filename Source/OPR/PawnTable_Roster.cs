using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace OPR
{
    /// <summary>
    /// 名册表格实例类型。构造签名必须与原版 MainTabWindow_PawnTable.CreateTable 的调用一致。
    /// </summary>
    public class PawnTable_Roster : PawnTable
    {
        public PawnTable_Roster(PawnTableDef def, Func<IEnumerable<Pawn>> pawnsGetter, int uiWidth, int uiHeight)
            : base(def, pawnsGetter, uiWidth, uiHeight)
        {
            // 宽度钳制到列宽总和附近（列宽已由 worker 锁死，剩余空间不再被瓜分）；
            // 最大高度按设置中的比例缩放（同 Numbers 的"窗口最大高度"）
            int maxWidth = Math.Min(uiWidth, def.minWidth + 40);
            SetMinMaxSize(def.minWidth, maxWidth, 0, (int)(uiHeight * OPR_Settings.maxHeightRatio));
        }
    }
}
