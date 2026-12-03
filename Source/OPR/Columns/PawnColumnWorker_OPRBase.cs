using RimWorld;
using Verse;

namespace OPR
{
    /// <summary>
    /// 本模组所有列 worker 的基类：把列宽完全锁死为 XML 定义的 width。
    /// 原版表格会在剩余空间里重新分配列宽（受 GetMinWidth/GetMaxWidth 约束），
    /// 上下限都锁成同一值即可保证布局确定、不受其他列数量影响。
    /// </summary>
    public abstract class PawnColumnWorker_OPRBase : PawnColumnWorker
    {
        public override int GetMinWidth(PawnTable table)
        {
            return def.width > 0 ? def.width : base.GetMinWidth(table);
        }

        public override int GetMaxWidth(PawnTable table)
        {
            return def.width > 0 ? def.width : base.GetMaxWidth(table);
        }
    }
}
