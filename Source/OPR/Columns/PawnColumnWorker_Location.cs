using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 所在地列：据点名（浅蓝）/ 殖民地名（白）/ 商队名（黄）。
    /// 点击可在世界地图上定位该据点或商队。
    /// </summary>
    public class PawnColumnWorker_Location : PawnColumnWorker_OPRBase
    {
        private static readonly Color OutpostColor = new Color(0.55f, 0.80f, 1f);
        private static readonly Color CaravanColor = new Color(1f, 0.90f, 0.45f);

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            string label = RosterPawns.LocationLabel(pawn);
            if (label == null) return;

            WorldObject target = RosterPawns.JumpTarget(pawn);

            GUI.BeginGroup(rect);
            Rect labelRect = new Rect(4f, 0f, rect.width - 8f, rect.height);
            GenUI.SetLabelAlign(TextAnchor.MiddleLeft);
            GUI.color = TintFor(pawn);
            Widgets.Label(labelRect, label.Truncate(labelRect.width));
            GUI.color = Color.white;
            GenUI.ResetLabelAlign();
            GUI.EndGroup();

            if (target != null)
            {
                // 据点：名称后直接跟库存燃料，例如「伊特特（燃料：100）」
                string tip = label;
                if (VOEBridge.IsOutpost(target))
                {
                    tip += "（" + "OPR.Location.FuelShort".Translate(BatchOps.FuelStockOf(target)) + "）";
                }
                tip += "\n" + "OPR.Location.ClickToJump".Translate();

                TooltipHandler.TipRegion(rect, tip);
                if (Widgets.ButtonInvisible(rect))
                {
                    JumpTo(target);
                }
            }
        }

        public override int Compare(Pawn a, Pawn b)
        {
            return string.CompareOrdinal(RosterPawns.LocationLabel(a), RosterPawns.LocationLabel(b));
        }

        private static Color TintFor(Pawn pawn)
        {
            if (pawn.Spawned) return Color.white;
            WorldObject target = RosterPawns.JumpTarget(pawn);
            if (target is Caravan) return CaravanColor;
            if (VOEBridge.IsOutpost(target)) return OutpostColor;
            return Color.white;
        }

        private static void JumpTo(WorldObject target)
        {
            Find.WorldSelector.ClearSelection();
            Find.WorldSelector.Select(target);
            Find.World.renderer.wantedMode = WorldRenderMode.Planet;
            CameraJumper.TryJump(new GlobalTargetInfo(target));
        }
    }
}
