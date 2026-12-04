using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 自有名字列：完全自绘（不调用原版 PawnColumnWorker_Label 的绘制，
    /// 彻底移除其“点击跳转/选中”行为）。点击名字直接打开该人物信息卡。
    /// 收藏人员名字前显示金色★；Tooltip 列出所属分组。
    /// 宽度锁死为 XML 定义的 width，避免共享列被表格拉伸占满剩余空间。
    /// </summary>
    public class PawnColumnWorker_NameOPR : PawnColumnWorker
    {
        private const float IconSize = 34f;
        private const float StarWidth = 14f;

        public override int GetMinWidth(PawnTable table)
        {
            return def.width > 0 ? def.width : 34;
        }

        public override int GetMaxWidth(PawnTable table)
        {
            return def.width > 0 ? def.width : 300;
        }

        public override int GetOptimalWidth(PawnTable table)
        {
            return def.width > 0 ? def.width : 120;
        }

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            if (pawn == null) return;

            // 左侧头像
            Rect iconRect = new Rect(rect.x, rect.y + (rect.height - IconSize) / 2f, IconSize, IconSize);
            try
            {
                RenderTexture portrait = PortraitsCache.Get(pawn, new Vector2(IconSize, IconSize), Rot4.South);
                if (portrait != null) GUI.DrawTexture(iconRect, portrait, ScaleMode.ScaleToFit);
            }
            catch
            {
                // 头像失败就退化为图标
                Widgets.ThingIcon(iconRect, pawn);
            }

            float x = iconRect.xMax + 4f;

            // 收藏星标（★ 走系统字体回退，可在中文环境正常显示）
            if (RosterGroups.IsFavorite(pawn))
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = RosterGroups.FavoriteColor;
                Widgets.Label(new Rect(x, rect.y, StarWidth, rect.height), "★");
                GUI.color = Color.white;
                x += StarWidth;
            }

            // 名字
            Rect labelRect = new Rect(x, rect.y, Mathf.Max(10f, rect.xMax - x - 2f), rect.height);
            if (Mouse.IsOver(rect)) GUI.color = GenUI.MouseoverColor;
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.Font = GameFont.Small;
            Widgets.Label(labelRect, pawn.LabelShortCap.ToString().Truncate(labelRect.width));
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;

            TooltipHandler.TipRegion(rect, BuildTooltip(pawn));

            if (Widgets.ButtonInvisible(rect, false))
            {
                Find.WindowStack.Add(new Dialog_InfoCard(pawn));
            }
        }

        private static string BuildTooltip(Pawn pawn)
        {
            string tip = "OPR.Roster.ClickForInfo".Translate().ToString();

            List<string> groups = RosterGroups.GroupNamesOf(pawn);
            if (groups.Count > 0)
            {
                tip = "OPR.Group.Tooltip".Translate(string.Join("、", groups.ToArray())) + "\n" + tip;
            }
            return tip;
        }
    }
}
