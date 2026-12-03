using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace OPR
{
    public enum ViewMode
    {
        Overview,
        Skills,
        Health,
        Gear,
        Combat
    }

    /// <summary>
    /// 列搭配状态管理：维护"当前启用了哪些可选列"，并据此重建 OPR_RosterTable 的列集合。
    /// 固定列（姓名头像）始终存在；其余列全部可开关。
    /// 机制与 Numbers 相同：直接改写 PawnTableDef.columns 后让表格重建。
    /// </summary>
    public static class RosterColumns
    {
        private static readonly string[] SkillDefNames =
        {
            "OPR_Skill_Shooting", "OPR_Skill_Melee", "OPR_Skill_Construction", "OPR_Skill_Mining",
            "OPR_Skill_Cooking", "OPR_Skill_Plants", "OPR_Skill_Animals", "OPR_Skill_Crafting",
            "OPR_Skill_Artistic", "OPR_Skill_Medical", "OPR_Skill_Social", "OPR_Skill_Intellectual"
        };

        /// <summary>可选列的固定显示顺序。</summary>
        public static readonly string[] CanonicalOrder;

        /// <summary>当前启用的可选列（defName 集合）。空列 = 只显示姓名。</summary>
        public static HashSet<string> Enabled = new HashSet<string>();

        static RosterColumns()
        {
            var order = new List<string> { "OPR_Location", "OPR_OutpostType", "OPR_Status" };
            order.AddRange(SkillDefNames);
            order.Add("OPR_Traits");
            order.Add("OPR_Gear");
            order.Add("OPR_Health");
            CanonicalOrder = order.ToArray();
        }

        // ---------- 内置视图模式 ----------

        public static void SetMode(ViewMode mode)
        {
            Enabled.Clear();
            foreach (string defName in SetOf(mode))
            {
                Enabled.Add(defName);
            }
            Persist();
        }

        public static bool Matches(ViewMode mode)
        {
            HashSet<string> set = SetOf(mode);
            return set.Count == Enabled.Count && set.All(Enabled.Contains);
        }

        private static HashSet<string> SetOf(ViewMode mode)
        {
            var set = new HashSet<string>();
            switch (mode)
            {
                case ViewMode.Overview:
                    set.Add("OPR_Location");
                    set.Add("OPR_OutpostType");
                    set.Add("OPR_Status");
                    foreach (string s in SkillDefNames) set.Add(s);
                    set.Add("OPR_Traits");
                    set.Add("OPR_Gear");
                    set.Add("OPR_Health");
                    break;
                case ViewMode.Skills:
                    set.Add("OPR_Location");
                    set.Add("OPR_OutpostType");
                    foreach (string s in SkillDefNames) set.Add(s);
                    break;
                case ViewMode.Health:
                    set.Add("OPR_Location");
                    set.Add("OPR_OutpostType");
                    set.Add("OPR_Status");
                    set.Add("OPR_Health");
                    break;
                case ViewMode.Gear:
                    set.Add("OPR_Location");
                    set.Add("OPR_OutpostType");
                    set.Add("OPR_Status");
                    set.Add("OPR_Gear");
                    break;
                case ViewMode.Combat:
                    set.Add("OPR_Location");
                    set.Add("OPR_Status");
                    set.Add("OPR_Skill_Shooting");
                    set.Add("OPR_Skill_Melee");
                    set.Add("OPR_Gear");
                    set.Add("OPR_Health");
                    break;
            }
            return set;
        }

        public static IEnumerable<string> SkillColumnNames
        {
            get { return SkillDefNames; }
        }

        // ---------- 开关与落盘 ----------

        public static void Toggle(string defName)
        {
            if (!Enabled.Remove(defName))
            {
                Enabled.Add(defName);
            }
            Persist();
        }

        /// <summary>从设置载入上次的列搭配（首次运行时默认总览）。</summary>
        public static void LoadOrDefault()
        {
            Enabled = new HashSet<string>(
                OPRMod.Settings.activeColumns.Where(CanonicalOrder.Contains));

            if (Enabled.Count == 0)
            {
                SetMode(ViewMode.Overview);
            }
        }

        private static void Persist()
        {
            OPRMod.Settings.activeColumns = Enabled.ToList();
            OPRMod.Settings.Save();
        }

        // ---------- 应用到表格 ----------

        /// <summary>根据 Enabled 重建 OPR_RosterTable 的列集合与最小宽度。</summary>
        public static void ApplyToDef()
        {
            PawnTableDef def = DefDatabase<PawnTableDef>.GetNamedSilentFail("OPR_RosterTable");
            if (def == null) return;

            List<PawnColumnDef> columns = new List<PawnColumnDef>();
            PawnColumnDef selectColumn = DefDatabase<PawnColumnDef>.GetNamedSilentFail("OPR_Select");
            if (selectColumn != null) columns.Add(selectColumn);
            PawnColumnDef nameColumn = DefDatabase<PawnColumnDef>.GetNamedSilentFail("OPR_Name")
                ?? DefDatabase<PawnColumnDef>.GetNamedSilentFail("LabelShortWithIcon");
            if (nameColumn != null) columns.Add(nameColumn);

            foreach (string defName in CanonicalOrder)
            {
                if (!Enabled.Contains(defName)) continue;
                PawnColumnDef col = DefDatabase<PawnColumnDef>.GetNamedSilentFail(defName);
                if (col != null) columns.Add(col);
            }

            def.columns = columns;
            def.minWidth = Mathf.Clamp(ComputeMinWidth(columns), 600, 2400);
        }

        private static int ComputeMinWidth(List<PawnColumnDef> columns)
        {
            int total = 40;
            foreach (PawnColumnDef col in columns)
            {
                total += col.width > 0 ? col.width : 110;
            }
            return total;
        }

        // ---------- 预设 ----------

        public static IEnumerable<string> PresetNames
        {
            get { return OPRMod.Settings.storedPresets.Select(p => p.Split('|')[0]); }
        }

        public static void SavePreset(string name)
        {
            string cols = string.Join(",", Enabled.ToArray());
            OPRMod.Settings.StorePreset(name.Replace("|", "_"), cols);
        }

        public static bool LoadPreset(string name)
        {
            foreach (string entry in OPRMod.Settings.storedPresets)
            {
                string[] parts = entry.Split('|');
                if (parts[0] == name && parts.Length > 1)
                {
                    Enabled = new HashSet<string>(parts[1].Split(',')
                        .Select(s => s.Trim())
                        .Where(CanonicalOrder.Contains));
                    Persist();
                    return true;
                }
            }
            return false;
        }
    }
}
