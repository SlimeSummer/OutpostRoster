using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 模组设置。所有数据持久化在玩家配置目录的 Settings.xml 中（跨存档生效）。
    /// 预设格式："预设名|列defName1,列defName2,..."（'|' 前 3 后 2，逗号分隔列）。
    /// </summary>
    public class OPR_Settings : ModSettings
    {
        /// <summary>名册窗口最大高度占可用高度的比例（0.5 ~ 1.0）。</summary>
        public static float maxHeightRatio = 1f;

        /// <summary>防御据点补丁：勾选后防御据点燃料半价且不限空投距离；不勾选则按普通据点规则。</summary>
        public static bool defensivePatch = true;

        /// <summary>普通据点的空投燃料基准：每人每格消耗（防御据点勾选补丁后折半，向下取整）。</summary>
        public static int fuelPerPawnPerTile = 10;

        /// <summary>普通据点的最大空投距离（格）；防御据点勾选补丁后不限。</summary>
        public static int maxAirdropRange = 60;

        /// <summary>送回人员在地图边缘滞留多久后强制消失发射（游戏内小时）；总超时为其 4 倍。</summary>
        public static float forceExitHours = 1f;

        /// <summary>玩家保存的列布局预设。</summary>
        public List<string> storedPresets = new List<string>();

        /// <summary>当前启用的可选列（关闭游戏时记住上次的列搭配）。</summary>
        public List<string> activeColumns = new List<string>();

        /// <summary>军械库配装模板。格式："名称|武器def|甲def,甲def|携带def,def"。</summary>
        public List<string> loadoutTemplates = new List<string>();

        /// <summary>恢复全部默认（不动玩家的列预设与列搭配）。</summary>
        public static void ResetToDefaults()
        {
            maxHeightRatio = 1f;
            defensivePatch = true;
            fuelPerPawnPerTile = 10;
            maxAirdropRange = 60;
            forceExitHours = 1f;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref maxHeightRatio, "maxHeightRatio", 1f);
            Scribe_Values.Look(ref defensivePatch, "defensivePatch", true);
            Scribe_Values.Look(ref fuelPerPawnPerTile, "fuelPerPawnPerTile", 10);
            Scribe_Values.Look(ref maxAirdropRange, "maxAirdropRange", 60);
            Scribe_Values.Look(ref forceExitHours, "forceExitHours", 1f);
            Scribe_Collections.Look(ref storedPresets, "storedPresets", LookMode.Value);
            Scribe_Collections.Look(ref activeColumns, "activeColumns", LookMode.Value);
            Scribe_Collections.Look(ref loadoutTemplates, "loadoutTemplates", LookMode.Value);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (storedPresets == null) storedPresets = new List<string>();
                if (activeColumns == null) activeColumns = new List<string>();
                if (loadoutTemplates == null) loadoutTemplates = new List<string>();
                maxHeightRatio = Mathf.Clamp(maxHeightRatio, 0.5f, 1f);
                fuelPerPawnPerTile = Mathf.Clamp(fuelPerPawnPerTile, 1, 50);
                maxAirdropRange = Mathf.Clamp(maxAirdropRange, 10, 300);
                forceExitHours = Mathf.Clamp(forceExitHours, 0.5f, 8f);
            }
        }

        public void Save()
        {
            Write();
        }

        /// <summary>覆盖同名预设；返回是否发生了覆盖。</summary>
        public bool StorePreset(string name, string columns)
        {
            string entry = name + "|" + columns;
            bool replaced = storedPresets.RemoveAll(p => p.Split('|')[0] == name) > 0;
            storedPresets.Add(entry);
            Save();
            return replaced;
        }

        public bool DeletePreset(string name)
        {
            bool removed = storedPresets.RemoveAll(p => p.Split('|')[0] == name) > 0;
            if (removed) Save();
            return removed;
        }

        /// <summary>保存/覆盖一个军械库配装模板。</summary>
        public void StoreLoadout(string name, string body)
        {
            string clean = name.Replace("|", "_");
            string entry = clean + "|" + body;
            loadoutTemplates.RemoveAll(p => p.Split('|')[0] == clean);
            loadoutTemplates.Add(entry);
            Save();
        }

        public bool DeleteLoadout(string name)
        {
            bool removed = loadoutTemplates.RemoveAll(p => p.Split('|')[0] == name) > 0;
            if (removed) Save();
            return removed;
        }
    }
}
