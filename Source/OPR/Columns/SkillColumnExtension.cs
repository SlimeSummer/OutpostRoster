using RimWorld;
using Verse;

namespace OPR
{
    /// <summary>
    /// 挂在技能 PawnColumnDef 上的扩展：XML 里指定这一列对应哪个 SkillDef。
    /// </summary>
    public class SkillColumnExtension : DefModExtension
    {
        public SkillDef skill;
    }
}
