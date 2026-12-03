using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 技能列：热忱火焰图标 + 等级数字，悬浮显示原版技能详情提示。
    /// 参考 Numbers 的同类列实现。
    /// </summary>
    public class PawnColumnWorker_SkillOPR : PawnColumnWorker_OPRBase
    {
        private static readonly Color DisabledColor = new Color(1f, 1f, 1f, 0.5f);

        private static Texture2D passionMinorIcon;
        private static Texture2D passionMajorIcon;
        private static bool passionLookedUp;

        private static readonly MethodInfo getSkillDescription =
            typeof(SkillUI).GetMethod("GetSkillDescription",
                BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.InvokeMethod,
                null, new[] { typeof(SkillRecord) }, null);

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            SkillDef skillDef = def.GetModExtension<SkillColumnExtension>()?.skill;
            if (skillDef == null) return;

            SkillRecord skill = pawn.skills != null ? pawn.skills.GetSkill(skillDef) : null;
            if (skill == null) return;

            EnsureTextures();

            GUI.BeginGroup(rect);

            Rect iconRect = new Rect(2f, (rect.height - 22f) / 2f, 22f, 22f);
            if (skill.passion > Passion.None)
            {
                Texture2D icon = skill.passion == Passion.Major ? passionMajorIcon : passionMinorIcon;
                if (icon != null) GUI.DrawTexture(iconRect, icon);
            }

            Rect labelRect = new Rect(iconRect.xMax + 2f, 0f, rect.width - iconRect.xMax - 2f, rect.height);
            GenUI.SetLabelAlign(TextAnchor.MiddleLeft);
            if (skill.TotallyDisabled)
            {
                GUI.color = DisabledColor;
                Widgets.Label(labelRect, "-");
                GUI.color = Color.white;
            }
            else
            {
                Widgets.Label(labelRect, skill.Level.ToStringCached());
            }
            GenUI.ResetLabelAlign();

            GUI.EndGroup();

            string tip = GetTip(skill);
            if (!tip.NullOrEmpty())
            {
                TooltipHandler.TipRegion(rect, tip);
            }
        }

        public override int Compare(Pawn a, Pawn b)
        {
            SkillDef skillDef = def.GetModExtension<SkillColumnExtension>()?.skill;
            if (skillDef == null) return 0;

            int levelA = a.skills != null ? (a.skills.GetSkill(skillDef)?.GetLevel(true) ?? 0) : 0;
            int levelB = b.skills != null ? (b.skills.GetSkill(skillDef)?.GetLevel(true) ?? 0) : 0;
            int cmp = levelA.CompareTo(levelB);
            if (cmp != 0) return cmp;

            float xpA = a.skills != null ? (a.skills.GetSkill(skillDef)?.XpTotalEarned ?? 0f) : 0f;
            float xpB = b.skills != null ? (b.skills.GetSkill(skillDef)?.XpTotalEarned ?? 0f) : 0f;
            return xpA.CompareTo(xpB);
        }

        private static string GetTip(SkillRecord skill)
        {
            if (getSkillDescription == null) return null;
            return getSkillDescription.Invoke(null, new object[] { skill }) as string;
        }

        private static void EnsureTextures()
        {
            if (passionLookedUp) return;
            passionLookedUp = true;
            passionMinorIcon = ContentFinder<Texture2D>.Get("UI/Icons/PassionMinor", false);
            passionMajorIcon = ContentFinder<Texture2D>.Get("UI/Icons/PassionMajor", false);
        }
    }
}
