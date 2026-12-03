using System.Reflection;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 原版勾选图标。1.6 的 TexButton 已不含 Check 贴图，
    /// 这里反射读取 Widgets.CheckboxOnTex（原版 Widgets.Checkbox 所用贴图），
    /// 找不到时回退到 ContentFinder；再失败则不绘制（功能不受影响）。
    /// </summary>
    public static class OPRTextures
    {
        public static readonly Texture2D Check;

        static OPRTextures()
        {
            Check = typeof(Widgets).GetField("CheckboxOnTex", BindingFlags.NonPublic | BindingFlags.Static)
                ?.GetValue(null) as Texture2D;

            if (Check == null)
            {
                Check = ContentFinder<Texture2D>.Get("UI/Widgets/CheckOn", false);
            }
        }

        public static void DrawCheck(Rect rect)
        {
            if (Check != null)
            {
                GUI.DrawTexture(rect, Check);
            }
        }
    }
}
