using System;
using System.Reflection;
using RimWorld.Planet;
using Verse;

namespace OPR
{
    /// <summary>
    /// 通往可选模组 "Vanilla Outposts Expanded: Delivery On Demand" 的反射桥。
    /// 检测到该模组时，可从物资总览直接打开它的"取货"对话框——
    /// 物品挑选界面与发货逻辑全部由该模组自己负责，本模组零重复实现。
    /// 未安装时相关按钮自动隐藏。
    /// </summary>
    public static class DoDBridge
    {
        private static bool checkedOnce;
        private static Type dialogType; // VOEDeliveryOnDemand.Dialog_TakeItemsDelivery

        public static bool IsAvailable
        {
            get
            {
                EnsureChecked();
                return dialogType != null;
            }
        }

        private static void EnsureChecked()
        {
            if (checkedOnce) return;
            checkedOnce = true;
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    dialogType = asm.GetType("VOEDeliveryOnDemand.Dialog_TakeItemsDelivery", false);
                    if (dialogType != null) break;
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] Delivery On Demand 探测失败：" + ex);
            }
        }

        /// <summary>
        /// 打开 DoD 的取货对话框。其构造函数参数为 VOE 的 Outposts.Outpost，
        /// 传入的 WorldObject 运行期类型即 Outpost，Activator 按运行期类型匹配，可直接构造。
        /// </summary>
        public static void OpenFetchDialog(WorldObject outpost)
        {
            if (!IsAvailable || outpost == null) return;
            try
            {
                if (Activator.CreateInstance(dialogType, outpost) is Window dialog)
                {
                    Find.WindowStack.Add(dialog);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[OPR] 打开 DoD 取货对话框失败：" + ex);
            }
        }
    }
}
