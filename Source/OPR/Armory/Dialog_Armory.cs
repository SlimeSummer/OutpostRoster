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
    /// 据点军械库：左侧据点库存（武器/穿着/携带/全部），中间人员列表，
    /// 右侧「层 × 部位」穿戴矩阵 + 携带区 + 副武器入口。
    /// 所有装备操作都在“人员未生成”的前提下完成，旧装备回库存而不是丢到地图。
    /// </summary>
    public class Dialog_Armory : Window
    {
        private const float TitleH = 34f;
        private const float BottomH = 88f;
        private const float RowH = 26f;
        private const float CellH = 30f;
        private const float LeftW = 286f;
        private const float MidW = 124f;
        private const float Gap = 8f;
        private const float GroupLabelW = 60f;
        private const float PawnRowH = 30f;

        /// <summary>null 表示“全部据点”模式：人员跨据点汇总，装备操作按每个人自己的据点取库存。</summary>
        private WorldObject outpost;
        private readonly List<Pawn> pawns = new List<Pawn>();
        private readonly Dictionary<ThingDef, int> stockCount = new Dictionary<ThingDef, int>();
        private readonly Dictionary<ThingDef, Thing> stockSample = new Dictionary<ThingDef, Thing>();
        private readonly HashSet<int> multi = new HashSet<int>();

        private Pawn current;
        private int tab;
        private int sortMode;   // 0 名称 1 价值 2 重量
        private string search = "";
        private ThingDef pending;

        private Vector2 invScroll;
        private Vector2 pawnScroll;
        private Vector2 carryScroll;
        private Vector2 wearScroll;

        public override Vector2 InitialSize
        {
            get { return new Vector2(1020f, 680f); }
        }

        public Dialog_Armory(WorldObject outpost, Pawn focus)
        {
            // 只允许针对单个据点操作：没有指定就取第一个据点
            if (outpost == null)
            {
                foreach (WorldObject op in VOEBridge.AllOutposts())
                {
                    outpost = op;
                    break;
                }
            }

            this.outpost = outpost;
            current = focus;

            doCloseX = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            forcePause = true;
            onlyOneOfTypeAllowed = true;

            Rebuild();
        }

        // ==================== 数据 ====================

        /// <summary>某个人员实际归属的据点；单人模式下回退到当前据点。</summary>
        private WorldObject OutpostOf(Pawn pawn)
        {
            if (pawn != null)
            {
                WorldObject own = RosterPawns.OutpostOf(pawn);
                if (own != null) return own;
            }
            return outpost;
        }

        /// <summary>当前库存面板对应的据点：跟随选中人员；全部据点模式下没有选中人时为空。</summary>
        private WorldObject StockOutpost
        {
            get { return current != null ? OutpostOf(current) : outpost; }
        }

        private void Rebuild()
        {
            pawns.Clear();

            if (outpost != null)
            {
                AddPawnsOf(outpost);
            }
            else
            {
                foreach (WorldObject op in VOEBridge.AllOutposts())
                {
                    AddPawnsOf(op);
                }
            }

            pawns.Sort(delegate (Pawn a, Pawn b)
            {
                return string.Compare(a.LabelShortCap.ToString(), b.LabelShortCap.ToString(),
                    StringComparison.CurrentCulture);
            });

            if (current == null || !pawns.Contains(current))
            {
                current = pawns.Count > 0 ? pawns[0] : null;
            }

            RebuildStock();
        }

        private void AddPawnsOf(WorldObject op)
        {
            foreach (Pawn pawn in VOEBridge.AllPawnsOf(op))
            {
                if (pawn == null || pawn.Dead || pawn.Destroyed) continue;
                if (pawn.RaceProps == null || !pawn.RaceProps.Humanlike) continue;
                if (pawns.Contains(pawn)) continue;
                pawns.Add(pawn);
            }
        }

        private void RebuildStock()
        {
            stockCount.Clear();
            stockSample.Clear();

            WorldObject stock = StockOutpost;
            if (stock == null) return;

            foreach (Thing thing in VOEBridge.ThingsOf(stock))
            {
                if (thing == null || thing.Destroyed || thing is Pawn) continue;
                if (thing.def == null) continue;

                int count;
                stockCount.TryGetValue(thing.def, out count);
                stockCount[thing.def] = count + Mathf.Max(1, thing.stackCount);
                if (!stockSample.ContainsKey(thing.def)) stockSample[thing.def] = thing;
            }
        }

        private void RefreshAll()
        {
            RebuildStock();
            RosterPawns.SetDirty();
            MainTabWindow_Roster.Current?.ForceDataRefresh();

            // 换装后让头像缓存重画，否则预览图还穿着旧衣服
            try
            {
                if (current != null) PortraitsCache.SetDirty(current);
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[OPR] 刷新头像缓存失败：" + ex.Message, 823712);
            }
        }

        /// <summary>人物预览图（含当前穿戴）。生成失败时返回 null，界面退回占位符。</summary>
        private static RenderTexture GetPortrait(Pawn pawn)
        {
            if (pawn == null) return null;
            try
            {
                // 1.7 的 PortraitsCache 返回 RenderTexture（1.6 及以前是 Texture2D）
                return PortraitsCache.Get(pawn, new Vector2(80f, 80f), Rot4.South);
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[OPR] 生成人物头像失败：" + ex.Message, 823711);
                return null;
            }
        }

        private List<Pawn> Targets()
        {
            var list = new List<Pawn>();
            if (multi.Count > 0)
            {
                foreach (Pawn pawn in pawns)
                {
                    if (multi.Contains(pawn.thingIDNumber)) list.Add(pawn);
                }
            }
            if (list.Count == 0 && current != null) list.Add(current);
            return list;
        }

        // ==================== 主绘制 ====================

        public override void DoWindowContents(Rect inRect)
        {
            if (outpost == null)
            {
                Widgets.Label(new Rect(0f, 0f, inRect.width, 30f),
                    "OPR.Armory.NoOutpost".Translate().ToString());
                return;
            }

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width - 190f, TitleH),
                "OPR.Armory.Title".Translate().ToString() + " · " + VOEBridge.OutpostName(outpost));
            Text.Font = GameFont.Small;

            if (Widgets.ButtonText(new Rect(inRect.width - 176f, 5f, 140f, 26f),
                "OPR.Armory.SwitchOutpost".Translate().ToString()))
            {
                OpenOutpostMenu();
            }

            DoInfoStrip(new Rect(0f, TitleH, inRect.width, 26f));

            float bodyTop = TitleH + 28f;
            Rect body = new Rect(0f, bodyTop, inRect.width, inRect.height - bodyTop - BottomH);
            Rect left = new Rect(0f, body.y, LeftW, body.height);
            Rect mid = new Rect(left.xMax + Gap, body.y, MidW, body.height);
            Rect right = new Rect(mid.xMax + Gap, body.y,
                body.width - LeftW - MidW - Gap * 2f, body.height);

            DoInventory(left);
            DoPawnList(mid);
            DoWear(right);

            DoBottom(new Rect(0f, body.yMax, inRect.width, BottomH));
        }

        // ---------- 据点切换 ----------

        private void OpenOutpostMenu()
        {
            var options = new List<FloatMenuOption>();

            foreach (WorldObject op in VOEBridge.AllOutposts().OrderBy(VOEBridge.OutpostName))
            {
                WorldObject captured = op;
                options.Add(new FloatMenuOption(VOEBridge.OutpostName(op),
                    delegate { SwitchOutpost(captured); },
                    outpost == captured ? OPRTextures.Check : null, Color.white));
            }

            if (options.Count == 0)
            {
                options.Add(new FloatMenuOption("OPR.Armory.NoOutpost".Translate().ToString(), null));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void SwitchOutpost(WorldObject target)
        {
            if (target == null) return;
            if (outpost == target) return;

            outpost = target;
            current = null;
            pending = null;
            multi.Clear();
            invScroll = Vector2.zero;
            pawnScroll = Vector2.zero;
            carryScroll = Vector2.zero;
            wearScroll = Vector2.zero;

            Rebuild();
        }

        // ---------- 顶部：选中人员摘要 ----------

        private void DoInfoStrip(Rect rect)
        {
            if (current == null) return;

            Text.Font = GameFont.Small;
            float x = rect.x;
            Widgets.Label(new Rect(x, rect.y, 116f, rect.height), current.LabelShortCap);
            x += 120f;

            Rect infoRect = new Rect(x, rect.y + 5f, 16f, 16f);
            if (Widgets.ButtonImage(infoRect, TexButton.Info))
            {
                Find.WindowStack.Add(new Dialog_InfoCard(current));
            }
            TooltipHandler.TipRegion(infoRect, "OPR.Armory.Detail".Translate());
            x += 22f;

            string[] skills = { "Shooting", "Melee", "Medicine" };
            for (int i = 0; i < skills.Length; i++)
            {
                SkillDef def = DefDatabase<SkillDef>.GetNamedSilentFail(skills[i]);
                if (def == null) continue;
                int level = ArmoryUtil.SkillLevel(current, skills[i]);
                if (level < 0) continue;

                float textOffset = 0f;
                SkillRecord record = current.skills != null ? current.skills.GetSkill(def) : null;
                Texture2D passion = record != null ? PassionTexture(record.passion) : null;
                if (passion != null)
                {
                    GUI.DrawTexture(new Rect(x, rect.y + 6f, 14f, 14f), passion);
                    textOffset = 16f;
                }

                Widgets.Label(new Rect(x + textOffset, rect.y, 84f, rect.height),
                    def.LabelCap.ToString() + " " + level);
                x += 100f;
            }

            // 负重条
            float used = ArmoryUtil.InventoryMass(current);
            float cap = ArmoryUtil.Capacity(current);
            float barWidth = 110f;
            Rect bar = new Rect(rect.xMax - barWidth - 92f, rect.y + 8f, barWidth, 10f);
            Widgets.DrawBoxSolid(bar, new Color(0f, 0f, 0f, 0.45f));

            float frac = cap > 0f ? Mathf.Clamp01(used / cap) : 0f;
            if (frac > 0f)
            {
                Widgets.DrawBoxSolid(new Rect(bar.x, bar.y, bar.width * frac, bar.height),
                    frac > 0.85f ? new Color(1f, 0.5f, 0.45f) : new Color(0.55f, 0.85f, 1f));
            }
            Widgets.DrawBox(bar, 1);

            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(bar.xMax + 6f, rect.y, 90f, rect.height),
                used.ToString("0.0") + " / " + cap.ToString("0.0"));
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private static Texture2D passionMinor;
        private static Texture2D passionMajor;
        private static bool passionLoaded;

        /// <summary>技能热情图标：无/小火/大火。</summary>
        private static Texture2D PassionTexture(Passion passion)
        {
            if (!passionLoaded)
            {
                passionLoaded = true;
                passionMinor = ContentFinder<Texture2D>.Get("UI/Icons/PassionMinor", false);
                passionMajor = ContentFinder<Texture2D>.Get("UI/Icons/PassionMajor", false);
            }

            if (passion == Passion.Major) return passionMajor;
            if (passion == Passion.Minor) return passionMinor;
            return null;
        }

        // ---------- 左：库存 ----------

        private void DoInventory(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, new Color(0f, 0f, 0f, 0.22f));
            Widgets.DrawBox(rect, 1);

            string[] tabs =
            {
                "OPR.Armory.Tab.Weapon", "OPR.Armory.Tab.Apparel",
                "OPR.Armory.Tab.Carry", "OPR.Armory.Tab.All"
            };

            float tabW = (rect.width - 12f) / 4f;
            for (int i = 0; i < tabs.Length; i++)
            {
                Rect tabRect = new Rect(rect.x + i * (tabW + 4f), rect.y, tabW, 26f);
                if (i == tab) Widgets.DrawHighlightSelected(tabRect);
                if (Widgets.ButtonText(tabRect, tabs[i].Translate().ToString()))
                {
                    tab = i;
                    invScroll = Vector2.zero;
                }
            }

            const float sortW = 84f;
            Rect searchRect = new Rect(rect.x, rect.y + 30f, rect.width - sortW - 4f, 26f);
            search = Widgets.TextField(searchRect, search ?? "") ?? "";

            if (search.NullOrEmpty() && !searchRect.Contains(Event.current.mousePosition))
            {
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                Widgets.Label(new Rect(searchRect.x + 6f, searchRect.y, searchRect.width - 8f, searchRect.height),
                    "OPR.Armory.Search".Translate().ToString());
                GUI.color = Color.white;
            }

            Rect sortRect = new Rect(searchRect.xMax + 4f, searchRect.y, sortW, 26f);
            if (Widgets.ButtonText(sortRect, SortLabel()))
            {
                sortMode = (sortMode + 1) % 3;
            }

            Rect listRect = new Rect(rect.x, searchRect.yMax + 4f, rect.width, rect.height - 64f);

            IEnumerable<ThingDef> filtered = stockCount.Keys.Where(PassesFilter);
            switch (sortMode)
            {
                case 1:
                    filtered = filtered.OrderByDescending(SampleValue);
                    break;
                case 2:
                    filtered = filtered.OrderByDescending(SampleMass);
                    break;
                default:
                    filtered = filtered.OrderBy(d => d.LabelCap.ToString(), StringComparer.CurrentCulture);
                    break;
            }
            List<ThingDef> defs = filtered.ToList();

            if (defs.Count == 0)
            {
                GUI.color = Color.gray;
                Widgets.Label(listRect, "OPR.Armory.Empty".Translate().ToString());
                GUI.color = Color.white;
                return;
            }

            Rect view = new Rect(0f, 0f, listRect.width - 16f, defs.Count * RowH);
            Widgets.BeginScrollView(listRect, ref invScroll, view);

            float y = 0f;
            foreach (ThingDef def in defs)
            {
                DrawStockRow(new Rect(0f, y, view.width, RowH), def);
                y += RowH;
            }

            Widgets.EndScrollView();
        }

        private bool PassesFilter(ThingDef def)
        {
            if (def == null) return false;

            bool belt = ArmoryUtil.IsBeltLayer(def);
            switch (tab)
            {
                case 0:
                    if (!def.IsWeapon) return false;
                    break;
                case 1:
                    if (!def.IsApparel || belt) return false;
                    break;
                case 2:
                    if (def.IsWeapon) return false;
                    if (def.IsApparel && !belt) return false;
                    break;
            }

            if (!search.NullOrEmpty()
                && def.LabelCap.ToString().IndexOf(search, StringComparison.CurrentCultureIgnoreCase) < 0)
            {
                return false;
            }
            return true;
        }

        private string SortLabel()
        {
            string key = sortMode == 1
                ? "OPR.Armory.Sort.Value"
                : sortMode == 2 ? "OPR.Armory.Sort.Mass" : "OPR.Armory.Sort.Name";
            return "OPR.Armory.Sort".Translate().ToString() + " " + key.Translate().ToString();
        }

        private float SampleValue(ThingDef def)
        {
            Thing sample;
            return stockSample.TryGetValue(def, out sample) && sample != null ? sample.MarketValue : 0f;
        }

        private float SampleMass(ThingDef def)
        {
            Thing sample;
            return stockSample.TryGetValue(def, out sample) && sample != null
                ? sample.GetStatValue(StatDefOf.Mass)
                : 0f;
        }

        private void DrawStockRow(Rect rect, ThingDef def)
        {
            if (pending == def) Widgets.DrawHighlightSelected(rect);
            else Widgets.DrawHighlightIfMouseover(rect);

            Widgets.ThingIcon(new Rect(rect.x + 2f, rect.y + 1f, 24f, 24f), def);
            Widgets.Label(new Rect(rect.x + 30f, rect.y, rect.width - 110f, rect.height), def.LabelCap);

            Thing sample;
            if (stockSample.TryGetValue(def, out sample) && sample != null)
            {
                string stars = ArmoryUtil.QualityStars(sample);
                if (!stars.NullOrEmpty())
                {
                    Text.Anchor = TextAnchor.MiddleRight;
                    GUI.color = new Color(1f, 0.85f, 0.4f);
                    Widgets.Label(new Rect(rect.xMax - 78f, rect.y, 34f, rect.height), stars);
                    GUI.color = Color.white;
                    Text.Anchor = TextAnchor.UpperLeft;
                }
            }

            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(new Rect(rect.xMax - 44f, rect.y, 40f, rect.height),
                "x" + stockCount[def]);
            Text.Anchor = TextAnchor.UpperLeft;

            if (Widgets.ButtonInvisible(rect))
            {
                pending = def;
                if (Event.current.clickCount >= 2)
                {
                    ApplyPending();
                }
            }
        }

        // ---------- 中：人员 ----------

        private void DoPawnList(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, new Color(0f, 0f, 0f, 0.22f));
            Widgets.DrawBox(rect, 1);

            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 18f),
                "OPR.Armory.Roster".Translate().ToString() + " (" + pawns.Count + ")");
            Text.Font = GameFont.Small;

            Rect listRect = new Rect(rect.x, rect.y + 20f, rect.width, rect.height - 20f);
            if (pawns.Count == 0)
            {
                GUI.color = Color.gray;
                Widgets.Label(listRect, "OPR.Armory.NoPawn".Translate().ToString());
                GUI.color = Color.white;
                return;
            }

            Rect view = new Rect(0f, 0f, listRect.width - 16f, pawns.Count * PawnRowH);
            Widgets.BeginScrollView(listRect, ref pawnScroll, view);

            float y = 0f;
            foreach (Pawn pawn in pawns)
            {
                Rect row = new Rect(0f, y, view.width, PawnRowH);

                if (pawn == current) Widgets.DrawHighlightSelected(row);
                else Widgets.DrawHighlightIfMouseover(row);

                if (multi.Contains(pawn.thingIDNumber))
                {
                    Widgets.DrawBoxSolid(new Rect(row.x, row.y, 3f, row.height),
                        new Color(0.45f, 0.9f, 0.5f));
                }

                Widgets.Label(new Rect(row.x + 6f, row.y, row.width - 10f, row.height), pawn.LabelShortCap);

                if (Widgets.ButtonInvisible(row))
                {
                    if (current != pawn)
                    {
                        current = pawn;
                        pending = null;
                        // 全部据点模式下库存跟随选中人员
                        RebuildStock();
                    }

                    if (Event.current.control)
                    {
                        if (!multi.Add(pawn.thingIDNumber)) multi.Remove(pawn.thingIDNumber);
                    }
                }

                y += PawnRowH;
            }

            Widgets.EndScrollView();
        }

        // ---------- 右：穿戴矩阵 / 携带 / 副武器 ----------

        private void DoWear(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, new Color(0f, 0f, 0f, 0.22f));
            Widgets.DrawBox(rect, 1);

            if (current == null)
            {
                Widgets.Label(new Rect(rect.x + 6f, rect.y + 4f, rect.width - 12f, 24f),
                    "OPR.Armory.NoPawn".Translate().ToString());
                return;
            }

            rect = new Rect(rect.x + 6f, rect.y + 4f, rect.width - 12f, rect.height - 8f);
            float y = rect.y;

            // ---- 人物预览 + 主武器 ----
            const float portraitSize = 88f;
            Rect portraitRect = new Rect(rect.x, y, portraitSize, portraitSize);
            Widgets.DrawBoxSolid(portraitRect, new Color(0f, 0f, 0f, 0.35f));
            Widgets.DrawBox(portraitRect, 1);

            RenderTexture portrait = GetPortrait(current);
            if (portrait != null)
            {
                GUI.DrawTexture(new Rect(portraitRect.x + 4f, portraitRect.y + 4f,
                    portraitSize - 8f, portraitSize - 8f), portrait, ScaleMode.ScaleToFit);
            }
            else
            {
                GUI.color = new Color(1f, 1f, 1f, 0.4f);
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(portraitRect, "?");
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
            }
            TooltipHandler.TipRegion(portraitRect, current.LabelCap.ToString());

            Rect infoRect = new Rect(rect.x + portraitSize + 6f, y, rect.width - portraitSize - 6f, portraitSize);
            Widgets.Label(new Rect(infoRect.x, infoRect.y, infoRect.width, 22f), current.LabelShortCap);

            float weaponY = infoRect.y + 24f;
            DrawWeaponSlot(new Rect(infoRect.x, weaponY, infoRect.width, 30f), ref weaponY);

            y += portraitSize + 6f;

            Widgets.Label(new Rect(rect.x, y, rect.width, 18f),
                "OPR.Armory.Wear".Translate().ToString());
            y += 19f;

            List<BodyPartGroupDef> rows = ArmoryUtil.BuildRows(current, stockCount.Keys);
            List<ApparelLayerDef> layers = ArmoryUtil.SlotLayers;
            int colCount = layers.Count + 1;
            float cellW = (rect.width - 16f - GroupLabelW - 4f) / colCount;

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            for (int i = 0; i < colCount; i++)
            {
                string label = i < layers.Count
                    ? ArmoryUtil.LayerLabel(layers[i])
                    : "OPR.Armory.Layer.Other".Translate().ToString();
                Rect headerRect = new Rect(rect.x + GroupLabelW + i * cellW, y, cellW - 2f, 16f);
                Widgets.Label(headerRect, label);

                if (i < layers.Count && layers[i].defName == "Belt")
                {
                    TooltipHandler.TipRegion(headerRect, "OPR.Armory.BeltTip".Translate());
                }
            }
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            y += 17f;

            // 穿戴矩阵：空间不足时滚动，保证所有部位都能看到
            const float carryH = 104f;
            float matrixH = Mathf.Max(60f, rect.yMax - y - carryH - 4f);
            Rect viewport = new Rect(rect.x, y, rect.width, matrixH);
            Rect view = new Rect(0f, 0f, viewport.width - 16f, rows.Count * CellH);

            Widgets.BeginScrollView(viewport, ref wearScroll, view);

            float rowY = 0f;
            foreach (BodyPartGroupDef group in rows)
            {
                Rect rowRect = new Rect(0f, rowY, view.width, CellH);
                Widgets.DrawLightHighlight(new Rect(rowRect.x, rowRect.y, GroupLabelW - 2f, CellH));

                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(rowRect.x + 2f, rowRect.y, GroupLabelW - 4f, CellH), group.LabelCap);
                Text.Font = GameFont.Small;

                for (int i = 0; i < colCount; i++)
                {
                    ApparelLayerDef layer = i < layers.Count ? layers[i] : null;
                    Rect cell = new Rect(GroupLabelW + i * cellW, rowY, cellW - 2f, CellH);
                    DrawWearCell(cell, group, layer);
                }

                rowY += CellH;
            }

            Widgets.EndScrollView();

            y += matrixH + 4f;
            DoCarry(new Rect(rect.x, y, rect.width, Mathf.Max(70f, rect.yMax - y)));
        }

        /// <summary>主武器槽：显示当前主手武器，点击可换装或卸下。</summary>
        private void DrawWeaponSlot(Rect rect, ref float y)
        {
            Rect row = new Rect(rect.x, y, rect.width, 30f);
            Widgets.DrawBoxSolid(row, new Color(1f, 1f, 1f, 0.06f));
            Widgets.DrawBox(row, 1);

            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(row.x + 4f, row.y, 46f, row.height),
                "OPR.Armory.Primary".Translate().ToString());
            Text.Font = GameFont.Small;

            ThingWithComps primary = current.equipment != null ? current.equipment.Primary : null;
            if (primary != null)
            {
                Widgets.ThingIcon(new Rect(row.x + 50f, row.y + 3f, 24f, 24f), primary);
                Widgets.Label(new Rect(row.x + 78f, row.y, row.width - 86f, row.height), primary.LabelCap);
                TooltipHandler.TipRegion(row, ArmoryUtil.WeaponTooltip(primary));

                // 右键查看原版完整属性卡（含所有战斗数值）
                if (Event.current.type == EventType.MouseUp
                    && Event.current.button == 1
                    && Mouse.IsOver(row))
                {
                    Find.WindowStack.Add(new Dialog_InfoCard(primary));
                    Event.current.Use();
                }
            }
            else
            {
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                Widgets.Label(new Rect(row.x + 50f, row.y, row.width - 58f, row.height),
                    "OPR.Armory.None".Translate().ToString());
                GUI.color = Color.white;
            }

            int sidearms = SidearmsBridge.Count(current);
            if (sidearms > 0)
            {
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = new Color(1f, 0.9f, 0.55f);
                Widgets.Label(new Rect(row.xMax - 90f, row.y, 86f, row.height),
                    "OPR.Armory.SidearmCount".Translate(sidearms).ToString());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
            }

            if (Widgets.ButtonInvisible(row))
            {
                OpenWeaponMenu();
            }

            y += 34f;
        }

        private void OpenWeaponMenu()
        {
            var options = new List<FloatMenuOption>();
            var seen = new HashSet<ThingDef>();

            foreach (ThingDef def in stockCount.Keys)
            {
                if (def == null || !def.IsWeapon) continue;
                if (!seen.Add(def)) continue;

                ThingDef captured = def;
                options.Add(new FloatMenuOption(
                    "OPR.Armory.Equip".Translate().ToString() + " " + def.LabelCap.ToString(),
                    delegate
                    {
                        EquipDefFor(captured, current, true);
                        RefreshAll();
                    },
                    def.uiIcon, Color.white));
            }

            ThingWithComps primary = current.equipment != null ? current.equipment.Primary : null;
            if (primary != null)
            {
                ThingWithComps capturedPrimary = primary;
                options.Add(new FloatMenuOption(
                    "OPR.Armory.Unequip".Translate().ToString() + " " + primary.LabelCap.ToString(),
                    delegate
                    {
                        if (!ArmoryEquip.RemoveWeapon(StockOutpost, current))
                        {
                            Messages.Message("OPR.Armory.Err.PutFailed".Translate(),
                                MessageTypeDefOf.RejectInput, false);
                        }
                        RefreshAll();
                    },
                    capturedPrimary.def.uiIcon, Color.white));
            }

            if (options.Count == 0)
            {
                options.Add(new FloatMenuOption("OPR.Armory.NoWeapon".Translate().ToString(), null));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void DrawWearCell(Rect cell, BodyPartGroupDef group, ApparelLayerDef layer)
        {
            Apparel worn = null;
            if (current.apparel != null)
            {
                worn = current.apparel.WornApparel.FirstOrDefault(a => MatchCell(a, group, layer));
            }

            Widgets.DrawBoxSolid(cell, new Color(1f, 1f, 1f, 0.05f));
            Widgets.DrawBox(cell, 1);

            if (worn != null)
            {
                Widgets.ThingIcon(new Rect(cell.x + 2f, cell.y + 3f, 24f, 24f), worn);
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(cell.x + 27f, cell.y, cell.width - 29f, cell.height),
                    worn.LabelShortCap.ToString().Truncate(cell.width - 29f));
                Text.Font = GameFont.Small;
                TooltipHandler.TipRegion(cell, worn.LabelCap.ToString() + "\n" + ArmoryUtil.Preview(worn));
            }
            else
            {
                GUI.color = new Color(1f, 1f, 1f, 0.25f);
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(cell, "-");
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
            }

            if (Widgets.ButtonInvisible(cell))
            {
                // 已选中库存物品且兼容 → 直接装备；否则列出该格选项。
                // 注意：若该格穿的就是同一件，不能再走“从库存取出”，否则必然报取不出。
                bool sameAsWorn = worn != null && pending != null && worn.def == pending;
                if (pending != null && !sameAsWorn
                    && ArmoryUtil.CompatibleWithCell(current, pending, group, layer))
                {
                    EquipDefFor(pending, current, true);
                    pending = null;
                    RefreshAll();
                }
                else
                {
                    OpenCellMenu(group, layer);
                }
            }
        }

        private static bool MatchCell(Apparel apparel, BodyPartGroupDef group, ApparelLayerDef layer)
        {
            if (apparel == null || apparel.def == null || apparel.def.apparel == null) return false;
            if (!ArmoryUtil.RowCovers(group, apparel.def)) return false;
            if (layer != null) return apparel.def.apparel.layers.Contains(layer);
            return !ArmoryUtil.SlotLayers.Any(l => apparel.def.apparel.layers.Contains(l));
        }

        private void OpenCellMenu(BodyPartGroupDef group, ApparelLayerDef layer)
        {
            var options = new List<FloatMenuOption>();
            var seen = new HashSet<ThingDef>();

            foreach (ThingDef def in stockCount.Keys)
            {
                if (!ArmoryUtil.CompatibleWithCell(current, def, group, layer)) continue;
                if (!seen.Add(def)) continue;

                ThingDef captured = def;
                options.Add(new FloatMenuOption(
                    "OPR.Armory.Equip".Translate().ToString() + " " + def.LabelCap.ToString(),
                    delegate
                    {
                        EquipDefFor(captured, current, true);
                        RefreshAll();
                    },
                    def.uiIcon, Color.white));
            }

            if (current.apparel != null)
            {
                foreach (Apparel worn in current.apparel.WornApparel)
                {
                    if (!MatchCell(worn, group, layer)) continue;
                    Apparel captured = worn;
                    options.Add(new FloatMenuOption(
                        "OPR.Armory.Unequip".Translate().ToString() + " " + worn.LabelCap.ToString(),
                        delegate
                        {
                            if (!ArmoryEquip.RemoveApparel(StockOutpost, current, captured))
                            {
                                Messages.Message("OPR.Armory.Err.PutFailed".Translate(),
                                    MessageTypeDefOf.RejectInput, false);
                            }
                            RefreshAll();
                        },
                        worn.def.uiIcon, Color.white));
                }
            }

            if (options.Count == 0)
            {
                options.Add(new FloatMenuOption("OPR.Armory.NoItem".Translate().ToString(), null));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void DoCarry(Rect rect)
        {
            Widgets.DrawLineHorizontal(rect.x, rect.y, rect.width);

            float y = rect.y + 4f;
            float used = ArmoryUtil.InventoryMass(current);
            float cap = ArmoryUtil.Capacity(current);

            Widgets.Label(new Rect(rect.x, y, rect.width - 170f, 20f),
                "OPR.Armory.Carry".Translate().ToString() + "   "
                + "OPR.Armory.Weight".Translate(used.ToString("0.0"), cap.ToString("0.0")).ToString());

            if (SidearmsBridge.IsAvailable)
            {
                Rect sideRect = new Rect(rect.xMax - 166f, y - 2f, 166f, 22f);
                if (Widgets.ButtonText(sideRect, "OPR.Armory.Sidearm.Set".Translate().ToString()))
                {
                    OpenSidearmMenu();
                }
            }
            y += 24f;

            List<Thing> items = current.inventory != null
                ? current.inventory.innerContainer.ToList()
                : new List<Thing>();

            Rect listRect = new Rect(rect.x, y, rect.width, Mathf.Max(40f, rect.yMax - y));

            if (items.Count == 0)
            {
                GUI.color = Color.gray;
                Widgets.Label(listRect, "OPR.Armory.CarryEmpty".Translate().ToString());
                GUI.color = Color.white;
                return;
            }

            Rect view = new Rect(0f, 0f, listRect.width - 16f, items.Count * RowH);
            Widgets.BeginScrollView(listRect, ref carryScroll, view);

            float cy = 0f;
            foreach (Thing item in items)
            {
                Rect row = new Rect(0f, cy, view.width, RowH);
                Widgets.DrawHighlightIfMouseover(row);
                Widgets.ThingIcon(new Rect(row.x + 2f, row.y + 1f, 24f, 24f), item);
                Widgets.Label(new Rect(row.x + 30f, row.y, row.width - 90f, row.height),
                    item.LabelCap + (item.stackCount > 1 ? " x" + item.stackCount : ""));

                // 副武器不允许在背包里单独卸下，统一走“清除副武器”
                bool isSidearm = item.def != null && item.def.IsWeapon
                    && SidearmsBridge.HasMemory(current, item.def);

                if (isSidearm)
                {
                    Text.Anchor = TextAnchor.MiddleRight;
                    GUI.color = new Color(1f, 0.9f, 0.55f);
                    Widgets.Label(new Rect(row.xMax - 64f, row.y, 60f, row.height),
                        "OPR.Armory.SidearmTag".Translate().ToString());
                    GUI.color = Color.white;
                    Text.Anchor = TextAnchor.UpperLeft;
                }
                else
                {
                    // × 直接移除：只响应 × 区域的点击，单击即卸回库存，不再弹菜单
                    Rect xRect = new Rect(row.xMax - 34f, row.y, 30f, row.height);
                    Text.Anchor = TextAnchor.MiddleRight;
                    GUI.color = Mouse.IsOver(xRect) ? GenUI.MouseoverColor : Color.white;
                    Widgets.Label(xRect, "×");
                    GUI.color = Color.white;
                    Text.Anchor = TextAnchor.UpperLeft;

                    if (Widgets.ButtonInvisible(xRect, false))
                    {
                        Thing captured = item;
                        if (!ArmoryEquip.RemoveCarried(StockOutpost, current, captured))
                        {
                            Messages.Message("OPR.Armory.Err.PutFailed".Translate(),
                                MessageTypeDefOf.RejectInput, false);
                        }
                        RefreshAll();
                    }
                }

                cy += RowH;
            }

            Widgets.EndScrollView();
        }

        private void OpenSidearmMenu()
        {
            if (current == null) return;

            var options = new List<FloatMenuOption>();
            var seen = new HashSet<ThingDef>();

            foreach (ThingDef def in stockCount.Keys)
            {
                if (def == null || !def.IsWeapon) continue;
                if (!seen.Add(def)) continue;

                ThingDef captured = def;
                options.Add(new FloatMenuOption(def.LabelCap.ToString(), delegate
                {
                    Thing weapon = ArmoryUtil.FirstThing(StockOutpost, captured);
                    if (weapon == null) return;

                    string error;
                    if (!ArmoryEquip.SetSidearm(StockOutpost, current, weapon, out error)
                        && !error.NullOrEmpty())
                    {
                        Messages.Message(error, MessageTypeDefOf.RejectInput, false);
                    }
                    RefreshAll();
                }, def.uiIcon, Color.white));
            }

            if (options.Count == 0)
            {
                options.Add(new FloatMenuOption("OPR.Armory.NoWeapon".Translate().ToString(), null));
            }

            // 唯一入口：清除副武器 = 退回背包里的副武器 + 清空偏好
            if (SidearmsBridge.Count(current) > 0 || HasSidearmItem(current))
            {
                options.Add(new FloatMenuOption("OPR.Armory.Sidearm.Clear".Translate().ToString(),
                    delegate { ClearSidearmsAndReturn(); }));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        // ---------- 底部 ----------

        private void DoBottom(Rect rect)
        {
            Thing preview = pending != null ? ArmoryUtil.FirstThing(StockOutpost, pending) : null;
            string text = preview != null
                ? ArmoryUtil.CompareText(preview, ReferenceFor(pending))
                : "OPR.Armory.Hint".Translate().ToString();

            Widgets.Label(new Rect(0f, rect.y, rect.width, 22f), text);

            int targets = Targets().Count;

            GUI.enabled = pending != null;
            if (Widgets.ButtonText(new Rect(0f, rect.y + 28f, 150f, 32f),
                "OPR.Armory.Apply".Translate(targets).ToString()))
            {
                ApplyPending();
            }
            GUI.enabled = true;

            GUI.enabled = current != null;
            if (Widgets.ButtonText(new Rect(158f, rect.y + 28f, 110f, 32f),
                "OPR.Armory.Unload".Translate().ToString()))
            {
                UnloadAllToStock();
            }
            GUI.enabled = true;

            if (Widgets.ButtonText(new Rect(276f, rect.y + 28f, 90f, 32f),
                "OPR.Armory.Template".Translate().ToString()))
            {
                OpenTemplateMenu();
            }

            if (Widgets.ButtonText(new Rect(rect.width - 100f, rect.y + 28f, 100f, 32f),
                "Close".Translate().ToString()))
            {
                Close();
            }
        }

        /// <summary>背包里是否还有被记为副武器的实物。</summary>
        private static bool HasSidearmItem(Pawn pawn)
        {
            if (pawn == null || pawn.inventory == null) return false;
            foreach (Thing item in pawn.inventory.innerContainer)
            {
                if (item == null || item.def == null || !item.def.IsWeapon) continue;
                if (SidearmsBridge.HasMemory(pawn, item.def)) return true;
            }
            return false;
        }

        /// <summary>清除副武器：把背包里的副武器退回据点库存，并清空偏好。</summary>
        private void ClearSidearmsAndReturn()
        {
            if (current == null) return;

            WorldObject op = OutpostOf(current);
            int returned = 0;

            if (current.inventory != null)
            {
                foreach (Thing item in current.inventory.innerContainer.ToList())
                {
                    if (item.def == null || !item.def.IsWeapon) continue;
                    if (!SidearmsBridge.HasMemory(current, item.def)) continue;
                    if (ArmoryEquip.RemoveCarried(op, current, item)) returned++;
                }
            }

            ArmoryEquip.ClearSidearms(current);
            RefreshAll();

            Messages.Message("OPR.Armory.Sidearm.Cleared".Translate(returned),
                MessageTypeDefOf.PositiveEvent, false);
        }

        /// <summary>候选装备要替换掉的“现任装备”，用于差值对比。</summary>
        private Thing ReferenceFor(ThingDef def)
        {
            if (current == null || def == null) return null;

            if (def.IsWeapon)
            {
                return current.equipment != null ? current.equipment.Primary : null;
            }
            if (!def.IsApparel || def.apparel == null || current.apparel == null) return null;

            foreach (Apparel worn in current.apparel.WornApparel)
            {
                if (worn == null || worn.def == null || worn.def.apparel == null) continue;
                if (!worn.def.apparel.layers.Intersect(def.apparel.layers).Any()) continue;
                if (!worn.def.apparel.bodyPartGroups.Intersect(def.apparel.bodyPartGroups).Any()) continue;
                return worn;
            }
            return null;
        }

        /// <summary>把该人员身上所有东西卸回据点库存。</summary>
        private void UnloadAllToStock()
        {
            if (current == null) return;

            WorldObject op = OutpostOf(current);
            int moved = 0;
            if (current.equipment != null && current.equipment.Primary != null
                && ArmoryEquip.RemoveWeapon(op, current))
            {
                moved++;
            }

            if (current.apparel != null)
            {
                foreach (Apparel worn in current.apparel.WornApparel.ToList())
                {
                    if (ArmoryEquip.RemoveApparel(op, current, worn)) moved++;
                }
            }

            if (current.inventory != null)
            {
                foreach (Thing item in current.inventory.innerContainer.ToList())
                {
                    if (ArmoryEquip.RemoveCarried(op, current, item)) moved++;
                }
            }

            RefreshAll();
            Messages.Message("OPR.Armory.UnloadDone".Translate(moved),
                MessageTypeDefOf.PositiveEvent, false);
        }

        private void ApplyPending()
        {
            if (pending == null) return;

            List<Pawn> targets = Targets();
            int ok = 0;
            int fail = 0;
            foreach (Pawn pawn in targets)
            {
                if (EquipDefFor(pending, pawn, targets.Count == 1)) ok++;
                else fail++;
            }

            pending = null;
            RefreshAll();

            if (targets.Count > 1)
            {
                Messages.Message("OPR.Armory.Done".Translate(ok, fail), MessageTypeDefOf.TaskCompletion, false);
            }
        }

        private bool EquipDefFor(ThingDef def, Pawn target, bool verbose)
        {
            if (def == null || target == null) return false;

            WorldObject op = OutpostOf(target);
            Thing thing = ArmoryUtil.FirstThing(op, def);
            if (thing == null)
            {
                if (verbose) Messages.Message("OPR.Armory.Err.TakeFailed".Translate(),
                    MessageTypeDefOf.RejectInput, false);
                return false;
            }

            string error;
            bool ok;

            if (def.IsWeapon)
            {
                ThingWithComps weapon = thing as ThingWithComps;
                if (weapon == null)
                {
                    if (verbose) Messages.Message("OPR.Armory.Err.NoWeapon".Translate(),
                        MessageTypeDefOf.RejectInput, false);
                    return false;
                }
                ok = ArmoryEquip.EquipWeapon(op, target, weapon, out error);
            }
            else if (def.IsApparel)
            {
                Apparel apparel = thing as Apparel;
                if (apparel == null)
                {
                    if (verbose) Messages.Message("OPR.Armory.Err.NotApparel".Translate(),
                        MessageTypeDefOf.RejectInput, false);
                    return false;
                }
                ok = ArmoryEquip.EquipApparel(op, target, apparel, out error);
            }
            else
            {
                ok = ArmoryEquip.EquipCarried(op, target, thing, out error);
            }

            if (!ok && verbose && !error.NullOrEmpty())
            {
                Messages.Message(error, MessageTypeDefOf.RejectInput, false);
            }
            return ok;
        }

        private void OpenTemplateMenu()
        {
            var options = new List<FloatMenuOption>();

            options.Add(new FloatMenuOption("OPR.Armory.Template.Save".Translate().ToString(), delegate
            {
                if (current == null)
                {
                    Messages.Message("OPR.Armory.NoPawn".Translate(), MessageTypeDefOf.RejectInput, false);
                    return;
                }

                Find.WindowStack.Add(new Dialog_InputName("OPR.Preset.NameTitle".Translate(),
                    delegate (string name)
                    {
                        OPRMod.Settings.StoreLoadout(name, ArmoryTemplates.Capture(current));
                        Messages.Message("OPR.Armory.Template.Saved".Translate(name),
                            MessageTypeDefOf.PositiveEvent, false);
                    }));
            }));

            foreach (string entry in OPRMod.Settings.loadoutTemplates.ToList())
            {
                string name;
                string body;
                if (!ArmoryTemplates.TryParse(entry, out name, out body)) continue;

                string capturedName = name;
                string capturedBody = body;

                options.Add(new FloatMenuOption(
                    "OPR.Armory.Template.Apply".Translate(capturedName).ToString(),
                    delegate { ApplyTemplate(capturedBody); }));

                options.Add(new FloatMenuOption(
                    "OPR.Armory.Template.Delete".Translate(capturedName).ToString(),
                    delegate
                    {
                        OPRMod.Settings.DeleteLoadout(capturedName);
                    }));
            }

            if (options.Count == 1)
            {
                options.Add(new FloatMenuOption("OPR.Armory.Template.None".Translate().ToString(), null));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void ApplyTemplate(string body)
        {
            List<Pawn> targets = Targets();
            int ok = 0;
            int fail = 0;

            foreach (Pawn pawn in targets)
            {
                int oneOk;
                int oneFail;
                ArmoryTemplates.Apply(OutpostOf(pawn), pawn, body, out oneOk, out oneFail);
                ok += oneOk;
                fail += oneFail;
            }

            RefreshAll();
            Messages.Message("OPR.Armory.Done".Translate(ok, fail),
                MessageTypeDefOf.TaskCompletion, false);
        }
    }
}
