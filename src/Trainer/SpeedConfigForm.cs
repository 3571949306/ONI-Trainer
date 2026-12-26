using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer
{
    public sealed class SpeedConfigForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, ACC = 0x36D6A4, ACC_HOV = 0x59E5B8;
        const int BTN = 0x2A3140, BTN_HOV = 0x394357, TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A;

        readonly Action<bool> _onApplyMapping;
        readonly Font _fontReg = new Font("Microsoft YaHei UI", 8.75F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 8.75F, FontStyle.Bold);
        readonly Font _fontChip = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Bold);

        UiCheck _chkEnabled;
        bool _suppressEvents;
        readonly Button[,] _slotBtns = new Button[4, 13]; // [slot 0=pause,1=1x,2=2x,3=3x][valIdx 0=pause,1..12=1x..12x]

        public SpeedConfigForm(Action<bool> onApplyMapping)
        {
            _onApplyMapping = onApplyMapping;

            Text = "速度设置 · 原版速度替换";
            ClientSize = new Size(684, 396);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;

            BuildUI();
            DpiHelper.ScaleLayout(this);
            RefreshSelection();
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUI()
        {
            Panel top = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = C(CARD) };
            Panel bar = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = C(ACC) };
            top.Controls.Add(bar);
            top.Controls.Add(new Label
            {
                Text = "速度设置 · 原版速度替换",
                Font = new Font("Microsoft YaHei UI", 11.5F, FontStyle.Bold),
                ForeColor = C(ACC),
                BackColor = Color.Transparent,
                Location = new Point(16, 9),
                Size = new Size(280, 26)
            });
            top.Controls.Add(new Label
            {
                Text = "替换游戏左上角 暂停 / 1× / 2× / 3×",
                Font = _fontReg,
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Location = new Point(310, 12),
                Size = new Size(356, 20),
                TextAlign = ContentAlignment.MiddleRight
            });

            UiCard gToggle = MakeCard("替换开关与快捷预设", 16, 50, 652, 92);
            _chkEnabled = new UiCheck
            {
                Text = "启用游戏原版速度替换（同步生效于左上角按钮、空格 / Tab 切速）",
                ForeColor = C(TXT),
                BackColor = C(CARD),
                Font = _fontBold,
                Location = new Point(14, 24),
                Size = new Size(620, 22),
                Checked = TrainerSettings.SpeedMapEnabled
            };
            _chkEnabled.CheckedChanged += delegate
            {
                if (_suppressEvents) return;
                TrainerSettings.SetSpeedMapping(
                    _chkEnabled.Checked,
                    TrainerSettings.SpeedMapPause,
                    TrainerSettings.SpeedMap1,
                    TrainerSettings.SpeedMap2,
                    TrainerSettings.SpeedMap3);
                RefreshSelection();
                if (_onApplyMapping != null) _onApplyMapping(true);
            };
            gToggle.Controls.Add(_chkEnabled);

            Button bVanilla = MakeBtn("原版默认 (停/1/2/3)", 14, 52, 168, 28, false);
            bVanilla.Click += delegate { ApplyPreset(false, 0f, 1f, 2f, 3f); };
            Button bFast = MakeBtn("常用提速 (停/1/3/6)", 192, 52, 168, 28, false);
            bFast.Click += delegate { ApplyPreset(true, 0f, 1f, 3f, 6f); };
            Button bTurbo = MakeBtn("极速推图 (停/2/6/12)", 370, 52, 174, 28, false);
            bTurbo.Click += delegate { ApplyPreset(true, 0f, 2f, 6f, 12f); };
            gToggle.Controls.Add(bVanilla);
            gToggle.Controls.Add(bFast);
            gToggle.Controls.Add(bTurbo);

            UiCard gRows = MakeCard("自定义各档位对应倍率（点击即保存并生效）", 16, 150, 652, 166);
            string[] rowLabels = new string[] { "原「暂停」", "原「1 倍速」", "原「2 倍速」", "原「3 倍速」" };
            for (int r = 0; r < 4; r++)
            {
                int y = 26 + r * 32;
                gRows.Controls.Add(new Label
                {
                    Text = rowLabels[r],
                    ForeColor = C(TXT),
                    BackColor = Color.Transparent,
                    Font = _fontBold,
                    Location = new Point(14, y + 3),
                    Size = new Size(88, 22),
                    TextAlign = ContentAlignment.MiddleLeft
                });

                int slotIdx = r;
                Button bPause = MakeChip("暂停", 106, y, 52, 26);
                bPause.Click += delegate { SetSlotValue(slotIdx, 0f); };
                _slotBtns[r, 0] = bPause;
                gRows.Controls.Add(bPause);

                for (int s = 1; s <= 12; s++)
                {
                    float spd = s;
                    Button bs = MakeChip(s.ToString(CultureInfo.InvariantCulture) + "×", 162 + (s - 1) * 40, y, 38, 26);
                    bs.Click += delegate { SetSlotValue(slotIdx, spd); };
                    _slotBtns[r, s] = bs;
                    gRows.Controls.Add(bs);
                }
            }

            Label tip = new Label
            {
                Text = "提示：即使将「原暂停」设为倍速，按 ESC 打开系统菜单时游戏仍会正常暂停；上方滑块与 1×~12× 按钮也可随时直接使用。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 8.25F),
                Location = new Point(16, 322),
                Size = new Size(652, 28)
            };

            Button bReset = MakeBtn("恢复原版默认", 16, 354, 134, 30, false);
            bReset.Click += delegate { ApplyPreset(false, 0f, 1f, 2f, 3f); };

            Button bClose = MakeBtn("关闭", 576, 354, 92, 30, true);
            bClose.Click += delegate { Close(); };

            Controls.Add(gToggle);
            Controls.Add(gRows);
            Controls.Add(tip);
            Controls.Add(bReset);
            Controls.Add(bClose);
            Controls.Add(top);
        }

        UiCard MakeCard(string title, int x, int y, int w, int h)
        {
            return new UiCard
            {
                Text = title,
                Location = new Point(x, y),
                Size = new Size(w, h),
                ForeColor = C(ACC),
                BackColor = C(CARD),
                Font = _fontBold
            };
        }

        Button MakeBtn(string text, int x, int y, int w, int h, bool accent)
        {
            UiButton b = new UiButton
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                Font = _fontBold,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = accent ? C(ACC_HOV) : C(BORDER);
            b.BackColor = accent ? C(ACC) : C(BTN);
            b.ForeColor = accent ? C(0x0E231C) : C(TXT);
            b.FlatAppearance.MouseOverBackColor = accent ? C(ACC_HOV) : C(BTN_HOV);
            return b;
        }

        Button MakeChip(string text, int x, int y, int w, int h)
        {
            Button b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = C(BTN),
                ForeColor = C(TXT),
                Font = _fontChip,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = C(BORDER);
            b.FlatAppearance.MouseOverBackColor = C(BTN_HOV);
            return b;
        }

        void ApplyPreset(bool enabled, float pauseSpd, float s1, float s2, float s3)
        {
            TrainerSettings.SetSpeedMapping(enabled, pauseSpd, s1, s2, s3);
            RefreshSelection();
            if (_onApplyMapping != null) _onApplyMapping(true);
        }

        void SetSlotValue(int slotIdx, float val)
        {
            float p = TrainerSettings.SpeedMapPause;
            float s1 = TrainerSettings.SpeedMap1;
            float s2 = TrainerSettings.SpeedMap2;
            float s3 = TrainerSettings.SpeedMap3;
            if (slotIdx == 0) p = val;
            else if (slotIdx == 1) s1 = val;
            else if (slotIdx == 2) s2 = val;
            else s3 = val;
            TrainerSettings.SetSpeedMapping(true, p, s1, s2, s3);
            RefreshSelection();
            if (_onApplyMapping != null) _onApplyMapping(true);
        }

        public void RefreshSelection()
        {
            _suppressEvents = true;
            try
            {
                if (_chkEnabled != null)
                    _chkEnabled.Checked = TrainerSettings.SpeedMapEnabled;
            }
            finally { _suppressEvents = false; }

            float[] cur = new float[]
            {
                TrainerSettings.SpeedMapPause,
                TrainerSettings.SpeedMap1,
                TrainerSettings.SpeedMap2,
                TrainerSettings.SpeedMap3
            };
            for (int r = 0; r < 4; r++)
            {
                int activeIdx = cur[r] <= 0.05f ? 0 : Math.Max(1, Math.Min(12, (int)Math.Round(cur[r])));
                for (int s = 0; s <= 12; s++)
                {
                    Button b = _slotBtns[r, s];
                    if (b == null) continue;
                    bool on = (s == activeIdx);
                    b.BackColor = C(on ? ACC : BTN);
                    b.ForeColor = C(on ? 0x0E231C : TXT);
                    b.FlatAppearance.BorderColor = C(on ? ACC_HOV : BORDER);
                    b.FlatAppearance.MouseOverBackColor = C(on ? ACC_HOV : BTN_HOV);
                }
            }
        }
    }
}
