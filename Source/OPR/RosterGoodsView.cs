using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 名册窗口的"物资"模式：按据点分组列出全部储存物品（只读总览）。
    /// 点击据点名跳转到世界地图定位；检测到 Delivery On Demand 时
    /// 提供"取货"按钮直达该模组的发货对话框。
    /// 物品按 ThingDef 归组、堆数求和（不同品质/耐久的同类物品合并显示）。
    /// </summary>
    public static class RosterGoodsView
    {
        private const float RowHeight = 28f;
        private const float HeaderHeight = 32f;
        private const float GroupGap = 8f;

        private static Vector2 scrollPos;

        /// <summary>按据点名筛选；空集合表示显示全部据点。</summary>
        public static readonly HashSet<string> SelectedOutposts = new HashSet<string>();

        /// <summary>物资面板的“所在地”菜单：全部据点 + 逐个据点勾选。</summary>
        public static List<FloatMenuOption> BuildLocationMenu()
        {
            var options = new List<FloatMenuOption>();

            options.Add(new FloatMenuOption("OPR.Filter.All".Translate().ToString(),
                delegate { SelectedOutposts.Clear(); },
                SelectedOutposts.Count == 0 ? OPRTextures.Check : null, Color.white));

            foreach (string name in VOEBridge.AllOutposts()
                .Select(VOEBridge.OutpostName)
                .Distinct()
                .OrderBy(n => n, StringComparer.CurrentCulture))
            {
                string captured = name;
                bool on = SelectedOutposts.Contains(captured);
                options.Add(new FloatMenuOption(name, delegate
                {
                    if (!SelectedOutposts.Remove(captured)) SelectedOutposts.Add(captured);
                }, on ? OPRTextures.Check : null, Color.white));
            }

            return options;
        }

        private class OutpostGoods
        {
            public WorldObject outpost;
            public string name;
            public List<KeyValuePair<ThingDef, int>> items = new List<KeyValuePair<ThingDef, int>>();
            public int totalCount;
        }

        public static void DoContents(Rect rect)
        {
            List<OutpostGoods> data = Collect();
            Text.Font = GameFont.Small;

            if (data.Count == 0)
            {
                Widgets.Label(rect, "OPR.Goods.None".Translate());
                return;
            }

            float contentHeight = 0f;
            foreach (OutpostGoods g in data)
            {
                contentHeight += HeaderHeight + (g.items.Count == 0 ? RowHeight : g.items.Count * RowHeight) + GroupGap;
            }

            Rect viewRect = new Rect(0f, 0f, rect.width - 16f, contentHeight);
            Widgets.BeginScrollView(rect, ref scrollPos, viewRect);
            float y = 0f;
            foreach (OutpostGoods g in data)
            {
                y = DrawGroup(g, viewRect.width, y);
            }
            Widgets.EndScrollView();
        }

        private static List<OutpostGoods> Collect()
        {
            var list = new List<OutpostGoods>();
            foreach (WorldObject op in VOEBridge.AllOutposts().OrderBy(VOEBridge.OutpostName))
            {
                string outpostName = VOEBridge.OutpostName(op);
                if (SelectedOutposts.Count > 0 && !SelectedOutposts.Contains(outpostName)) continue;

                var g = new OutpostGoods { outpost = op, name = outpostName };
                var counts = new Dictionary<ThingDef, int>();
                foreach (Thing t in VOEBridge.ThingsOf(op))
                {
                    if (t is Pawn) continue;
                    counts.TryGetValue(t.def, out int c);
                    counts[t.def] = c + t.stackCount;
                }
                g.items = counts
                    .OrderBy(kv => kv.Key.label)
                    .Select(kv => new KeyValuePair<ThingDef, int>(kv.Key, kv.Value))
                    .ToList();
                g.totalCount = g.items.Sum(kv => kv.Value);
                list.Add(g);
            }
            return list;
        }

        private static float DrawGroup(OutpostGoods g, float width, float y)
        {
            // 组头：据点名（点击跳世界图） + 物资统计 + DoD 取货按钮
            Rect header = new Rect(0f, y, width, HeaderHeight);
            Widgets.DrawLightHighlight(header);

            Rect nameRect = new Rect(6f, y, width - 440f, HeaderHeight);
            GenUI.SetLabelAlign(TextAnchor.MiddleLeft);
            Widgets.Label(nameRect, g.name);
            GenUI.ResetLabelAlign();
            TooltipHandler.TipRegion(nameRect, "OPR.Goods.JumpTip".Translate());
            if (Widgets.ButtonInvisible(nameRect))
            {
                JumpTo(g.outpost);
            }

            Rect countRect = new Rect(width - 420f, y, 166f, HeaderHeight);
            GenUI.SetLabelAlign(TextAnchor.MiddleRight);
            Widgets.Label(countRect, "OPR.Goods.Summary".Translate(g.items.Count, g.totalCount));
            GenUI.ResetLabelAlign();

            Rect armoryRect = new Rect(width - 246f, y + 3f, 112f, HeaderHeight - 6f);
            TooltipHandler.TipRegion(armoryRect, "OPR.Armory.ButtonTip".Translate());
            if (Widgets.ButtonText(armoryRect, "OPR.Armory.Button".Translate()))
            {
                Find.WindowStack.Add(new Dialog_Armory(g.outpost, null));
            }

            if (DoDBridge.IsAvailable)
            {
                Rect fetchRect = new Rect(width - 126f, y + 3f, 120f, HeaderHeight - 6f);
                TooltipHandler.TipRegion(fetchRect, "OPR.Goods.FetchTip".Translate());
                if (Widgets.ButtonText(fetchRect, "OPR.Goods.Fetch".Translate()))
                {
                    DoDBridge.OpenFetchDialog(g.outpost);
                }
            }
            y += HeaderHeight;

            if (g.items.Count == 0)
            {
                GUI.color = Color.gray;
                GenUI.SetLabelAlign(TextAnchor.MiddleLeft);
                Widgets.Label(new Rect(28f, y, width - 30f, RowHeight), "OPR.Goods.Empty".Translate());
                GenUI.ResetLabelAlign();
                GUI.color = Color.white;
                return y + RowHeight + GroupGap;
            }

            foreach (KeyValuePair<ThingDef, int> kv in g.items)
            {
                Rect iconRect = new Rect(24f, y + 2f, 24f, 24f);
                Widgets.ThingIcon(iconRect, kv.Key);

                Rect labelRect = new Rect(56f, y, width - 240f, RowHeight);
                GenUI.SetLabelAlign(TextAnchor.MiddleLeft);
                Widgets.Label(labelRect, kv.Key.LabelCap);
                GenUI.ResetLabelAlign();

                Rect numRect = new Rect(width - 160f, y, 140f, RowHeight);
                GenUI.SetLabelAlign(TextAnchor.MiddleRight);
                Widgets.Label(numRect, kv.Value.ToString());
                GenUI.ResetLabelAlign();

                y += RowHeight;
            }
            return y + GroupGap;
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
