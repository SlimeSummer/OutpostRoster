using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// "临时人员"管理窗口：列出所有带临时派遣标记的人员（按所属据点分组），
    /// 每人可单独送回（空投回原据点，扣该据点燃料）或转正（摘除标记成为正式居民），
    /// 底部"全部送回"按据点分组批量返回。
    /// </summary>
    public class Dialog_GarrisonReturn : Window
    {
        private Vector2 scrollPos;

        private const float RowHeight = 34f;
        private const float GroupHeaderHeight = 30f;
        private const float FooterHeight = 46f;
        private const float MiniButtonWidth = 62f;

        public Dialog_GarrisonReturn()
        {
            doCloseX = true;
            closeOnClickedOutside = true;
            absorbInputAroundWindow = true;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(560f, 440f); }
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Rect titleRect = new Rect(inRect.x, inRect.y, inRect.width, 32f);
            Widgets.Label(titleRect, "OPR.Garrison.Title".Translate());

            Rect footerRect = new Rect(inRect.x, inRect.yMax - FooterHeight, inRect.width, FooterHeight);
            Rect listRect = new Rect(inRect.x, titleRect.yMax + 4f, inRect.width,
                inRect.height - 32f - FooterHeight - 8f);

            Dictionary<WorldObject, List<Pawn>> groups = BatchOps.GarrisonGroups();

            DoList(listRect, groups);
            DoFooter(footerRect, groups);
        }

        private void DoList(Rect outRect, Dictionary<WorldObject, List<Pawn>> groups)
        {
            if (groups.Count == 0)
            {
                Text.Font = GameFont.Small;
                GUI.color = Color.gray;
                Widgets.Label(new Rect(outRect.x + 8f, outRect.y + 8f, outRect.width - 16f, 30f),
                    "OPR.Garrison.None".Translate());
                GUI.color = Color.white;
                return;
            }

            float viewHeight = 0f;
            foreach (KeyValuePair<WorldObject, List<Pawn>> kv in groups)
            {
                viewHeight += GroupHeaderHeight + kv.Value.Count * RowHeight;
            }

            Rect viewRect = new Rect(0f, 0f, outRect.width - 16f, viewHeight);
            Widgets.BeginScrollView(outRect, ref scrollPos, viewRect);

            float y = 0f;
            foreach (KeyValuePair<WorldObject, List<Pawn>> kv in groups)
            {
                WorldObject home = kv.Key;
                int fuelTotal = kv.Value.Where(BatchOps.CanReturnNow)
                    .Sum(p => Mathf.Max(0, BatchOps.GarrisonReturnFuel(p, home)));

                // 组头：据点名 + 送回燃料需求 / 库存
                Rect headerRect = new Rect(0f, y, viewRect.width, GroupHeaderHeight);
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleLeft;
                string header = "OPR.Garrison.GroupHeader".Translate(
                    VOEBridge.OutpostName(home), fuelTotal, BatchOps.FuelStockOf(home));
                if (BatchOps.FuelStockOf(home) < fuelTotal)
                {
                    header = ColoredText.Colorize(header, ColorLibrary.RedReadable);
                }
                Widgets.Label(new Rect(headerRect.x + 4f, headerRect.y, headerRect.width - 4f, headerRect.height), header);
                Text.Anchor = TextAnchor.UpperLeft;
                Widgets.DrawLineHorizontal(headerRect.x, headerRect.yMax - 2f, headerRect.width);
                y += GroupHeaderHeight;

                foreach (Pawn pawn in kv.Value)
                {
                    DoPawnRow(new Rect(0f, y, viewRect.width, RowHeight), pawn, home);
                    y += RowHeight;
                }
            }

            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        private void DoPawnRow(Rect rect, Pawn pawn, WorldObject home)
        {
            bool onMap = BatchOps.CanReturnNow(pawn);

            // 姓名（肖像省略，保持窗口轻量）
            Rect nameRect = new Rect(rect.x + 20f, rect.y, 150f, rect.height);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(nameRect, pawn.LabelShortCap);

            // 现居地
            Rect whereRect = new Rect(nameRect.xMax + 4f, rect.y, 170f, rect.height);
            GUI.color = Color.gray;
            string where = onMap
                ? (pawn.Map.Parent?.LabelCap ?? "-")
                : "OPR.Garrison.OffMap".Translate();
            Widgets.Label(whereRect, where);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;

            float btnX = rect.xMax - MiniButtonWidth;
            // 转正
            Rect keepRect = new Rect(btnX, rect.y + 4f, MiniButtonWidth, rect.height - 8f);
            if (Widgets.ButtonText(keepRect, "OPR.Garrison.Keep".Translate()))
            {
                BatchOps.KeepAsResident(pawn);
            }
            btnX -= MiniButtonWidth + 6f;

            // 送回
            Rect sendRect = new Rect(btnX, rect.y + 4f, MiniButtonWidth, rect.height - 8f);
            GUI.enabled = onMap;
            if (Widgets.ButtonText(sendRect, "OPR.Garrison.SendBack".Translate()))
            {
                string error = BatchOps.TryReturnOne(pawn, home);
                if (error != null)
                {
                    Messages.Message(error, MessageTypeDefOf.RejectInput, false);
                }
            }
            GUI.enabled = true;
        }

        private void DoFooter(Rect rect, Dictionary<WorldObject, List<Pawn>> groups)
        {
            bool anyReturnable = groups.Values.SelectMany(g => g).Any(BatchOps.CanReturnNow);

            Rect sendAllRect = new Rect(rect.x, rect.y + 8f, 140f, 34f);
            GUI.enabled = anyReturnable;
            if (Widgets.ButtonText(sendAllRect, "OPR.Garrison.SendAll".Translate()))
            {
                int total = 0;
                foreach (KeyValuePair<WorldObject, List<Pawn>> kv in groups)
                {
                    total += kv.Value.Where(BatchOps.CanReturnNow)
                        .Sum(p => Mathf.Max(0, BatchOps.GarrisonReturnFuel(p, kv.Key)));
                }
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "OPR.Garrison.SendAllConfirm".Translate(total),
                    BatchOps.ReturnAllGarrisoned,
                    true));
            }
            GUI.enabled = true;

            Rect closeRect = new Rect(rect.xMax - 100f, rect.y + 8f, 100f, 34f);
            if (Widgets.ButtonText(closeRect, "Close".Translate()))
            {
                Close();
            }
        }
    }
}
