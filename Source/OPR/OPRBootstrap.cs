using Verse;

namespace OPR
{
    /// <summary>
    /// 游戏启动时初始化 VOE 反射桥。VOE 不存在时静默降级，不阻断加载。
    /// </summary>
    [StaticConstructorOnStartup]
    public static class OPRBootstrap
    {
        static OPRBootstrap()
        {
            VOEBridge.TryInit();
            RosterColumns.LoadOrDefault();
            Log.Message("[OPR] Outpost Roster 已加载；VOE 据点系统检测状态：" + (VOEBridge.IsAvailable ? "已连接" : "未检测到"));
        }
    }
}
