using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 模组入口：注册设置页。设置项通过 OPRMod.Settings 全局访问。
    /// 设置分组：窗口 / 空投（燃料、距离、防御据点补丁）/ 临时派遣送回。
    /// 所有滑条修改即保存；底部提供"恢复默认"（不影响玩家的列预设与列搭配）。
    /// </summary>
    public class OPRMod : Mod
    {
        public static OPR_Settings Settings { get; private set; }

        public OPRMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<OPR_Settings>();
        }

        public override string SettingsCategory()
        {
            return "OPR.Settings.Category".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);

            // ---------- 窗口 ----------
            listing.Label("OPR.Settings.MaxHeight".Translate() + ":  " + Mathf.RoundToInt(OPR_Settings.maxHeightRatio * 100f) + "%");
            float newHeight = listing.Slider(OPR_Settings.maxHeightRatio, 0.5f, 1f);
            if (!Mathf.Approximately(newHeight, OPR_Settings.maxHeightRatio))
            {
                OPR_Settings.maxHeightRatio = newHeight;
                Settings.Save();
            }
            SmallDesc(listing, "OPR.Settings.MaxHeight.Desc".Translate());

            listing.Gap(16f);

            // ---------- 空投 ----------
            listing.Label("OPR.Settings.AirdropSection".Translate());

            bool patch = OPR_Settings.defensivePatch;
            listing.CheckboxLabeled("OPR.Settings.DefensivePatch".Translate(), ref patch,
                "OPR.Settings.DefensivePatch.Desc".Translate());
            if (patch != OPR_Settings.defensivePatch)
            {
                OPR_Settings.defensivePatch = patch;
                Settings.Save();
            }

            listing.Label("OPR.Settings.FuelRate".Translate() + ":  " + OPR_Settings.fuelPerPawnPerTile);
            float newFuel = listing.Slider(OPR_Settings.fuelPerPawnPerTile, 1f, 50f);
            int fuelInt = Mathf.RoundToInt(newFuel);
            if (fuelInt != OPR_Settings.fuelPerPawnPerTile)
            {
                OPR_Settings.fuelPerPawnPerTile = fuelInt;
                Settings.Save();
            }
            SmallDesc(listing, OPR_Settings.defensivePatch
                ? "OPR.Settings.FuelRate.DescPatched".Translate(Mathf.Max(1, OPR_Settings.fuelPerPawnPerTile / 2))
                : "OPR.Settings.FuelRate.Desc".Translate());

            listing.Label("OPR.Settings.MaxRange".Translate() + ":  " + OPR_Settings.maxAirdropRange);
            float newRange = listing.Slider(OPR_Settings.maxAirdropRange, 10f, 300f);
            int rangeInt = Mathf.RoundToInt(newRange);
            if (rangeInt != OPR_Settings.maxAirdropRange)
            {
                OPR_Settings.maxAirdropRange = rangeInt;
                Settings.Save();
            }
            SmallDesc(listing, OPR_Settings.defensivePatch
                ? "OPR.Settings.MaxRange.DescPatched".Translate()
                : "OPR.Settings.MaxRange.Desc".Translate());

            listing.Gap(16f);

            // ---------- 临时派遣送回 ----------
            listing.Label("OPR.Settings.GarrisonSection".Translate());
            listing.Label("OPR.Settings.ForceExitHours".Translate() + ":  " + OPR_Settings.forceExitHours.ToString("0.0"));
            float newHours = listing.Slider(OPR_Settings.forceExitHours, 0.5f, 8f);
            float hoursRounded = Mathf.Round(newHours * 2f) / 2f;
            if (!Mathf.Approximately(hoursRounded, OPR_Settings.forceExitHours))
            {
                OPR_Settings.forceExitHours = hoursRounded;
                Settings.Save();
            }
            SmallDesc(listing, "OPR.Settings.ForceExitHours.Desc".Translate());

            listing.Gap(20f);

            // ---------- 恢复默认 ----------
            if (listing.ButtonText("OPR.Settings.ResetDefaults".Translate()))
            {
                OPR_Settings.ResetToDefaults();
                Settings.Save();
            }

            listing.End();
            base.DoSettingsWindowContents(inRect);
        }

        /// <summary>灰色小号说明文字。</summary>
        private static void SmallDesc(Listing_Standard listing, string text)
        {
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(1f, 1f, 1f, 0.6f);
            listing.Label(text);
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
        }
    }
}
