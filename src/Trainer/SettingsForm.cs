using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer
{
    public class SettingsForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, ACC = 0x36D6A4, ACC_HOV = 0x59E5B8;
        const int BTN = 0x323642, BTN_HOV = 0x3E4352, WARN = 0xF2C45B, TXT = 0xF2F5F8, SUB = 0x99A3B2;

        readonly Font _fontReg = new Font("Microsoft YaHei UI", 9F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        readonly Action _onRequestAppExit;
        readonly Action _onShowGuide;
        readonly ToolTip _tip = new ToolTip();

        ComboBox _cmbLanguage;
        CheckBox _chkAdvanced;
        CheckBox _chkEnableHotkeys;
        CheckBox _chkToast;
        CheckBox _chkBackup;
        CheckBox _chkOverlay;
        NumericUpDown _numIdleOpacity, _numHoverOpacity;
        CheckBox _chkAutoFade, _chkHideOutside;
        CheckBox _chkAutoUpdate;
        Button _btnCheckUpdate;
        volatile bool _checkingUpdate;

        readonly int[] _hotkeys;
        readonly Button[] _hkButtons = new Button[6];
        int _capturingIndex = -1;

        static readonly string[] _hkNames = new string[]
        {
            "一键解锁全部科技：",
            "全部复制人 +1 技能点：",
            "全员满级（全部精通）：",
            "鼠标位置刷资源：",
            "解锁选中科技前置路径：",
            "打开单个复制人技能编辑器："
        };

        public SettingsForm(Action onRequestAppExit = null, Action onShowGuide = null)
        {
            _onRequestAppExit = onRequestAppExit;
            _onShowGuide = onShowGuide;
            _hotkeys = TrainerSettings.GetHotkeys();

            Text = "设置与关于  ·  ONI Trainer";
            ClientSize = new Size(560, 680);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            BackColor = C(BG);
            Font = _fontReg;

            BuildUI();
            DpiHelper.ScaleLayout(this);
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUI()
        {
            Panel top = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = C(CARD) };
            top.Controls.Add(new Label
            {
                Text = "功能、更新与关于",
                Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold),
                ForeColor = C(ACC),
                Location = new Point(16, 9),
                Size = new Size(248, 26)
            });
            top.Controls.Add(new Label
            {
                Text = "语言 / Language:",
                Font = _fontReg,
                ForeColor = C(SUB),
                Location = new Point(268, 12),
                Size = new Size(134, 20),
                TextAlign = ContentAlignment.MiddleRight
            });
            _cmbLanguage = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(408, 9),
                Size = new Size(136, 24),
                BackColor = C(0x252B36),
                ForeColor = C(TXT),
                Font = _fontReg
            };
            _cmbLanguage.Items.Add("简体中文");
            _cmbLanguage.Items.Add("English");
            _cmbLanguage.SelectedIndex = TrainerSettings.IsEnglish ? 1 : 0;
            top.Controls.Add(_cmbLanguage);

            // 1. 高级功能开关
            GroupBox grpAdv = new GroupBox
            {
                Text = "01  高级功能开关",
                Location = new Point(16, 50),
                Size = new Size(528, 112),
                ForeColor = C(ACC),
                BackColor = C(BG),
                Font = _fontBold
            };

            _chkAdvanced = new CheckBox
            {
                Text = "启用高级功能（开局喷泉筛选规则 + 地图纯元素/温度图层）",
                ForeColor = C(TXT),
                Font = _fontBold,
                Location = new Point(14, 20),
                Size = new Size(498, 22),
                Checked = TrainerSettings.AdvancedMode
            };
            grpAdv.Controls.Add(_chkAdvanced);

            grpAdv.Controls.Add(new Label
            {
                Text = "关闭（默认）：保持开局种子筛选界面简洁，保留「交互式地图预览 + 间歇泉/火山清单」。",
                ForeColor = C(SUB),
                Font = _fontReg,
                Location = new Point(18, 45),
                Size = new Size(494, 20)
            });

            grpAdv.Controls.Add(new Label
            {
                Text = "开启：解锁「按间歇泉/火山数量、距离、产率与 S-A-B-C 评级多进程筛选」及\r\n" +
                       "  地图预览的「纯元素色 / 温度热力图切换与分类标注过滤」。",
                ForeColor = C(0xBFD8CF),
                Font = _fontReg,
                Location = new Point(18, 66),
                Size = new Size(494, 40)
            });

            // 2. 全局快捷键配置
            GroupBox grpHk = new GroupBox
            {
                Text = "02  全局快捷键",
                Location = new Point(16, 170),
                Size = new Size(528, 188),
                ForeColor = C(ACC),
                BackColor = C(BG),
                Font = _fontBold
            };

            _chkEnableHotkeys = new CheckBox
            {
                Text = "启用全局快捷键",
                ForeColor = C(TXT),
                Font = _fontBold,
                Location = new Point(14, 22),
                Size = new Size(160, 22),
                Checked = TrainerSettings.EnableHotkeys
            };
            _chkEnableHotkeys.CheckedChanged += (s, e) =>
            {
                CancelCapture();
                UpdateHotkeyButtonStates();
            };
            grpHk.Controls.Add(_chkEnableHotkeys);

            grpHk.Controls.Add(new Label
            {
                Text = "点击按钮后按下新键；Delete/Backspace 禁用，Esc 取消",
                ForeColor = C(SUB),
                Font = new Font("Microsoft YaHei UI", 8.25F),
                Location = new Point(180, 24),
                Size = new Size(334, 20)
            });

            for (int i = 0; i < 6; i++)
            {
                int col = i % 2;
                int row = i / 2;
                int x = 14 + col * 256;
                int y = 50 + row * 34;

                grpHk.Controls.Add(new Label
                {
                    Text = _hkNames[i],
                    ForeColor = C(TXT),
                    Font = _fontReg,
                    Location = new Point(x, y + 5),
                    Size = new Size(166, 20)
                });

                int idx = i;
                Button b = new Button
                {
                    Location = new Point(x + 168, y),
                    Size = new Size(78, 28),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = C(BTN),
                    ForeColor = C(TXT),
                    Font = _fontBold,
                    Cursor = Cursors.Hand
                };
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = C(BTN_HOV);
                b.Click += (s, e) => BeginCapture(idx);
                _hkButtons[i] = b;
                grpHk.Controls.Add(b);
            }

            Button btnResetHk = new Button
            {
                Text = "恢复默认 (F5 - F10)",
                Location = new Point(14, 152),
                Size = new Size(164, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = C(BTN),
                ForeColor = C(TXT),
                Font = _fontReg,
                Cursor = Cursors.Hand
            };
            btnResetHk.FlatAppearance.BorderSize = 0;
            btnResetHk.FlatAppearance.MouseOverBackColor = C(BTN_HOV);
            btnResetHk.Click += (s, e) =>
            {
                if (!ConfirmDialog.Show(this,
                    TrainerL10n.T("恢复默认热键", "Reset Default Hotkeys"),
                    TrainerL10n.T("将把 6 个全局快捷键全部改回 F5–F10。", "Reset all 6 global hotkeys back to F5-F10."),
                    TrainerL10n.T("当前自定义的热键会被覆盖（点「保存」后才会写入配置文件）。", "Your custom hotkeys will be overwritten once you click Save."),
                    TrainerL10n.T("恢复默认", "Reset")))
                    return;
                CancelCapture();
                for (int i = 0; i < 6; i++)
                    _hotkeys[i] = TrainerSettings.DefaultHotkeys[i];
                RefreshHotkeyButtons();
            };
            grpHk.Controls.Add(btnResetHk);

            // 3. 实用体验与更新
            GroupBox grpUx = new GroupBox
            {
                Text = "03  实用体验、存档保护与更新",
                Location = new Point(16, 366),
                Size = new Size(528, 176),
                ForeColor = C(ACC),
                BackColor = C(BG),
                Font = _fontBold
            };

            _chkToast = new CheckBox
            {
                Text = "游戏内浮动提示（使用快捷键或一键功能时在屏幕中弹窗提醒）",
                ForeColor = C(TXT),
                Font = _fontReg,
                Location = new Point(14, 22),
                Size = new Size(500, 22),
                Checked = TrainerSettings.ShowInGameToast
            };
            grpUx.Controls.Add(_chkToast);

            _chkBackup = new CheckBox
            {
                Text = "每次加载存档首次执行修改前，自动备份当前 .sav 为 .bak",
                ForeColor = C(TXT),
                Font = _fontReg,
                Location = new Point(14, 50),
                Size = new Size(500, 22),
                Checked = TrainerSettings.AutoBackupSave
            };
            grpUx.Controls.Add(_chkBackup);

            _chkOverlay = new CheckBox
            {
                Text = "启用迷你高透明浮窗（Alt+~ 显隐，Alt+Z 展开，Ctrl+Alt+~ 穿透，Alt+1/2/3 倍速）",
                ForeColor = C(TXT),
                Font = _fontReg,
                Location = new Point(14, 78),
                Size = new Size(506, 22),
                Checked = TrainerSettings.OverlayEnabled
            };
            grpUx.Controls.Add(_chkOverlay);

            grpUx.Controls.Add(new Label
            {
                Text = "待机%",
                ForeColor = C(SUB),
                Font = _fontReg,
                Location = new Point(32, 109),
                Size = new Size(44, 20)
            });
            _numIdleOpacity = new NumericUpDown
            {
                Minimum = 15M,
                Maximum = 90M,
                Value = Math.Max(15, Math.Min(90, TrainerSettings.OverlayIdleOpacity)),
                Location = new Point(78, 106),
                Size = new Size(52, 23),
                BackColor = C(CARD),
                ForeColor = C(TXT),
                Font = _fontReg
            };
            grpUx.Controls.Add(_numIdleOpacity);

            grpUx.Controls.Add(new Label
            {
                Text = "悬停%",
                ForeColor = C(SUB),
                Font = _fontReg,
                Location = new Point(140, 109),
                Size = new Size(44, 20)
            });
            _numHoverOpacity = new NumericUpDown
            {
                Minimum = 45M,
                Maximum = 98M,
                Value = Math.Max(45, Math.Min(98, TrainerSettings.OverlayHoverOpacity)),
                Location = new Point(186, 106),
                Size = new Size(52, 23),
                BackColor = C(CARD),
                ForeColor = C(TXT),
                Font = _fontReg
            };
            grpUx.Controls.Add(_numHoverOpacity);

            _chkAutoFade = new CheckBox
            {
                Text = "悬停渐显",
                ForeColor = C(TXT),
                Font = _fontReg,
                Location = new Point(252, 107),
                Size = new Size(92, 22),
                Checked = TrainerSettings.OverlayAutoFade
            };
            grpUx.Controls.Add(_chkAutoFade);

            _chkHideOutside = new CheckBox
            {
                Text = "切出游戏隐藏",
                ForeColor = C(TXT),
                Font = _fontReg,
                Location = new Point(352, 107),
                Size = new Size(124, 22),
                Checked = TrainerSettings.OverlayHideOutsideGame
            };
            grpUx.Controls.Add(_chkHideOutside);

            _chkAutoUpdate = new CheckBox
            {
                Text = "启动时自动检查 GitHub 发布更新（默认关闭）",
                ForeColor = C(TXT),
                Font = _fontReg,
                Location = new Point(14, 138),
                Size = new Size(372, 22),
                Checked = TrainerSettings.AutoCheckUpdate
            };
            grpUx.Controls.Add(_chkAutoUpdate);

            _btnCheckUpdate = new Button
            {
                Text = "立即检查更新",
                Location = new Point(396, 135),
                Size = new Size(118, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = C(BTN),
                ForeColor = C(TXT),
                Font = _fontReg,
                Cursor = Cursors.Hand
            };
            _btnCheckUpdate.FlatAppearance.BorderSize = 0;
            _btnCheckUpdate.FlatAppearance.MouseOverBackColor = C(BTN_HOV);
            _btnCheckUpdate.Click += (s, e) => CheckUpdateManual();
            grpUx.Controls.Add(_btnCheckUpdate);

            // 4. 关于
            GroupBox grpAbout = new GroupBox
            {
                Text = "04  关于",
                Location = new Point(16, 550),
                Size = new Size(528, 74),
                ForeColor = C(ACC),
                BackColor = C(BG),
                Font = _fontBold
            };

            grpAbout.Controls.Add(new Label
            {
                Text = TrainerL10n.T(
                    "ONI 修改器  " + AppUpdater.GetCurrentVersionDisplay() + "  ·  独立单文件外部修改器（不装 Mod、不改游戏文件）",
                    "ONI-Trainer  " + AppUpdater.GetCurrentVersionDisplay() + "  ·  Portable Standalone Trainer (No Mod · Game Files Untouched)"),
                ForeColor = C(TXT),
                Font = _fontReg,
                Location = new Point(14, 22),
                Size = new Size(500, 20)
            });

            grpAbout.Controls.Add(new Label
            {
                Text = "开源仓库：",
                ForeColor = C(SUB),
                Font = _fontReg,
                Location = new Point(14, 48),
                Size = new Size(68, 20)
            });

            LinkLabel lnkRepo = new LinkLabel
            {
                Text = AppUpdater.RepoUrl,
                Location = new Point(82, 48),
                Size = new Size(432, 20),
                Font = _fontReg,
                LinkColor = C(ACC),
                ActiveLinkColor = C(ACC_HOV),
                VisitedLinkColor = C(ACC),
                LinkBehavior = LinkBehavior.HoverUnderline
            };
            lnkRepo.LinkClicked += (s, e) => AppUpdater.OpenUrl(AppUpdater.RepoUrl);
            grpAbout.Controls.Add(lnkRepo);

            // 底部按钮
            Button btnOpenLog = new Button
            {
                Text = "打开日志目录",
                Location = new Point(16, 634),
                Size = new Size(120, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = C(BTN),
                ForeColor = C(TXT),
                Font = _fontReg,
                Cursor = Cursors.Hand
            };
            btnOpenLog.FlatAppearance.BorderSize = 0;
            btnOpenLog.FlatAppearance.MouseOverBackColor = C(BTN_HOV);
            btnOpenLog.Click += (s, e) => OpenLogDir();

            Button btnGuide = new Button
            {
                Text = "功能引导",
                Location = new Point(144, 634),
                Size = new Size(110, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = C(BTN),
                ForeColor = C(TXT),
                Font = _fontReg,
                Cursor = Cursors.Hand,
                Visible = (_onShowGuide != null)
            };
            btnGuide.FlatAppearance.BorderSize = 0;
            btnGuide.FlatAppearance.MouseOverBackColor = C(BTN_HOV);
            btnGuide.Click += (s, e) =>
            {
                Action cb = _onShowGuide;
                DialogResult = DialogResult.Cancel;
                Close();
                if (cb != null) cb();
            };

            Button btnSave = new Button
            {
                Text = "保存",
                Location = new Point(348, 634),
                Size = new Size(94, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = C(ACC),
                ForeColor = C(0x0E231C),
                Font = _fontBold,
                Cursor = Cursors.Hand
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.FlatAppearance.MouseOverBackColor = C(ACC_HOV);
            btnSave.Click += (s, e) =>
            {
                CancelCapture();
                string chosenLang = (_cmbLanguage != null && _cmbLanguage.SelectedIndex == 1) ? "en" : "zh";
                TrainerSettings.SetLanguage(chosenLang);
                TrainerSettings.SetOverlayAppearance(
                    (int)_numIdleOpacity.Value,
                    (int)_numHoverOpacity.Value,
                    _chkAutoFade.Checked,
                    TrainerSettings.OverlayAutoCollapse,
                    _chkHideOutside.Checked);
                TrainerSettings.SaveAll(
                    _chkAdvanced.Checked,
                    _chkEnableHotkeys.Checked,
                    _hotkeys,
                    _chkToast.Checked,
                    _chkBackup.Checked,
                    _chkAutoUpdate.Checked,
                    _chkOverlay.Checked);
                DialogResult = DialogResult.OK;
                Close();
            };

            Button btnCancel = new Button
            {
                Text = "取消",
                Location = new Point(450, 634),
                Size = new Size(94, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = C(BTN),
                ForeColor = C(TXT),
                Font = _fontBold,
                Cursor = Cursors.Hand
            };
            btnCancel.FlatAppearance.BorderSize = 0;
            btnCancel.FlatAppearance.MouseOverBackColor = C(BTN_HOV);
            btnCancel.Click += (s, e) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };

            Controls.Add(grpAdv);
            Controls.Add(grpHk);
            Controls.Add(grpUx);
            Controls.Add(grpAbout);
            Controls.Add(btnOpenLog);
            Controls.Add(btnGuide);
            Controls.Add(btnSave);
            Controls.Add(btnCancel);
            Controls.Add(top);

            RefreshHotkeyButtons();
            UpdateHotkeyButtonStates();
        }

        void CheckUpdateManual()
        {
            if (_checkingUpdate) return;
            _checkingUpdate = true;
            _btnCheckUpdate.Enabled = false;
            _btnCheckUpdate.Text = TrainerL10n.T("检查中…", "Checking...");

            Thread t = new Thread(() =>
            {
                UpdateCheckResult res = AppUpdater.CheckLatest(10000);
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (IsDisposed) return;
                        _checkingUpdate = false;
                        _btnCheckUpdate.Enabled = true;
                        _btnCheckUpdate.Text = TrainerL10n.T("立即检查更新", "Check Updates");

                        if (!res.Success)
                        {
                            string human = UiMessage.Humanize(res.Error);
                            if (_tip != null)
                                _tip.SetToolTip(_btnCheckUpdate, UiMessage.Detail(res.Error));
                            AppendUiDetail("检查更新失败", res.Error, human);
                            DialogResult ans = MessageBox.Show(
                                this,
                                human + TrainerL10n.T("\r\n\r\n是否打开 GitHub 发布页手动查看？", "\r\n\r\nOpen the GitHub Releases page manually?"),
                                TrainerL10n.T("检查更新", "Check for Updates"),
                                MessageBoxButtons.YesNo,
                                MessageBoxIcon.Warning);
                            if (ans == DialogResult.Yes)
                                AppUpdater.OpenUrl(res.HtmlUrl ?? AppUpdater.ReleasesUrl);
                            return;
                        }

                        if (!res.HasUpdate)
                        {
                            MessageBox.Show(
                                this,
                                TrainerL10n.T(
                                    "当前已是最新版本！\r\n当前版本：" + AppUpdater.FormatVersion(res.CurrentVersion) + "\r\n仓库最新：" + (res.LatestTag ?? ""),
                                    "You are already on the latest version!\r\nCurrent: " + AppUpdater.FormatVersion(res.CurrentVersion) + "\r\nLatest: " + (res.LatestTag ?? "")),
                                TrainerL10n.T("检查更新", "Check for Updates"),
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                            return;
                        }

                        using (UpdateDialog dlg = new UpdateDialog(res, TriggerExitForUpdate))
                        {
                            dlg.ShowDialog(this);
                            if (dlg.UpdateStarted)
                                Close();
                        }
                    }));
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void TriggerExitForUpdate()
        {
            DialogResult = DialogResult.Cancel;
            if (_onRequestAppExit != null)
                _onRequestAppExit();
        }

        void BeginCapture(int idx)
        {
            if (!_chkEnableHotkeys.Checked) return;
            _capturingIndex = idx;
            RefreshHotkeyButtons();
        }

        void CancelCapture()
        {
            if (_capturingIndex >= 0)
            {
                _capturingIndex = -1;
                RefreshHotkeyButtons();
            }
        }

        void RefreshHotkeyButtons()
        {
            for (int i = 0; i < 6; i++)
            {
                Button b = _hkButtons[i];
                if (b == null) continue;
                if (i == _capturingIndex)
                {
                    b.Text = TrainerL10n.T("请按键…", "Press key...");
                    b.BackColor = C(WARN);
                    b.ForeColor = C(0x1E1400);
                }
                else
                {
                    b.Text = TrainerSettings.FormatVkName(_hotkeys[i]);
                    b.BackColor = C(BTN);
                    b.ForeColor = _hotkeys[i] > 0 ? C(TXT) : C(SUB);
                }
            }
        }

        void UpdateHotkeyButtonStates()
        {
            bool en = _chkEnableHotkeys.Checked;
            for (int i = 0; i < 6; i++)
            {
                if (_hkButtons[i] != null) _hkButtons[i].Enabled = en;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_capturingIndex >= 0)
            {
                Keys key = keyData & Keys.KeyCode;
                if (key == Keys.ShiftKey || key == Keys.ControlKey || key == Keys.Menu ||
                    key == Keys.LShiftKey || key == Keys.RShiftKey ||
                    key == Keys.LControlKey || key == Keys.RControlKey ||
                    key == Keys.LMenu || key == Keys.RMenu ||
                    key == Keys.LWin || key == Keys.RWin)
                {
                    return true;
                }
                if (key == Keys.Escape)
                {
                    CancelCapture();
                    return true;
                }
                if (key == Keys.Delete || key == Keys.Back)
                {
                    _hotkeys[_capturingIndex] = 0;
                    _capturingIndex = -1;
                    RefreshHotkeyButtons();
                    return true;
                }
                int vk = (int)key;
                if (vk > 0 && vk <= 254)
                {
                    _hotkeys[_capturingIndex] = vk;
                    _capturingIndex = -1;
                    RefreshHotkeyButtons();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void OpenLogDir()
        {
            try
            {
                string dir = Bridge.RuntimeDir;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", dir);
            }
            catch (Exception ex)
            {
                string human = UiMessage.Humanize(ex.Message);
                AppendUiDetail("打开日志目录失败", ex.Message, human);
                MessageBox.Show(this, human, TrainerL10n.T("无法打开日志目录", "Cannot Open Log Folder"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // 批A·A2：纯 UI 展示层的详情落盘（原始串只进上屏 tooltip / trainer.log，不直接弹给用户）
        static void AppendUiDetail(string context, string raw, string human)
        {
            try
            {
                string dir = Bridge.RuntimeDir;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "trainer.log"),
                    "[" + DateTime.Now.ToString("HH:mm:ss") + "] [详情] " + context + "：" + UiMessage.Detail(raw) +
                    "（人话：" + human + "）\r\n");
            }
            catch { }
        }
    }
}
