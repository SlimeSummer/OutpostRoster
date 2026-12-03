using System;
using UnityEngine;
using Verse;

namespace OPR
{
    /// <summary>
    /// 极简文本输入对话框：用于输入预设名称。
    /// </summary>
    public class Dialog_InputName : Window
    {
        private readonly string title;
        private readonly Action<string> onConfirm;
        private string input = "";

        public override Vector2 InitialSize
        {
            get { return new Vector2(420f, 170f); }
        }

        public Dialog_InputName(string title, Action<string> onConfirm)
        {
            this.title = title;
            this.onConfirm = onConfirm;
            doCloseX = true;
            absorbInputAroundWindow = true;
            closeOnCancel = true;
        }

        public override void DoWindowContents(Rect rect)
        {
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0f, 0f, rect.width, 30f), title);
            input = Widgets.TextField(new Rect(0f, 38f, rect.width, 32f), input) ?? "";

            float y = rect.height - 40f;
            if (Widgets.ButtonText(new Rect(0f, y, rect.width / 2f - 10f, 35f), "OPR.OK".Translate()))
            {
                if (!input.NullOrEmpty())
                {
                    onConfirm(input);
                    Close();
                }
            }
            if (Widgets.ButtonText(new Rect(rect.width / 2f + 10f, y, rect.width / 2f - 10f, 35f), "OPR.Cancel".Translate()))
            {
                Close();
            }
        }
    }
}
