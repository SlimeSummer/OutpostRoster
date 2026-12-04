using System.Collections.Generic;
using Verse;

namespace OPR
{
    /// <summary>
    /// 名册过滤器。两个维度互相独立、AND 叠加：
    /// 1) 所在地：OnlyOutposts = 只看据点/商队/世界中的人员（排除殖民地地图）；
    ///    Selected 为空 = 不过滤；非空 = 只显示地点标签命中的人物。两者互斥。
    /// 2) 分组：RosterGroups.ActiveId（见 RosterGroups）。
    /// </summary>
    public static class RosterFilter
    {
        public static HashSet<string> Selected = new HashSet<string>();
        public static bool OnlyOutposts;

        /// <summary>只看所在地维度（用于分组 chip 的人数统计，避免自我过滤）。</summary>
        public static bool PassesLocation(Pawn pawn)
        {
            if (pawn == null) return false;
            if (OnlyOutposts)
            {
                // 只保留据点/商队中的人员；殖民地与世界旅行中的人只能在「全部」里看到
                return RosterPawns.OutpostOf(pawn) != null || RosterPawns.CaravanOf(pawn) != null;
            }
            if (Selected.Count == 0) return true;
            return Selected.Contains(RosterPawns.LocationLabel(pawn));
        }

        /// <summary>完整过滤：所在地 + 分组。</summary>
        public static bool Passes(Pawn pawn)
        {
            return PassesLocation(pawn) && RosterGroups.Passes(pawn);
        }

        public static void Clear()
        {
            Selected.Clear();
            OnlyOutposts = false;
        }

        public static void Toggle(string location)
        {
            if (!Selected.Remove(location))
            {
                Selected.Add(location);
                OnlyOutposts = false;
            }
        }

        public static void ToggleOnlyOutposts()
        {
            OnlyOutposts = !OnlyOutposts;
            if (OnlyOutposts) Selected.Clear();
        }
    }
}
