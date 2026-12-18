using System;
using System.Drawing;
using System.Windows.Forms;

namespace ONITrainer.Ui
{
    // 危险操作统一确认框（批A · A8）。
    // 自绘深色卡片：标题 + 说明 + 危险后果行 + [取消][继续]。
    // 默认焦点在「取消」，Esc 也等于取消；危险按钮用红色，回车不会误继续。
    public class ConfirmDialog : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, BTN = 0x2A3140, BTN_HOV = 0x394357;
        const int TXT = 0xF2F5F8, SUB = 0x99A3B2, ERR = 0xF0747B, BORDER = 0x343C4A;

        readonly Font _fontTitle = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold);
        readonly Font _fontMsg = new Font("Microsoft YaHei UI", 9F);
        readonly Font _fontDanger = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        readonly Font _fontBtn = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);

        Button _btnCancel;
        Button _btnContinue;

        public ConfirmDialog(string title, string message, string danger, string continueText)
        {
            string t = string.IsNullOrEmpty(title) ? TrainerL10n.T("请确认", "Confirm") : TrainerL10n.Translate(title);
            string m = string.IsNullOrEmpty(message) ? "" : TrainerL10n.Translate(message.Trim());
            string d = string.IsNullOrEmpty(danger) ? "" : TrainerL10n.Translate(danger.Trim());
            string c = string.IsNullOrEmpty(continueText) ? TrainerL10n.T("继续", "Continue") : TrainerL10n.Translate(continueText);

            Text = TrainerL10n.T("请确认 · ONI 修改器", "Confirm · ONI-Trainer");
            BackColor = C(BG);
            Font = _fontMsg;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;

            const int clientW = 460;
            const int padX = 20;
            const int innerW = clientW - padX * 2;
            const int titleH = 28;

            int msgH = MeasureHeight(m, _fontMsg, innerW);
            int dangerH = d.Length == 0 ? 0 : MeasureHeight(d, _fontDanger, innerW) + 4;
            int buttonH = 34;
            int clientH = 18 + titleH + 8 + msgH + (dangerH > 0 ? 14 : 0) + dangerH + 18 + buttonH + 18;

            UiCard card = new UiCard
            {
                Dock = DockStyle.Fill,
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT),
                Radius = 10
            };

            card.Controls.Add(new Label
            {
                Text = t,
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontTitle,
                Location = new Point(padX, 16),
                Size = new Size(innerW, titleH),
                AutoEllipsis = true
            });

            card.Controls.Add(new Label
            {
                Text = m,
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontMsg,
                Location = new Point(padX, 16 + titleH + 8),
                Size = new Size(innerW, msgH)
            });

            int y = 16 + titleH + 8 + msgH;
            if (dangerH > 0)
            {
                y += 14;
                card.Controls.Add(new Label
                {
                    Text = TrainerL10n.T("注意：", "Warning: ") + d,
                    ForeColor = C(ERR),
                    BackColor = Color.Transparent,
                    Font = _fontDanger,
                    Location = new Point(padX, y),
                    Size = new Size(innerW, dangerH)
                });
                y += dangerH;
            }

            int btnY = clientH - 18 - buttonH;
            _btnContinue = new UiButton
            {
                Text = c,
                Location = new Point(clientW - padX - 108, btnY),
                Size = new Size(108, buttonH),
                Font = _fontBtn,
                Cursor = Cursors.Hand
            };
            _btnContinue.FlatAppearance.BorderSize = 1;
            _btnContinue.FlatAppearance.BorderColor = C(0xF7A0A5);
            _btnContinue.FlatAppearance.MouseOverBackColor = C(0xFF8B91);
            _btnContinue.BackColor = C(ERR);
            _btnContinue.ForeColor = C(0x2A0D10);
            _btnContinue.Click += (s, e) =>
            {
                DialogResult = DialogResult.OK;
                Close();
            };

            _btnCancel = new UiButton
            {
                Text = TrainerL10n.T("取消", "Cancel"),
                Location = new Point(clientW - padX - 108 - 12 - 108, btnY),
                Size = new Size(108, buttonH),
                Font = _fontBtn,
                Cursor = Cursors.Hand,
                DialogResult = DialogResult.Cancel
            };
            _btnCancel.FlatAppearance.BorderSize = 1;
            _btnCancel.FlatAppearance.BorderColor = C(BORDER);
            _btnCancel.FlatAppearance.MouseOverBackColor = C(BTN_HOV);
            _btnCancel.BackColor = C(BTN);
            _btnCancel.ForeColor = C(TXT);

            card.Controls.Add(_btnContinue);
            card.Controls.Add(_btnCancel);
            Controls.Add(card);

            CancelButton = _btnCancel;
            ClientSize = new Size(clientW, clientH);
            MinimumSize = Size;

            DpiHelper.ScaleLayout(this);
        }

        // 便捷调用：返回 true = 用户点「继续」；false = 取消/Esc/关闭。
        public static bool Show(IWin32Window owner, string title, string message, string danger, string continueText)
        {
            using (ConfirmDialog dlg = new ConfirmDialog(title, message, danger, continueText))
                return dlg.ShowDialog(owner) == DialogResult.OK;
        }

        public static bool Show(IWin32Window owner, string title, string message, string danger)
        {
            return Show(owner, title, message, danger, TrainerL10n.T("继续", "Continue"));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // 默认焦点=取消（防误触：危险操作永远不会成为默认按钮）
            if (_btnCancel != null) _btnCancel.Focus();
        }

        static int MeasureHeight(string text, Font font, int width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            Size sz = TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return Math.Max(font.Height + 2, sz.Height + 4);
        }

        Color C(int rgb)
        {
            return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }
    }
}
