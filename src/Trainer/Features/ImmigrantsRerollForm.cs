using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · M1-③：移民候选重抽（三步隔离：预览 -> 重抽 -> 确认替换）
    internal sealed class ImmigrantsRerollForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, CARD2 = 0x20242E, INPUT = 0x252B36;
        const int ACC = 0x36D6A4, ACC_BG = 0x173B33, ACC_BD = 0x2A6B59, ACC_DARK = 0x0E231C;
        const int TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A;
        const int WARN = 0xF2C45B, WARN_BG = 0x362D16, WARN_BD = 0x7A5F22, ERR = 0xF0747B;

        readonly ImmigrantsService _service;
        readonly Action<string> _log;
        readonly Font _fontReg = new Font("Microsoft YaHei UI", 9F);
        readonly Font _fontSmall = new Font("Microsoft YaHei UI", 8.5F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        readonly Font _fontCardTitle = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);

        UiBadge _badgePod, _badgeStaged;
        UiButton _btnActivatePod, _btnRefresh, _btnRerollAll, _btnDiscardAll, _btnCommitAll;
        Label _lblHint, _lblFooterNote;
        Panel _cardsHost;

        ImmigrantScreenState _state;
        readonly List<SkillGroupDto> _skillGroups = new List<SkillGroupDto>();
        readonly Dictionary<int, string> _slotModelSel = new Dictionary<int, string>();
        readonly Dictionary<int, string> _slotAptSel = new Dictionary<int, string>();
        bool _busy;

        sealed class AptChoice
        {
            public string Id = "";
            public string Label = "";
            public override string ToString() { return Label; }
        }

        sealed class ModelChoice
        {
            public string Value = "auto";
            public string Label = "";
            public override string ToString() { return Label; }
        }

        public ImmigrantsRerollForm(ImmigrantsService service, Action<string> log)
        {
            _service = service;
            _log = log;

            Text = "移民候选重抽 · 工坊功能";
            ClientSize = new Size(920, 620);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;

            BuildUi();
            DpiHelper.ScaleLayout(this);
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUi()
        {
            UiCard gTop = new UiCard
            {
                Text = "",
                Location = new Point(16, 12),
                Size = new Size(888, 76),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };

            gTop.Controls.Add(new Label
            {
                Text = "打印舱状态",
                ForeColor = C(TXT),
                BackColor = Color.Transparent,
                Font = _fontBold,
                Location = new Point(14, 15),
                Size = new Size(78, 22)
            });

            _badgePod = new UiBadge
            {
                Text = "● 等待读取…",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = _fontSmall,
                Location = new Point(96, 12),
                Size = new Size(240, 28)
            };
            gTop.Controls.Add(_badgePod);

            _btnActivatePod = Btn("立即激活打印舱", 346, 11, 136, 30, false);
            _btnActivatePod.Click += (s, e) => ActivatePod();
            gTop.Controls.Add(_btnActivatePod);

            _btnRefresh = Btn("刷新候选", 490, 11, 98, 30, false);
            _btnRefresh.Click += (s, e) => RefreshAll();
            gTop.Controls.Add(_btnRefresh);

            _badgeStaged = new UiBadge
            {
                Text = "已读 0 槽 · 0 槽待确认",
                ForeColor = C(SUB),
                BackColor = C(INPUT),
                BorderColor = C(BORDER),
                Font = _fontSmall,
                Location = new Point(646, 12),
                Size = new Size(228, 28)
            };
            gTop.Controls.Add(_badgeStaged);

            _lblHint = new Label
            {
                Text = "提示：点「重抽预览」只暂存新小人，不会改游戏；满意后再点下方「确认替换到游戏」。",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(14, 47),
                Size = new Size(860, 22),
                AutoEllipsis = true
            };
            gTop.Controls.Add(_lblHint);
            Controls.Add(gTop);

            _cardsHost = new Panel
            {
                Location = new Point(16, 96),
                Size = new Size(888, 448),
                BackColor = C(BG),
                AutoScroll = true
            };
            Controls.Add(_cardsHost);

            UiCard gBot = new UiCard
            {
                Text = "",
                Location = new Point(16, 554),
                Size = new Size(888, 54),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };

            _btnRerollAll = Btn("全部重抽预览", 12, 10, 130, 34, false);
            _btnRerollAll.Click += (s, e) => RerollAll();
            gBot.Controls.Add(_btnRerollAll);

            _btnDiscardAll = Btn("放弃暂存", 150, 10, 102, 34, false);
            _btnDiscardAll.Click += (s, e) => DiscardSlot("ALL");
            gBot.Controls.Add(_btnDiscardAll);

            _lblFooterNote = new Label
            {
                Text = "仅点击「确认替换」后才写入游戏",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(262, 16),
                Size = new Size(316, 22),
                AutoEllipsis = true
            };
            gBot.Controls.Add(_lblFooterNote);

            _btnCommitAll = Btn("确认替换到游戏", 588, 10, 188, 34, true);
            _btnCommitAll.Click += (s, e) => CommitSlot("ALL");
            gBot.Controls.Add(_btnCommitAll);

            UiButton btnClose = Btn("关闭", 784, 10, 92, 34, false);
            btnClose.Click += (s, e) => Close();
            gBot.Controls.Add(btnClose);
            Controls.Add(gBot);

            RenderEmptyPlaceholder("正在读取打印舱状态…", false);
        }

        UiButton Btn(string t, int x, int y, int w, int h, bool accent)
        {
            UiButton b = new UiButton
            {
                Text = t,
                Location = new Point(x, y),
                Size = new Size(w, h),
                Font = _fontBold,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = accent ? C(0x59E5B8) : C(BORDER);
            b.BackColor = accent ? C(ACC) : C(0x2A3140);
            b.ForeColor = accent ? C(ACC_DARK) : C(TXT);
            return b;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RefreshAll();
        }

        void PostUi(Action act)
        {
            if (act == null || IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) BeginInvoke(act);
                else act();
            }
            catch { }
        }

        void RefreshAll()
        {
            if (_busy || _service == null) return;
            SetBusy(true, "读取中…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                List<SkillGroupDto> sgs = _service.GetSkillGroups(out err);
                ImmigrantScreenState st;
                _service.QueryState(out st, out err);
                PostUi(delegate
                {
                    if (sgs != null && sgs.Count > 0)
                    {
                        _skillGroups.Clear();
                        _skillGroups.AddRange(sgs);
                    }
                    _state = st;
                    SetBusy(false, null);
                    RenderState(err);
                });
            });
        }

        void ActivatePod()
        {
            if (_busy || _service == null) return;
            SetBusy(true, "激活打印舱…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                bool ok = _service.ActivatePodNow(out err);
                if (ok) Thread.Sleep(150);
                ImmigrantScreenState st;
                string qErr;
                _service.QueryState(out st, out qErr);
                PostUi(delegate
                {
                    _state = st;
                    SetBusy(false, null);
                    RenderState(ok ? qErr : err);
                    if (ok && _log != null) _log("[工坊] 已触发打印舱就绪（请在游戏内打开选人界面后刷新）");
                });
            });
        }

        void RerollSlot(int slotIdx)
        {
            if (_busy || _service == null) return;
            string modelArg = _slotModelSel.ContainsKey(slotIdx) ? _slotModelSel[slotIdx] : "auto";
            string aptArg = _slotAptSel.ContainsKey(slotIdx) ? _slotAptSel[slotIdx] : "";
            SetBusy(true, "生成预览…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                ImmigrantSlotDto updated = _service.RerollPreview(slotIdx, modelArg, aptArg, out err);
                ImmigrantScreenState st;
                string qErr;
                _service.QueryState(out st, out qErr);
                PostUi(delegate
                {
                    _state = st;
                    SetBusy(false, null);
                    RenderState(updated != null ? qErr : err);
                    if (updated != null && _log != null)
                        _log("[工坊] 已重抽预览槽位 " + (slotIdx + 1) + "：" + updated.Name + "（尚未写入游戏）");
                });
            });
        }

        void RerollAll()
        {
            if (_busy || _service == null || _state == null) return;
            List<int> charSlots = new List<int>();
            foreach (ImmigrantSlotDto s in _state.Slots)
                if (!s.IsPackage) charSlots.Add(s.Index);
            if (charSlots.Count == 0) return;

            Dictionary<int, string> models = new Dictionary<int, string>(_slotModelSel);
            Dictionary<int, string> apts = new Dictionary<int, string>(_slotAptSel);
            SetBusy(true, "批量生成预览…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string lastErr = null;
                for (int i = 0; i < charSlots.Count; i++)
                {
                    int idx = charSlots[i];
                    string m = models.ContainsKey(idx) ? models[idx] : "auto";
                    string a = apts.ContainsKey(idx) ? apts[idx] : "";
                    string e2;
                    if (_service.RerollPreview(idx, m, a, out e2) == null && !string.IsNullOrEmpty(e2))
                        lastErr = e2;
                }
                ImmigrantScreenState st;
                string qErr;
                _service.QueryState(out st, out qErr);
                PostUi(delegate
                {
                    _state = st;
                    SetBusy(false, null);
                    RenderState(lastErr ?? qErr);
                });
            });
        }

        void CommitSlot(string slotOrAll)
        {
            if (_busy || _service == null) return;
            SetBusy(true, "写入游戏中…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                int n = _service.Commit(slotOrAll, out err);
                ImmigrantScreenState st;
                string qErr;
                _service.QueryState(out st, out qErr);
                PostUi(delegate
                {
                    _state = st;
                    SetBusy(false, null);
                    RenderState(n >= 0 ? qErr : err);
                    if (n > 0 && _log != null) _log("[完成] 已将 " + n + " 个重抽候选写入游戏打印舱");
                });
            });
        }

        void DiscardSlot(string slotOrAll)
        {
            if (_busy || _service == null) return;
            SetBusy(true, "清理暂存…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                _service.Discard(slotOrAll, out err);
                ImmigrantScreenState st;
                string qErr;
                _service.QueryState(out st, out qErr);
                PostUi(delegate
                {
                    _state = st;
                    SetBusy(false, null);
                    RenderState(qErr ?? err);
                });
            });
        }

        void ReshufflePackage(int slotIdx)
        {
            if (_busy || _service == null) return;
            SetBusy(true, "重抽补给包…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                bool ok = _service.ReshufflePackage(slotIdx, out err);
                ImmigrantScreenState st;
                string qErr;
                _service.QueryState(out st, out qErr);
                PostUi(delegate
                {
                    _state = st;
                    SetBusy(false, null);
                    RenderState(ok ? qErr : err);
                });
            });
        }

        void SetBusy(bool busy, string msg)
        {
            _busy = busy;
            _btnActivatePod.Enabled = !busy;
            _btnRefresh.Enabled = !busy;
            if (busy && !string.IsNullOrEmpty(msg))
            {
                _lblHint.Text = msg;
                _lblHint.ForeColor = C(WARN);
            }
            UpdateFooterButtons();
        }

        void UpdateFooterButtons()
        {
            bool open = _state != null && _state.ScreenOpen;
            bool canWrite = _state != null && _state.CanWrite;
            int staged = _state != null ? _state.StagedCount : 0;
            bool hasChar = false;
            if (_state != null)
            {
                foreach (ImmigrantSlotDto s in _state.Slots)
                    if (!s.IsPackage) { hasChar = true; break; }
            }
            _btnRerollAll.Enabled = !_busy && open && canWrite && hasChar;
            _btnDiscardAll.Enabled = !_busy && staged > 0;
            _btnCommitAll.Enabled = !_busy && open && canWrite && staged > 0;
        }

        void RenderState(string errMsg)
        {
            if (_state == null)
            {
                SetBadge(_badgePod, "● 未连接", ERR, 0x3A1B20, 0x7A353E);
                SetBadge(_badgeStaged, "读取失败", ERR, 0x3A1B20, 0x7A353E);
                _lblHint.Text = string.IsNullOrEmpty(errMsg) ? "未能读取打印舱状态，请确认已进入存档。" : errMsg;
                _lblHint.ForeColor = C(ERR);
                RenderEmptyPlaceholder("未获取到游戏内打印舱状态。\n\n请确认已载入存档后点击右上角「刷新候选」。", false);
                UpdateFooterButtons();
                return;
            }

            if (_state.ScreenOpen)
            {
                SetBadge(_badgePod, "● 选人界面已打开" + (_state.Dlc3Active ? " · 仿生DLC3" : ""), ACC, ACC_BG, ACC_BD);
            }
            else if (_state.Available)
            {
                SetBadge(_badgePod, "● 打印舱已就绪（待打开）", WARN, WARN_BG, WARN_BD);
            }
            else
            {
                SetBadge(_badgePod, string.Format(CultureInfo.InvariantCulture, "冷却中（余 {0:0}s）", _state.TimeBeforeSpawn), SUB, INPUT, BORDER);
            }

            if (!_state.CanWrite)
            {
                SetBadge(_badgeStaged, "只读模式（接口缺失）", WARN, WARN_BG, WARN_BD);
            }
            else
            {
                string summary = string.Format(CultureInfo.InvariantCulture, "已读 {0} 槽 · {1} 槽待确认",
                    _state.Slots.Count, _state.StagedCount);
                SetBadge(_badgeStaged, summary, _state.StagedCount > 0 ? WARN : ACC,
                    _state.StagedCount > 0 ? WARN_BG : ACC_BG,
                    _state.StagedCount > 0 ? WARN_BD : ACC_BD);
            }

            if (!string.IsNullOrEmpty(errMsg))
            {
                _lblHint.Text = errMsg;
                _lblHint.ForeColor = C(ERR);
            }
            else if (!_state.CanWrite)
            {
                _lblHint.Text = "当前游戏版本缺失写入接口，已自动降级为只读查看（可继续查看候选详情）。";
                _lblHint.ForeColor = C(WARN);
            }
            else
            {
                _lblHint.Text = "提示：点「重抽预览」只暂存新小人，不会改游戏；满意后再点下方「确认替换到游戏」。";
                _lblHint.ForeColor = C(SUB);
            }

            if (!_state.ScreenOpen)
            {
                string tip = _state.Available
                    ? "游戏内打印舱当前已就绪！\n\n请在游戏里点击打印舱打开「选择殖民地补给」窗口，然后点击上方「刷新候选」。"
                    : "游戏内打印舱正在冷却，选人窗口尚未打开。\n\n可先点击上方「立即激活打印舱」，再到游戏里点开打印舱，最后点「刷新候选」。";
                RenderEmptyPlaceholder(tip, true);
                UpdateFooterButtons();
                return;
            }

            BuildSlotCards();
            UpdateFooterButtons();
        }

        void RenderEmptyPlaceholder(string message, bool showTip)
        {
            _cardsHost.SuspendLayout();
            ClearHostControls();
            float scale = DpiHelper.GetDpiScale(this);
            int w = (int)Math.Round(888 * scale);
            int h = (int)Math.Round(440 * scale);
            UiCard box = new UiCard
            {
                Text = "",
                Location = new Point(0, 0),
                Size = new Size(w, h),
                BackColor = C(CARD),
                BorderColor = C(BORDER),
                ForeColor = C(TXT)
            };
            Label lbl = new Label
            {
                Text = message,
                ForeColor = C(showTip ? TXT : SUB),
                BackColor = Color.Transparent,
                Font = _fontCardTitle,
                Location = new Point((int)Math.Round(60 * scale), (int)Math.Round(120 * scale)),
                Size = new Size(Math.Max(200, w - (int)Math.Round(120 * scale)), (int)Math.Round(180 * scale)),
                TextAlign = ContentAlignment.MiddleCenter
            };
            box.Controls.Add(lbl);
            _cardsHost.Controls.Add(box);
            _cardsHost.ResumeLayout(true);
        }

        void BuildSlotCards()
        {
            float scale = DpiHelper.GetDpiScale(this);
            int cardW = (int)Math.Round(288 * scale);
            int cardH = (int)Math.Round(440 * scale);
            int gap = (int)Math.Round(12 * scale);

            _cardsHost.SuspendLayout();
            ClearHostControls();

            for (int i = 0; i < _state.Slots.Count; i++)
            {
                ImmigrantSlotDto slot = _state.Slots[i];
                int x = i * (cardW + gap);
                Control card = BuildSingleCard(slot, x, 0, cardW, cardH, scale);
                _cardsHost.Controls.Add(card);
            }
            _cardsHost.ResumeLayout(true);
        }

        void ClearHostControls()
        {
            while (_cardsHost.Controls.Count > 0)
            {
                Control c = _cardsHost.Controls[0];
                _cardsHost.Controls.RemoveAt(0);
                try { c.Dispose(); } catch { }
            }
        }

        static int S(int v, float scale) { return (int)Math.Round(v * scale); }

        UiCard BuildSingleCard(ImmigrantSlotDto slot, int x, int y, int w, int h, float sc)
        {
            UiCard card = new UiCard
            {
                Text = "",
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = C(CARD),
                BorderColor = slot.Staged ? C(WARN_BD) : C(BORDER),
                ForeColor = C(TXT)
            };

            if (slot.IsPackage)
            {
                card.Controls.Add(new Label
                {
                    Text = "槽位 " + (slot.Index + 1) + " · 补给包",
                    ForeColor = C(TXT),
                    BackColor = Color.Transparent,
                    Font = _fontCardTitle,
                    Location = new Point(S(12, sc), S(14, sc)),
                    Size = new Size(S(164, sc), S(24, sc)),
                    AutoEllipsis = true
                });
                UiBadge bPkg = new UiBadge
                {
                    Text = "补给包",
                    ForeColor = C(SUB),
                    BackColor = C(INPUT),
                    BorderColor = C(BORDER),
                    Font = _fontSmall,
                    Location = new Point(S(182, sc), S(14, sc)),
                    Size = new Size(S(94, sc), S(24, sc))
                };
                card.Controls.Add(bPkg);

                UiCard inner = new UiCard
                {
                    Text = "",
                    Location = new Point(S(12, sc), S(46, sc)),
                    Size = new Size(S(264, sc), S(296, sc)),
                    BackColor = C(CARD2),
                    BorderColor = C(BORDER),
                    ForeColor = C(TXT)
                };
                inner.Controls.Add(new Label
                {
                    Text = "物品：" + (string.IsNullOrEmpty(slot.PackageItemName) ? slot.PackageItemId : slot.PackageItemName),
                    ForeColor = C(TXT),
                    BackColor = Color.Transparent,
                    Font = _fontCardTitle,
                    Location = new Point(S(12, sc), S(20, sc)),
                    Size = new Size(S(240, sc), S(26, sc)),
                    AutoEllipsis = true
                });
                inner.Controls.Add(new Label
                {
                    Text = "数量：" + slot.PackageQuantity,
                    ForeColor = C(ACC),
                    BackColor = Color.Transparent,
                    Font = _fontBold,
                    Location = new Point(S(12, sc), S(56, sc)),
                    Size = new Size(S(240, sc), S(24, sc))
                });
                inner.Controls.Add(new Label
                {
                    Text = "说明：非复制人槽位。点击下方按钮可直接调用游戏原生方法单独重抽本补给包。",
                    ForeColor = C(SUB),
                    BackColor = Color.Transparent,
                    Font = _fontSmall,
                    Location = new Point(S(12, sc), S(96, sc)),
                    Size = new Size(S(240, sc), S(96, sc))
                });
                card.Controls.Add(inner);

                int idxCap = slot.Index;
                UiButton btnPkg = Btn("原生重抽补给包", S(12, sc), S(358, sc), S(264, sc), S(32, sc), false);
                btnPkg.Enabled = !_busy && _state.CanWrite;
                btnPkg.Click += (s, e) => ReshufflePackage(idxCap);
                card.Controls.Add(btnPkg);
                return card;
            }

            string modelTag = slot.IsBionic ? "仿生" : "普通";
            card.Controls.Add(new Label
            {
                Text = "槽位 " + (slot.Index + 1) + " · " + slot.Name,
                ForeColor = slot.IsBionic ? C(0x6BB4FF) : C(TXT),
                BackColor = Color.Transparent,
                Font = _fontCardTitle,
                Location = new Point(S(12, sc), S(14, sc)),
                Size = new Size(S(164, sc), S(24, sc)),
                AutoEllipsis = true
            });

            UiBadge bState = new UiBadge
            {
                Text = slot.Staged ? "待确认" : ("原候选(" + modelTag + ")"),
                ForeColor = slot.Staged ? C(WARN) : C(ACC),
                BackColor = slot.Staged ? C(WARN_BG) : C(ACC_BG),
                BorderColor = slot.Staged ? C(WARN_BD) : C(ACC_BD),
                Font = _fontSmall,
                Location = new Point(S(182, sc), S(14, sc)),
                Size = new Size(S(94, sc), S(24, sc))
            };
            card.Controls.Add(bState);

            TextBox txtDetail = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = C(CARD2),
                ForeColor = C(TXT),
                Font = _fontSmall,
                Location = new Point(S(12, sc), S(46, sc)),
                Size = new Size(S(264, sc), S(244, sc)),
                Text = FormatSlotDetails(slot)
            };
            card.Controls.Add(txtDetail);

            card.Controls.Add(new Label
            {
                Text = "期望条件（重抽时生效）：",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(S(12, sc), S(298, sc)),
                Size = new Size(S(264, sc), S(20, sc)),
                AutoEllipsis = true
            });

            card.Controls.Add(new Label
            {
                Text = "型号",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(S(12, sc), S(325, sc)),
                Size = new Size(S(36, sc), S(22, sc))
            });

            ComboBox cboModel = new ComboBox
            {
                Location = new Point(S(50, sc), S(322, sc)),
                Size = new Size(S(92, sc), S(26, sc)),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall,
                Enabled = _state.CanWrite
            };
            cboModel.Items.Add(new ModelChoice { Value = "auto", Label = "跟随" });
            cboModel.Items.Add(new ModelChoice { Value = "standard", Label = "普通" });
            if (_state.Dlc3Active)
                cboModel.Items.Add(new ModelChoice { Value = "bionic", Label = "仿生" });
            string wantModel = _slotModelSel.ContainsKey(slot.Index) ? _slotModelSel[slot.Index] : "auto";
            int selM = 0;
            for (int k = 0; k < cboModel.Items.Count; k++)
                if (((ModelChoice)cboModel.Items[k]).Value == wantModel) { selM = k; break; }
            cboModel.SelectedIndex = selM;
            int slotId = slot.Index;
            cboModel.SelectedIndexChanged += (s, e) =>
            {
                ModelChoice mc = cboModel.SelectedItem as ModelChoice;
                if (mc != null) _slotModelSel[slotId] = mc.Value;
            };
            card.Controls.Add(cboModel);

            card.Controls.Add(new Label
            {
                Text = "偏好",
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(S(148, sc), S(325, sc)),
                Size = new Size(S(36, sc), S(22, sc))
            });

            ComboBox cboApt = new ComboBox
            {
                Location = new Point(S(186, sc), S(322, sc)),
                Size = new Size(S(90, sc), S(26, sc)),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall,
                Enabled = _state.CanWrite
            };
            cboApt.Items.Add(new AptChoice { Id = "", Label = "任意" });
            foreach (SkillGroupDto sg in _skillGroups)
            {
                if (!sg.AllowAsAptitude) continue;
                cboApt.Items.Add(new AptChoice { Id = sg.Id, Label = string.IsNullOrEmpty(sg.Name) ? sg.Id : sg.Name });
            }
            string wantApt = _slotAptSel.ContainsKey(slot.Index) ? _slotAptSel[slot.Index] : "";
            int selA = 0;
            for (int k = 0; k < cboApt.Items.Count; k++)
                if (string.Equals(((AptChoice)cboApt.Items[k]).Id, wantApt, StringComparison.OrdinalIgnoreCase)) { selA = k; break; }
            cboApt.SelectedIndex = selA;
            cboApt.SelectedIndexChanged += (s, e) =>
            {
                AptChoice ac = cboApt.SelectedItem as AptChoice;
                if (ac != null) _slotAptSel[slotId] = ac.Id;
            };
            card.Controls.Add(cboApt);

            UiButton btnReroll = Btn("重抽预览", S(12, sc), S(358, sc), S(128, sc), S(32, sc), false);
            btnReroll.Enabled = !_busy && _state.CanWrite;
            btnReroll.Click += (s, e) => RerollSlot(slotId);
            card.Controls.Add(btnReroll);

            UiButton btnCommit = Btn("确认替换此槽", S(148, sc), S(358, sc), S(128, sc), S(32, sc), false);
            btnCommit.Enabled = !_busy && _state.CanWrite && slot.Staged;
            btnCommit.Click += (s, e) => CommitSlot(slotId.ToString(CultureInfo.InvariantCulture));
            card.Controls.Add(btnCommit);

            string note;
            int noteColor = SUB;
            if (!_state.Dlc3Active) note = "当前存档未开启仿生 DLC3，已隐藏仿生选项";
            else if (slot.Staged) { note = "已暂存新小人（原：" + slot.OriginalName + "），游戏尚未改动"; noteColor = WARN; }
            else note = "支持切换普通 / 仿生型号或指定职业兴趣后重抽";

            card.Controls.Add(new Label
            {
                Text = note,
                ForeColor = C(noteColor),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                Location = new Point(S(12, sc), S(398, sc)),
                Size = new Size(S(264, sc), S(34, sc)),
                AutoEllipsis = true
            });

            return card;
        }

        static string FormatSlotDetails(ImmigrantSlotDto slot)
        {
            StringBuilder sb = new StringBuilder();
            if (slot.Staged && !string.IsNullOrEmpty(slot.OriginalName))
                sb.AppendLine("【待确认预览】游戏原候选：" + slot.OriginalName);
            sb.AppendLine("型号：" + (slot.IsBionic ? "仿生复制人 (DLC3)" : "普通复制人"));

            if (slot.Aptitudes.Count > 0)
            {
                List<string> apts = new List<string>();
                foreach (KeyValuePair<string, string> kv in slot.Aptitudes)
                    apts.Add(string.IsNullOrEmpty(kv.Value) ? kv.Key : kv.Value);
                sb.AppendLine("职业兴趣：★ " + string.Join(" / ", apts.ToArray()));
            }
            else
            {
                sb.AppendLine("职业兴趣：无");
            }

            List<string> attrs = new List<string>();
            int n = DupeProfileStore.AttrDefs.GetLength(0);
            for (int i = 0; i < n; i++)
            {
                string aid = DupeProfileStore.AttrDefs[i, 0];
                int val;
                if (slot.Attrs.TryGetValue(aid, out val) && val != 0)
                    attrs.Add(DupeProfileStore.AttrDefs[i, 1] + " +" + val);
            }
            sb.AppendLine("初始属性：" + (attrs.Count > 0 ? string.Join(" · ", attrs.ToArray()) : "全 0"));

            sb.AppendLine();
            sb.AppendLine("拥有特质：");
            if (slot.Traits.Count == 0)
            {
                sb.AppendLine("  （无特殊特质）");
            }
            else
            {
                for (int i = 0; i < slot.Traits.Count; i++)
                {
                    TraitCatalogDto tr = slot.Traits[i];
                    sb.AppendLine((tr.Positive ? "  [+] " : "  [-] ") + (string.IsNullOrEmpty(tr.Name) ? tr.Id : tr.Name));
                }
            }

            sb.AppendLine();
            if (!string.IsNullOrEmpty(slot.StressName)) sb.AppendLine("压力反应：" + slot.StressName);
            if (!string.IsNullOrEmpty(slot.JoyName)) sb.AppendLine("愉悦反应：" + slot.JoyName);
            return sb.ToString();
        }

        static void SetBadge(UiBadge b, string text, int fg, int bg, int bd)
        {
            if (b == null) return;
            b.Text = text;
            b.ForeColor = C(fg);
            b.BackColor = C(bg);
            b.BorderColor = C(bd);
        }
    }
}
