using System.Collections.Generic;
using Verse;

namespace OPR
{
    /// <summary>
    /// 所在地过滤器（会话级状态，不落盘）。
    /// OnlyOutposts = 只看据点/商队/世界中的人员（排除殖民地地图）；
    /// Selected 为空 = 不过滤；非空 = 只显示地点标签命中的人物。两者互斥。
    /// </summary>
    public static class RosterFilter
    {
        public static HashSet<string> Selected = new HashSet<string>();
        public static bool OnlyOutposts;

        public static bool Passes(Pawn pawn)
        {
            if (OnlyOutposts)
            {
                return !(pawn.Spawned && pawn.Map != null);
            }
            if (Selected.Count == 0) return true;
            return Selected.Contains(RosterPawns.LocationLabel(pawn));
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
