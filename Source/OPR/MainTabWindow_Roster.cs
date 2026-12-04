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
    /// 底部主栏按钮打开的名册窗口，基于原版 MainTabWindow_PawnTable。
    /// 顶部工具栏：视图切换 / 技能列开关 / 信息列开关 / 预设 / 所在地过滤 /
    /// 转移人员 / 空投舱 / 临时派遣复选框 / 临时人员管理。数据每 120 tick 自动重建，无需手动刷新。
    /// </summary>
    public class MainTabWindow_Roster : MainTabWindow_PawnTable
    {
        private const float ButtonWidth = 110f;
        private const float ButtonHeight = 35f;
        private const float ButtonGap = 4f;

        private int lastSeenVersion = -1;

        /// <summary>false = 人员名册模式；true = 物资总览模式。</summary>
        private bool goodsMode;

        /// <summary>当前打开的名册窗口实例（供列开关回调刷新表格）。</summary>
        public static MainTabWindow_Roster Current;

        private PawnTableDef tableDef;

        protected override PawnTableDef PawnTableDef
        {
            get
            {
                if (tableDef == null)
                {
                    tableDef = DefDatabase<PawnTableDef>.GetNamed("OPR_RosterTable");
                }
                return tableDef;
            }
        }

        protected override IEnumerable<Pawn> Pawns
        {
            get
            {
                foreach (Pawn pawn in RosterPawns.All)
                {
                    if (RosterFilter.Passes(pawn))
                    {
                        yield return pawn;
                    }
                }
            }
        }

        protected override float ExtraTopSpace
        {
            get { return 118f; }
        }

        /// <summary>
        /// 直接限制主栏窗口外框的大小（设置页滑条限高；宽度钳制到列宽总和附近，避免表格留白）。
        /// 仅靠表格的 SetMinMaxSize 不足以缩小窗口外框，必须在窗口层重写。
        /// </summary>
        public override Vector2 RequestedTabSize
        {
            get
            {
                Vector2 size = base.RequestedTabSize;
                float maxHeight = UI.screenHeight * OPR_Settings.maxHeightRatio;
                float maxWidth = PawnTableDef.minWidth + 40f;
                return new Vector2(Mathf.Min(size.x, maxWidth), Mathf.Min(size.y, maxHeight));
            }
        }

        public override void PostOpen()
        {
            base.PostOpen();
            Current = this;
            RosterPawns.SetDirty();
            lastSeenVersion = -1;
            RosterColumns.ApplyToDef();
            SetDirty();
            Find.World.renderer.wantedMode = WorldRenderMode.None;
        }

        public override void PostClose()
        {
            base.PostClose();
            if (Current == this) Current = null;
        }

        public void RefreshTable()
        {
            RosterColumns.ApplyToDef();
            SetDirty();
            Notify_ResolutionChanged();
        }

        /// <summary>批量操作后强制重新拉取名册数据。</summary>
        public void ForceDataRefresh()
        {
            lastSeenVersion = -1;
        }

        public override void DoWindowContents(Rect rect)
        {
            Text.Font = GameFont.Small;

            DoToolbarRow1(rect);

            // 物资总览模式：不渲染人员表格
            if (goodsMode)
            {
                RosterGoodsView.DoContents(new Rect(0f, 44f, rect.width, rect.height - 48f));
                return;
            }

            DoGroupBar(rect);
            DoInfoRow(rect);

            // 数据源在后台周期重建；版本变化时通知表格重新拉取名单
            RosterPawns.EnsureFresh();
            if (lastSeenVersion != RosterPawns.Version)
            {
                lastSeenVersion = RosterPawns.Version;
                SetDirty();
            }

            base.DoWindowContents(rect);
        }

        // ---------- 第一行：工具栏按钮 ----------

        private void DoToolbarRow1(Rect rect)
        {
            float x = 0f;

            // 人员 / 物资 模式切换（激活项着色加下划线）——始终显示
            ModeButton(new Rect(x, 0f, 52f, ButtonHeight), "OPR.Mode.Pawns".Translate(), false);
            ModeButton(new Rect(x + 56f, 0f, 52f, ButtonHeight), "OPR.Mode.Goods".Translate(), true);
            x += 116f;

            // 物资模式：只保留“所在地”筛选，隐藏人员相关的菜单与批量操作
            if (goodsMode)
            {
                string locLabel = "OPR.Menu.Location".Translate().ToString();
                if (RosterGoodsView.SelectedOutposts.Count > 0)
                {
                    locLabel += " (" + RosterGoodsView.SelectedOutposts.Count + ")";
                }

                if (Widgets.ButtonText(new Rect(x, 0f, 120f, ButtonHeight), locLabel))
                {
                    Find.WindowStack.Add(new FloatMenu(RosterGoodsView.BuildLocationMenu()));
                }
                return;
            }

            // ---- 响应式布局：从左到右依次摆放，装不下的收进"更多 ▼" ----
            float availWidth = rect.width;
            const float moreWidth = 80f;

            // 每项：(label, factory, width)。factory 为 null 表示特殊按钮（复选框/批量操作）。
            int selectedCount = BatchOps.OutpostPawnCount();
            int garrisonCount = BatchOps.GarrisonCount();
            string selSuffix = " (" + selectedCount + ")";
            string garSuffix = " (" + garrisonCount + ")";

            // 构建按钮条目列表（顺序就是显示顺序）
            var entries = new List<ToolbarEntry>
            {
                new("OPR.Menu.View".Translate(), ViewMenu, ButtonWidth),
                new("OPR.Menu.Skills".Translate(), SkillsMenu, ButtonWidth),
                new("OPR.Menu.Info".Translate(), InfoMenu, ButtonWidth),
                new("OPR.Menu.Presets".Translate(), PresetsMenu, ButtonWidth),
                new("OPR.Menu.Location".Translate(), LocationMenu, ButtonWidth),
                new("OPR.Batch.Recall".Translate() + selSuffix, null, 100f, () => BatchOps.BeginRecall(), () => selectedCount > 0),
                new("OPR.Batch.Airdrop".Translate() + selSuffix, null, 100f, () => BatchOps.BeginAirdrop(), () => selectedCount > 0),
                new("OPR.Garrison.TempDispatch".Translate(), null, 96f, isCheckbox: true),
                new("OPR.Garrison.Button".Translate() + garSuffix, null, 96f,
                    () => Find.WindowStack.Add(new Dialog_GarrisonReturn()),
                    () => garrisonCount > 0),
                new("OPR.Armory.Button".Translate(), null, 86f, () => OpenArmory()),
            };

            // 计算从左到右哪些可以直接显示，哪些收进"更多"
            int cutoff = entries.Count; // 默认全部直接显示
            for (int i = 0; i < entries.Count; i++)
            {
                float needed = x; // 已用宽度（含模式切换）
                for (int j = 0; j <= i; j++)
                {
                    needed += entries[j].width + ButtonGap;
                }
                // 加上"更多"按钮自身的宽度（如果会被折叠）
                if (i < entries.Count - 1)
                    needed += moreWidth + ButtonGap;
                if (needed > availWidth)
                {
                    cutoff = i;
                    break;
                }
            }

            // 直接显示的按钮
            for (int i = 0; i < cutoff && i < entries.Count; i++)
            {
                DrawEntry(entries[i], ref x);
            }

            // 被折叠的按钮 → "更多 ▼"菜单
            if (cutoff < entries.Count)
            {
                var moreOptions = new List<FloatMenuOption>();
                for (int i = cutoff; i < entries.Count; i++)
                {
                    ToolbarEntry e = entries[i];
                    if (e.isCheckbox)
                    {
                        // 复选框在菜单里显示为切换项
                        bool on = BatchOps.TempDispatch;
                        moreOptions.Add(new FloatMenuOption(e.label,
                            Wrap(() => BatchOps.TempDispatch = !BatchOps.TempDispatch),
                            on ? OPRTextures.Check : null, Color.white));
                    }
                    else if (e.enabled != null && !e.enabled())
                    {
                        moreOptions.Add(new FloatMenuOption(e.label, null));
                    }
                    else if (e.factory != null)
                    {
                        moreOptions.Add(new FloatMenuOption(e.label, Wrap(() =>
                        {
                            List<FloatMenuOption> sub = e.factory();
                            if (sub.Count > 0)
                            {
                                LongEventHandler.ExecuteWhenFinished(delegate
                                {
                                    Find.WindowStack.Add(new FloatMenu(sub));
                                });
                            }
                        })));
                    }
                    else if (e.action != null)
                    {
                        moreOptions.Add(new FloatMenuOption(e.label, Wrap(e.action)));
                    }
                }
                Rect moreRect = new Rect(x, 0f, moreWidth, ButtonHeight);
                if (Widgets.ButtonText(moreRect, "OPR.Toolbar.More".Translate()))
                {
                    LongEventHandler.ExecuteWhenFinished(delegate
                    {
                        Find.WindowStack.Add(new FloatMenu(moreOptions));
                    });
                }
            }
        }

        // ---- 工具栏条目数据结构 ----

        private class ToolbarEntry
        {
            public string label;
            public Func<List<FloatMenuOption>> factory;
            public float width;
            public Action action;
            public Func<bool> enabled;
            public bool isCheckbox;

            public ToolbarEntry(string label, Func<List<FloatMenuOption>> factory, float width,
                Action action = null, Func<bool> enabled = null, bool isCheckbox = false)
            {
                this.label = label; this.factory = factory; this.width = width;
                this.action = action; this.enabled = enabled; this.isCheckbox = isCheckbox;
            }
        }

        private void DrawEntry(ToolbarEntry e, ref float x)
        {
            if (e.isCheckbox)
            {
                Rect tempRect = new Rect(x, 0f, e.width, ButtonHeight);
                bool temp = BatchOps.TempDispatch;
                TooltipHandler.TipRegion(tempRect, "OPR.Garrison.TempDispatchTip".Translate());
                Widgets.CheckboxLabeled(tempRect, e.label, ref temp);
                BatchOps.TempDispatch = temp;
                x += e.width + ButtonGap;
            }
            else if (e.factory != null)
            {
                DoButton(e.label, e.factory, ref x);
            }
            else
            {
                bool canDo = e.enabled == null || e.enabled();
                GUI.enabled = canDo;
                Rect btnRect = new Rect(x, 0f, e.width, ButtonHeight);
                if (Widgets.ButtonText(btnRect, e.label) && canDo)
                {
                    e.action?.Invoke();
                }
                GUI.enabled = true;
                x += e.width + ButtonGap;
            }
        }

        /// <summary>
        /// 菜单在点击时才构建，并延迟到本帧事件处理完毕后再弹出，
        /// 避免弹出菜单收到同一帧的残留鼠标事件而立即关闭。
        /// </summary>
        private void DoButton(string label, Func<List<FloatMenuOption>> factory, ref float x)
        {
            Rect buttonRect = new Rect(x, 0f, ButtonWidth, ButtonHeight);
            if (Widgets.ButtonText(buttonRect, label))
            {
                List<FloatMenuOption> options = factory();
                if (options.Count > 0)
                {
                    LongEventHandler.ExecuteWhenFinished(delegate
                    {
                        Find.WindowStack.Add(new FloatMenu(options));
                    });
                }
            }
            x += ButtonWidth + ButtonGap;
        }

        // ---------- 第二行：分组条 ----------

        private const float ChipH = 30f;
        private const float ChipGap = 5f;
        private const float GroupBarY = 38f;
        private static bool groupBarLogged;

        /// <summary>
        /// 分组条：全部 / 收藏 / 自定义分组 + 「＋」。
        /// 左键切换筛选（再点取消）；右侧是「加入所选」与「管理分组」。
        /// 窗口太窄时多出的分组折进「更多」。
        /// </summary>
        private void DoGroupBar(Rect rect)
        {
            float y = GroupBarY;

            Rect manageRect = new Rect(rect.width - 92f, y, 92f, ChipH);
            Rect addRect = new Rect(manageRect.x - 6f - 132f, y, 132f, ChipH);
            float chipRight = addRect.x - 8f;

            var entries = new List<RosterGroup> { null };
            entries.AddRange(RosterGroups.All);

            // 诊断日志在折叠计算之后输出（见下方 groupBarLogged 块）

            Text.Font = GameFont.Small;
            var widths = new List<float>(entries.Count);
            float total = 0f;
            foreach (RosterGroup g in entries)
            {
                float w = Mathf.Max(56f, Text.CalcSize(ChipLabel(g)).x + 20f);
                widths.Add(w);
                total += w + ChipGap;
            }

            const float moreW = 70f;
            int visible = entries.Count;
            if (total > chipRight)
            {
                float budget = chipRight - moreW - ChipGap;
                float acc = 0f;
                visible = 0;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (acc + widths[i] + ChipGap > budget) break;
                    acc += widths[i] + ChipGap;
                    visible++;
                }
                if (visible < 1) visible = 1;   // 至少保留「全部」
            }

            // 诊断：确认分组存储与渲染分支（只打一次）
            if (!groupBarLogged)
            {
                groupBarLogged = true;
                Log.Message("[OPR] 分组条 存储=" + (RosterGroups.StorageReady ? "OK" : "缺失(会话内兜底)")
                    + " 条目数=" + entries.Count
                    + " 收藏组=" + (RosterGroups.Favorite != null ? "有" : "无")
                    + " 可见=" + visible + " 面板宽=" + Mathf.RoundToInt(rect.width));
            }

            float x = 0f;
            for (int i = 0; i < visible; i++)
            {
                RosterGroup g = entries[i];
                Rect chip = new Rect(x, y, widths[i], ChipH);
                if (DrawChip(chip, ChipLabel(g), IsActiveGroup(g)))
                {
                    ToggleGroup(g);
                }
                x += widths[i] + ChipGap;
            }

            if (visible < entries.Count)
            {
                Rect moreRect = new Rect(x, y, moreW, ChipH);
                if (DrawChip(moreRect, "OPR.Group.More".Translate().ToString(), false))
                {
                    PushMenu(BuildOverflowMenu(entries, visible));
                }
            }

            // ---- 右侧按钮 ----
            int selected = BatchOps.Selected.Count;
            bool hasSelection = selected > 0;

            GUI.color = hasSelection ? Color.white : new Color(1f, 1f, 1f, 0.55f);
            string addLabel = "OPR.Group.Add".Translate().ToString() + " (" + selected + ")";
            if (Widgets.ButtonText(addRect, addLabel))
            {
                if (!hasSelection)
                {
                    Messages.Message("OPR.Group.EmptySelection".Translate(), MessageTypeDefOf.RejectInput, false);
                }
                else
                {
                    PushMenu(BuildAddMenu());
                }
            }
            GUI.color = Color.white;

            if (Widgets.ButtonText(manageRect, "OPR.Group.Manage".Translate()))
            {
                PushMenu(BuildManageMenu());
            }

            Text.Font = GameFont.Small;
        }

        private static string ChipLabel(RosterGroup group)
        {
            if (group == null)
            {
                return "OPR.Group.All".Translate().ToString() + " " + RosterGroups.CountMatching(null);
            }
            string body = group.favorite ? "★ " + group.Label : group.name;
            return body + " " + RosterGroups.CountMatching(group);
        }

        private static bool IsActiveGroup(RosterGroup group)
        {
            int id = group == null ? RosterGroups.AllId : group.id;
            return RosterGroups.ActiveId == id;
        }

        private static void ToggleGroup(RosterGroup group)
        {
            int id = group == null ? RosterGroups.AllId : group.id;
            RosterGroups.ActiveId = RosterGroups.ActiveId == id ? RosterGroups.AllId : id;
            MainTabWindow_Roster.Current?.SetDirty();
        }

        /// <summary>
        /// 透明 chip：半透明底板 + 1px 描边 + 居中标签（不用原版拟物按钮）。
        /// 选中项带蓝色底与高亮描边。
        /// </summary>
        private static bool DrawChip(Rect r, string label, bool active)
        {
            bool over = Mouse.IsOver(r);

            Widgets.DrawBoxSolid(r, active
                ? new Color(0.36f, 0.56f, 0.78f, 0.55f)
                : new Color(1f, 1f, 1f, over ? 0.16f : 0.08f));

            Color border = active
                ? new Color(0.72f, 0.88f, 1f, 0.95f)
                : new Color(1f, 1f, 1f, over ? 0.40f : 0.22f);

            Widgets.DrawBoxSolid(new Rect(r.x, r.y, r.width, 1f), border);
            Widgets.DrawBoxSolid(new Rect(r.x, r.yMax - 1f, r.width, 1f), border);
            Widgets.DrawBoxSolid(new Rect(r.x, r.y, 1f, r.height), border);
            Widgets.DrawBoxSolid(new Rect(r.xMax - 1f, r.y, 1f, r.height), border);

            GenUI.SetLabelAlign(TextAnchor.MiddleCenter);
            Color old = GUI.color;
            GUI.color = active ? Color.white : new Color(0.88f, 0.91f, 0.95f);
            Widgets.Label(r, label);
            GUI.color = old;
            GenUI.ResetLabelAlign();

            return Widgets.ButtonInvisible(r, false);
        }

        private static void PushMenu(List<FloatMenuOption> options)
        {
            if (options == null || options.Count == 0) return;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                Find.WindowStack.Add(new FloatMenu(options));
            });
        }

        private List<FloatMenuOption> BuildOverflowMenu(List<RosterGroup> entries, int start)
        {
            var options = new List<FloatMenuOption>();
            for (int i = start; i < entries.Count; i++)
            {
                RosterGroup g = entries[i];
                options.Add(new FloatMenuOption(ChipLabel(g),
                    Wrap(delegate { ToggleGroup(g); }),
                    IsActiveGroup(g) ? OPRTextures.Check : null, Color.white));
            }
            options.Add(new FloatMenuOption("OPR.Group.New".Translate().ToString(), Wrap(NewGroupDialog)));
            return options;
        }

        private List<FloatMenuOption> BuildAddMenu()
        {
            var options = new List<FloatMenuOption>();
            List<Pawn> selectedPawns = SelectedPawns();
            if (selectedPawns.Count == 0)
            {
                options.Add(new FloatMenuOption("OPR.Group.EmptySelection".Translate().ToString(), null));
                return options;
            }

            // 收藏排在最前
            List<RosterGroup> groups = RosterGroups.All
                .OrderBy(g => g.favorite ? 0 : 1)
                .ToList();

            foreach (RosterGroup group in groups)
            {
                RosterGroup captured = group;
                bool allIn = selectedPawns.All(p => captured.Contains(p));
                string label = (captured.favorite ? "★ " : "")
                    + captured.Label + "  (" + RosterGroups.CountMatching(captured) + ")";

                options.Add(new FloatMenuOption(label,
                    Wrap(delegate { ApplyMembership(captured, selectedPawns, !allIn); }),
                    allIn ? OPRTextures.Check : null, Color.white));
            }

            options.Add(new FloatMenuOption("OPR.Group.NewAndAdd".Translate().ToString(), Wrap(delegate
            {
                List<Pawn> captured = selectedPawns;
                Find.WindowStack.Add(new Dialog_InputName("OPR.Group.NewTitle".Translate(),
                    delegate (string name)
                    {
                        RosterGroup created = RosterGroups.Create(name);
                        if (created != null) ApplyMembership(created, captured, true);
                    }));
            })));

            return options;
        }

        private List<FloatMenuOption> BuildManageMenu()
        {
            var options = new List<FloatMenuOption>
            {
                new FloatMenuOption("OPR.Group.New".Translate().ToString(), Wrap(NewGroupDialog))
            };

            List<RosterGroup> custom = RosterGroups.All.Where(g => !g.favorite).ToList();
            if (custom.Count == 0)
            {
                options.Add(new FloatMenuOption("OPR.Group.None".Translate().ToString(), null));
            }

            foreach (RosterGroup group in custom)
            {
                RosterGroup captured = group;

                options.Add(new FloatMenuOption("OPR.Group.Rename".Translate(captured.name), Wrap(delegate
                {
                    Find.WindowStack.Add(new Dialog_InputName("OPR.Group.RenameTitle".Translate(),
                        delegate (string name)
                        {
                            RosterGroups.Rename(captured, name);
                            SetDirty();
                        }));
                })));

                options.Add(new FloatMenuOption("OPR.Group.Delete".Translate(captured.name), Wrap(delegate
                {
                    Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                        "OPR.Group.DeleteConfirm".Translate(captured.name),
                        delegate
                        {
                            RosterGroups.Delete(captured);
                            SetDirty();
                        }));
                })));
            }

            RosterGroup favorite = RosterGroups.Favorite;
            if (favorite != null && favorite.members.Count > 0)
            {
                options.Add(new FloatMenuOption("OPR.Group.ClearFavorites".Translate().ToString(), Wrap(delegate
                {
                    favorite.members.Clear();
                    Messages.Message("OPR.Group.ClearedFavorites".Translate(favorite.Label),
                        MessageTypeDefOf.NeutralEvent, false);
                    SetDirty();
                })));
            }

            return options;
        }

        private void NewGroupDialog()
        {
            Find.WindowStack.Add(new Dialog_InputName("OPR.Group.NewTitle".Translate(),
                delegate (string name)
                {
                    RosterGroups.Create(name);
                    SetDirty();
                }));
        }

        private void ApplyMembership(RosterGroup group, List<Pawn> pawns, bool add)
        {
            int changed = RosterGroups.SetMembership(group, pawns, add);
            Messages.Message((add ? "OPR.Group.Added" : "OPR.Group.Removed").Translate(group.Label, changed),
                MessageTypeDefOf.TaskCompletion, false);
            SetDirty();
        }

        private static List<Pawn> SelectedPawns()
        {
            var list = new List<Pawn>();
            foreach (Pawn pawn in RosterPawns.All)
            {
                if (BatchOps.Selected.Contains(pawn.thingIDNumber)) list.Add(pawn);
            }
            return list;
        }

        // ---------- 第三行：人数 / 过滤状态 / VOE 警告 ----------

        private void DoInfoRow(Rect rect)
        {
            int shown = 0;
            foreach (Pawn pawn in RosterPawns.All)
            {
                if (RosterFilter.Passes(pawn)) shown++;
            }

            string text = "OPR.Count".Translate() + ": " + shown;

            RosterGroup active = RosterGroups.Active;
            if (active != null)
            {
                text += "   [" + "OPR.Group.Tag".Translate() + " " + active.Label
                    + " · " + RosterGroups.CountMatching(active) + "]";
            }

            if (RosterFilter.OnlyOutposts)
            {
                text += "   [" + "OPR.Filter.AllOutposts".Translate() + "]";
            }
            else if (RosterFilter.Selected.Count > 0)
            {
                text += "   [" + "OPR.Filter.Title".Translate() + " " + string.Join(", ", RosterFilter.Selected.ToArray()) + "]";
            }

            Rect countRect = new Rect(4f, 76f, 700f, 26f);
            Widgets.Label(countRect, text);

            if (!VOEBridge.IsAvailable)
            {
                Rect warnRect = new Rect(rect.width - 480f, 76f, 470f, 26f);
                GUI.color = new Color(1f, 0.85f, 0.4f);
                Widgets.Label(warnRect, "OPR.VOE.Missing".Translate());
                GUI.color = Color.white;
            }
        }

        /// <summary>工具栏入口：为第一个“已勾选且在据点中”的人员打开军械库。</summary>
        private static void OpenArmory()
        {
            // 有勾选据点人员 → 直接定位到该据点与该人员；否则打开“全部据点”总览
            foreach (Pawn pawn in RosterPawns.All)
            {
                if (!BatchOps.Selected.Contains(pawn.thingIDNumber)) continue;

                WorldObject outpost = RosterPawns.OutpostOf(pawn);
                if (outpost == null) continue;

                Find.WindowStack.Add(new Dialog_Armory(outpost, pawn));
                return;
            }

            WorldObject first = null;
            foreach (WorldObject op in VOEBridge.AllOutposts())
            {
                first = op;
                break;
            }

            if (first == null)
            {
                Messages.Message("OPR.Armory.NoOutpost".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            Find.WindowStack.Add(new Dialog_Armory(first, null));
        }

        // ---------- 菜单构建工具 ----------

        /// <summary>包装选项动作：异常只记日志，避免破坏菜单栈。</summary>
        private static Action Wrap(Action inner)
        {
            return delegate
            {
                try
                {
                    inner();
                }
                catch (Exception ex)
                {
                    Log.Error("[OPR] 菜单操作失败: " + ex);
                }
            };
        }

        /// <summary>添加可勾选的菜单项（勾选状态用图标表示，不用 extraPart，保证输入流与原版一致）。</summary>
        private static void AddOption(List<FloatMenuOption> options, string label, Action action, bool on)
        {
            Texture2D icon = on ? OPRTextures.Check : null;
            options.Add(new FloatMenuOption(label, Wrap(action), icon, Color.white));
        }

        // ---------- 菜单构建 ----------

        private List<FloatMenuOption> ViewMenu()
        {
            var options = new List<FloatMenuOption>();
            AddOption(options, "OPR.View.Overview".Translate(),
                delegate { RosterColumns.SetMode(ViewMode.Overview); RefreshTable(); },
                RosterColumns.Matches(ViewMode.Overview));
            AddOption(options, "OPR.View.Skills".Translate(),
                delegate { RosterColumns.SetMode(ViewMode.Skills); RefreshTable(); },
                RosterColumns.Matches(ViewMode.Skills));
            AddOption(options, "OPR.View.Health".Translate(),
                delegate { RosterColumns.SetMode(ViewMode.Health); RefreshTable(); },
                RosterColumns.Matches(ViewMode.Health));
            AddOption(options, "OPR.View.Gear".Translate(),
                delegate { RosterColumns.SetMode(ViewMode.Gear); RefreshTable(); },
                RosterColumns.Matches(ViewMode.Gear));
            AddOption(options, "OPR.View.Combat".Translate(),
                delegate { RosterColumns.SetMode(ViewMode.Combat); RefreshTable(); },
                RosterColumns.Matches(ViewMode.Combat));

            // 当前搭配不属于任何内置视图时显示"自定义"标识（灰置）
            bool isCustom = !new[] { ViewMode.Overview, ViewMode.Skills, ViewMode.Health, ViewMode.Gear, ViewMode.Combat }
                .Any(RosterColumns.Matches);
            if (isCustom)
            {
                options.Add(new FloatMenuOption("OPR.View.Custom".Translate(), null));
            }
            return options;
        }

        private List<FloatMenuOption> SkillsMenu()
        {
            var options = new List<FloatMenuOption>();
            foreach (string defName in RosterColumns.SkillColumnNames)
            {
                PawnColumnDef col = DefDatabase<PawnColumnDef>.GetNamedSilentFail(defName);
                if (col == null) continue;
                string label = col.LabelCap;
                bool on = RosterColumns.Enabled.Contains(defName);
                AddOption(options, label, delegate { RosterColumns.Toggle(defName); RefreshTable(); }, on);
            }
            return options;
        }

        private List<FloatMenuOption> InfoMenu()
        {
            var options = new List<FloatMenuOption>();
            foreach (string defName in new[] { "OPR_Location", "OPR_OutpostType", "OPR_Status", "OPR_Traits", "OPR_Gear", "OPR_Health" })
            {
                PawnColumnDef col = DefDatabase<PawnColumnDef>.GetNamedSilentFail(defName);
                if (col == null) continue;
                string label = col.LabelCap;
                bool on = RosterColumns.Enabled.Contains(defName);
                AddOption(options, label, delegate { RosterColumns.Toggle(defName); RefreshTable(); }, on);
            }
            return options;
        }

        private List<FloatMenuOption> PresetsMenu()
        {
            var options = new List<FloatMenuOption>
            {
                new FloatMenuOption("OPR.Preset.Save".Translate(), Wrap(delegate
                {
                    Find.WindowStack.Add(new Dialog_InputName("OPR.Preset.NameTitle".Translate(),
                        name =>
                        {
                            RosterColumns.SavePreset(name);
                            Messages.Message("OPR.Preset.Saved".Translate(name), MessageTypeDefOf.PositiveEvent, false);
                        }));
                }))
            };

            var presets = OPRMod.Settings.storedPresets.ToList();
            if (presets.Count == 0)
            {
                options.Add(new FloatMenuOption("OPR.Preset.None".Translate(), null));
            }
            foreach (string entry in presets)
            {
                string[] parts = entry.Split('|');
                string name = parts[0];
                string nameCaptured = name;

                options.Add(new FloatMenuOption("OPR.Preset.Load".Translate(name),
                    Wrap(delegate
                    {
                        if (RosterColumns.LoadPreset(nameCaptured))
                        {
                            RefreshTable();
                        }
                    })));

                options.Add(new FloatMenuOption("OPR.Preset.Delete".Translate(name),
                    Wrap(delegate
                    {
                        OPRMod.Settings.DeletePreset(nameCaptured);
                    })));
            }
            return options;
        }

        private List<FloatMenuOption> LocationMenu()
        {
            var options = new List<FloatMenuOption>();

            AddOption(options, "OPR.Filter.All".Translate(),
                delegate
                {
                    RosterFilter.Clear();
                    SetDirty();
                },
                RosterFilter.Selected.Count == 0 && !RosterFilter.OnlyOutposts);

            AddOption(options, "OPR.Filter.AllOutposts".Translate(),
                delegate
                {
                    RosterFilter.ToggleOnlyOutposts();
                    SetDirty();
                },
                RosterFilter.OnlyOutposts);

            // 只列据点名（不带人数/燃料）。
            // 殖民地与世界旅行中的人员不在任何据点里，只能通过「全部」看到。
            var names = new HashSet<string>();
            foreach (WorldObject outpost in VOEBridge.AllOutposts().OrderBy(VOEBridge.OutpostName))
            {
                string outpostName = VOEBridge.OutpostName(outpost);
                if (!outpostName.NullOrEmpty()) names.Add(outpostName);
            }

            foreach (string name in names.OrderBy(n => n))
            {
                string captured = name;
                AddOption(options, name,
                    delegate
                    {
                        RosterFilter.Toggle(captured);
                        SetDirty();
                    },
                    RosterFilter.Selected.Contains(captured));
            }

            return options;
        }

        // ---------- 模式切换按钮 ----------

        private void ModeButton(Rect rect, string label, bool goods)
        {
            bool active = goodsMode == goods;
            if (active)
            {
                GUI.color = new Color(0.72f, 0.85f, 1f);
            }
            if (Widgets.ButtonText(rect, label))
            {
                goodsMode = goods;
            }
            GUI.color = Color.white;
            if (active)
            {
                Widgets.DrawBox(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), 1);
            }
        }
    }
}
