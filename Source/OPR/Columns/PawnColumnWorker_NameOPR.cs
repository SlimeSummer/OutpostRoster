using RimWorld;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 自有名字列：完全自绘（不调用原版 PawnColumnWorker_Label 的绘制，
    /// 彻底移除其“点击跳转/选中”行为）。点击名字直接打开该人物信息卡。
    /// 宽度锁死为 XML 定义的 width，避免共享列被表格拉伸占满剩余空间。
    /// </summary>
    public class PawnColumnWorker_NameOPR : PawnColumnWorker
    {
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
            const float iconSize = 34f;
            Rect iconRect = new Rect(rect.x, rect.y + (rect.height - iconSize) / 2f, iconSize, iconSize);
            try
            {
                RenderTexture portrait = PortraitsCache.Get(pawn, new Vector2(iconSize, iconSize), Rot4.South);
                if (portrait != null) GUI.DrawTexture(iconRect, portrait, ScaleMode.ScaleToFit);
            }
            catch
            {
                // 头像失败就退化为图标
                Widgets.ThingIcon(iconRect, pawn);
            }

            // 名字
            Rect labelRect = new Rect(iconRect.xMax + 4f, rect.y,
                Mathf.Max(10f, rect.width - iconSize - 8f), rect.height);
            if (Mouse.IsOver(rect)) GUI.color = GenUI.MouseoverColor;
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.Font = GameFont.Small;
            Widgets.Label(labelRect, pawn.LabelShortCap.ToString().Truncate(labelRect.width));
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;

            TooltipHandler.TipRegion(rect, "OPR.Roster.ClickForInfo".Translate());

            if (Widgets.ButtonInvisible(rect, false))
            {
                Find.WindowStack.Add(new Dialog_InfoCard(pawn));
            }
        }
    }
}
