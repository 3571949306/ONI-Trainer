using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 研究计划与互动科技树（无左侧搜索栏，全幅可缩放拖拽节点图，支持多方案/默认自启/DLC视图/中英双语）
    internal sealed class ResearchQueueForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, INPUT = 0x252B36, BORDER = 0x343C4A;
        const int ACC = 0x36D6A4, ACC_BG = 0x173B33, ACC_BD = 0x2A6B59;
        const int TXT = 0xF2F5F8, SUB = 0x99A3B2, WARN = 0xF2C45B, ERR = 0xF0747B;

        readonly Bridge _bridge;
        readonly ResearchQueueService _service;
        readonly Action<string> _log;

        readonly Font _fontReg = new Font("Microsoft YaHei UI", 8.75F);
        readonly Font _fontSmall = new Font("Microsoft YaHei UI", 8F);
        readonly Font _fontBold = new Font("Microsoft YaHei UI", 8.75F, FontStyle.Bold);

        ComboBox _cboPlan, _cboDlc;
        UiButton _btnNew, _btnRename, _btnDelete, _btnDefault, _btnRefresh, _btnClear, _btnApply;
        Panel _pnlTop, _pnlBottom, _pnlZoom;
        FlowLayoutPanel _flpPills;
        Label _lblStatus;
        TechTreeCanvas _canvas;

        TechGraphData _graph;
        ResearchPlan _curPlan;
        string _viewMode = "auto"; // "auto" | "exp1" | "base"
        string _selectedPillId = "";
        bool _suppressUi;

        public ResearchQueueForm(Bridge bridge, ResearchQueueService service, Action<string> log)
        {
            _bridge = bridge;
            _service = service;
            _log = log;

            Text = TrainerL10n.T("研究计划 · 互动科技树", "Research Planner · Interactive Tech Tree");
            ClientSize = new Size(1160, 740);
            MinimumSize = new Size(880, 560);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C(BG);
            ForeColor = C(TXT);
            Font = _fontReg;

            BuildUi();
            DpiHelper.ScaleLayout(this);

            LoadInitialPlanAndGraph();
        }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void BuildUi()
        {
            // ---------- 顶部精简工具栏（无左侧搜索栏） ----------
            _pnlTop = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = C(CARD),
                Padding = new Padding(10, 8, 10, 8)
            };
            Panel topLine = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = C(BORDER) };
            _pnlTop.Controls.Add(topLine);

            Label lblPlan = new Label
            {
                Text = TrainerL10n.T("方案", "Plan"),
                ForeColor = C(SUB),
                Font = _fontReg,
                Location = new Point(10, 12),
                Size = new Size(34, 22),
                TextAlign = ContentAlignment.MiddleLeft
            };
            _pnlTop.Controls.Add(lblPlan);

            _cboPlan = new ComboBox
            {
                Location = new Point(46, 10),
                Size = new Size(192, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontReg
            };
            _cboPlan.SelectedIndexChanged += (s, e) => OnPlanSelectionChanged();
            _pnlTop.Controls.Add(_cboPlan);

            _btnNew = MakeToolBtn(TrainerL10n.T("新建", "New"), 246, 9, 54, false);
            _btnNew.Click += (s, e) => CreateNewPlan();
            _pnlTop.Controls.Add(_btnNew);

            _btnRename = MakeToolBtn(TrainerL10n.T("重命名", "Rename"), 305, 9, 64, false);
            _btnRename.Click += (s, e) => RenameCurrentPlan();
            _pnlTop.Controls.Add(_btnRename);

            _btnDelete = MakeToolBtn(TrainerL10n.T("删除", "Delete"), 374, 9, 54, false);
            _btnDelete.Click += (s, e) => DeleteCurrentPlan();
            _pnlTop.Controls.Add(_btnDelete);

            _btnDefault = MakeToolBtn(TrainerL10n.T("设为默认", "Set Default"), 433, 9, 88, false);
            _btnDefault.Click += (s, e) => SetCurrentAsDefault();
            _pnlTop.Controls.Add(_btnDefault);

            Label lblDlc = new Label
            {
                Text = "DLC",
                ForeColor = C(SUB),
                Font = _fontSmall,
                Location = new Point(536, 12),
                Size = new Size(30, 22),
                TextAlign = ContentAlignment.MiddleRight
            };
            _pnlTop.Controls.Add(lblDlc);

            _cboDlc = new ComboBox
            {
                Location = new Point(570, 10),
                Size = new Size(118, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(INPUT),
                ForeColor = C(TXT),
                FlatStyle = FlatStyle.Flat,
                Font = _fontSmall
            };
            _cboDlc.Items.AddRange(new object[]
            {
                TrainerL10n.T("自动适配", "Auto DLC"),
                TrainerL10n.T("眼冒金星", "Spaced Out!"),
                TrainerL10n.T("本体游戏", "Base Game")
            });
            _cboDlc.SelectedIndex = 0;
            _cboDlc.SelectedIndexChanged += (s, e) => OnDlcViewChanged();
            _pnlTop.Controls.Add(_cboDlc);

            _btnRefresh = MakeToolBtn(TrainerL10n.T("刷新科技树", "Refresh"), 810, 9, 86, false);
            _btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnRefresh.Click += (s, e) => RefreshGraph(true);
            _pnlTop.Controls.Add(_btnRefresh);

            _btnClear = MakeToolBtn(TrainerL10n.T("清空方案", "Clear"), 902, 9, 76, false);
            _btnClear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnClear.Click += (s, e) => ClearCurrentPlan();
            _pnlTop.Controls.Add(_btnClear);

            _btnApply = MakeToolBtn(TrainerL10n.T("立即应用到存档", "Apply to Save"), 984, 9, 162, true);
            _btnApply.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnApply.Click += (s, e) => ApplyPlanNow();
            _pnlTop.Controls.Add(_btnApply);

            // ---------- 底部有序计划胶囊条 ----------
            _pnlBottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BackColor = C(CARD),
                Padding = new Padding(10, 6, 10, 6)
            };
            Panel botLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = C(BORDER) };
            _pnlBottom.Controls.Add(botLine);

            UiButton btnLeft = MakeToolBtn("←", 10, 14, 30, false);
            btnLeft.Click += (s, e) => MoveSelectedPill(-1);
            _pnlBottom.Controls.Add(btnLeft);

            UiButton btnRight = MakeToolBtn("→", 44, 14, 30, false);
            btnRight.Click += (s, e) => MoveSelectedPill(1);
            _pnlBottom.Controls.Add(btnRight);

            _flpPills = new FlowLayoutPanel
            {
                Location = new Point(82, 8),
                Size = new Size(818, 40),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoScroll = true,
                BackColor = C(0x151921)
            };
            _pnlBottom.Controls.Add(_flpPills);

            _lblStatus = new Label
            {
                Location = new Point(910, 10),
                Size = new Size(236, 36),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                ForeColor = C(SUB),
                BackColor = Color.Transparent,
                Font = _fontSmall,
                TextAlign = ContentAlignment.MiddleRight,
                Text = TrainerL10n.T("左键节点加入/移除 · 拖动平移 · 滚轮缩放", "Click node to toggle · Drag pan · Wheel zoom")
            };
            _pnlBottom.Controls.Add(_lblStatus);

            // ---------- 中央全幅互动科技树画布 ----------
            _canvas = new TechTreeCanvas
            {
                Dock = DockStyle.Fill,
                BackColor = C(0x171B24)
            };
            _canvas.NodeLeftClicked += OnNodeLeftClicked;
            _canvas.NodeRightClicked += OnNodeRightClicked;

            // 浮动缩放按钮（右上角，同游戏原版体验）
            _pnlZoom = new Panel
            {
                Size = new Size(124, 32),
                BackColor = Color.FromArgb(220, 0x16, 0x1A, 0x22),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _pnlZoom.Location = new Point(1020, 12);
            UiButton bOut = MakeToolBtn("−", 4, 3, 30, false); bOut.Height = 26;
            bOut.Click += (s, e) => _canvas.ZoomBy(1f / 1.18f);
            UiButton bIn = MakeToolBtn("+", 38, 3, 30, false); bIn.Height = 26;
            bIn.Click += (s, e) => _canvas.ZoomBy(1.18f);
            UiButton bFit = MakeToolBtn(TrainerL10n.T("适应", "Fit"), 72, 3, 48, false); bFit.Height = 26;
            bFit.Click += (s, e) => _canvas.FitToView();
            _pnlZoom.Controls.Add(bOut);
            _pnlZoom.Controls.Add(bIn);
            _pnlZoom.Controls.Add(bFit);
            _canvas.Controls.Add(_pnlZoom);

            Controls.Add(_canvas);
            Controls.Add(_pnlBottom);
            Controls.Add(_pnlTop);

            Resize += delegate
            {
                if (_pnlZoom != null && _canvas != null)
                    _pnlZoom.Location = new Point(Math.Max(8, _canvas.ClientSize.Width - _pnlZoom.Width - 14), 12);
            };
        }

        UiButton MakeToolBtn(string text, int x, int y, int w, bool accent)
        {
            UiButton b = new UiButton
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 28),
                Font = _fontSmall,
                Cursor = Cursors.Hand,
                BackColor = accent ? C(ACC) : C(0x28303E),
                ForeColor = accent ? C(0x0B1E18) : C(TXT)
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = accent ? C(0x59E5B8) : C(BORDER);
            return b;
        }

        void LoadInitialPlanAndGraph()
        {
            ReloadPlanCombo();
            RefreshGraph(false);
        }

        void ReloadPlanCombo()
        {
            _suppressUi = true;
            try
            {
                List<ResearchPlan> all = ResearchPlanStore.GetPlans();
                string activeName = ResearchPlanStore.ActivePlanName;
                string defName = ResearchPlanStore.DefaultPlanName;
                _cboPlan.Items.Clear();
                int selIdx = 0;
                for (int i = 0; i < all.Count; i++)
                {
                    bool isDef = string.Equals(all[i].Name, defName, StringComparison.OrdinalIgnoreCase);
                    _cboPlan.Items.Add((isDef ? "★ " : "") + all[i].Name);
                    if (string.Equals(all[i].Name, activeName, StringComparison.OrdinalIgnoreCase))
                        selIdx = i;
                }
                if (_cboPlan.Items.Count > 0) _cboPlan.SelectedIndex = selIdx;
                _curPlan = ResearchPlanStore.GetActivePlan();
                RefreshDefaultButton();
            }
            finally { _suppressUi = false; }
            RebuildPills();
        }

        void RefreshDefaultButton()
        {
            if (_curPlan == null || _btnDefault == null) return;
            bool isDef = string.Equals(_curPlan.Name, ResearchPlanStore.DefaultPlanName, StringComparison.OrdinalIgnoreCase);
            _btnDefault.Text = isDef ? TrainerL10n.T("★ 当前默认", "★ Default") : TrainerL10n.T("设为默认", "Set Default");
            _btnDefault.BackColor = isDef ? C(ACC_BG) : C(0x28303E);
            _btnDefault.ForeColor = isDef ? C(ACC) : C(TXT);
            _btnDefault.FlatAppearance.BorderColor = isDef ? C(ACC_BD) : C(BORDER);
        }

        void OnPlanSelectionChanged()
        {
            if (_suppressUi) return;
            List<ResearchPlan> all = ResearchPlanStore.GetPlans();
            int idx = _cboPlan.SelectedIndex;
            if (idx < 0 || idx >= all.Count) return;
            ResearchPlanStore.SetActivePlan(all[idx].Name);
            _curPlan = all[idx].Clone();
            _selectedPillId = "";
            RefreshDefaultButton();
            SyncCanvasState();
            RebuildPills();
        }

        void OnDlcViewChanged()
        {
            if (_suppressUi) return;
            int idx = _cboDlc.SelectedIndex;
            _viewMode = idx == 1 ? "exp1" : (idx == 2 ? "base" : "auto");
            RefreshGraph(false);
        }

        void RefreshGraph(bool forceLog)
        {
            string targetMode = _viewMode == "base" ? "base" : "exp1";
            if (_viewMode == "auto" && _bridge != null && _service != null)
            {
                TechGraphData live;
                string err;
                if (_service.FetchLiveGraph(_bridge, out live, out err) && live != null)
                {
                    _graph = live;
                    _canvas.SetGraph(_graph);
                    SyncCanvasState();
                    _canvas.FitToView();
                    SetStatus(string.Format(CultureInfo.InvariantCulture,
                        TrainerL10n.T("已同步存档科技树（{0} · {1} 项）", "Synced live tree ({0} · {1} techs)"),
                        live.DlcMode == "base" ? TrainerL10n.T("本体", "Base") : TrainerL10n.T("眼冒金星", "Spaced Out!"),
                        live.Nodes.Count), false);
                    return;
                }
                if (forceLog && _log != null)
                    _log("[研究计划] 读取游戏科技树失败，已改用缓存/内置视图：" + (err ?? "未连接"));
            }
            else if (_viewMode != "auto" && _bridge != null && _service != null && forceLog)
            {
                TechGraphData live;
                string err;
                if (_service.FetchLiveGraph(_bridge, out live, out err) && live != null &&
                    string.Equals(live.DlcMode, targetMode, StringComparison.OrdinalIgnoreCase))
                {
                    _graph = live;
                    _canvas.SetGraph(_graph);
                    SyncCanvasState();
                    _canvas.FitToView();
                    return;
                }
            }

            _graph = ResearchPlanStore.LoadCachedOrFallbackGraph(targetMode);
            _canvas.SetGraph(_graph);
            SyncCanvasState();
            _canvas.FitToView();
            SetStatus(string.Format(CultureInfo.InvariantCulture,
                TrainerL10n.T("{0}离线视图（{1} · {2} 项）· 进档可同步进度", "Offline view ({1} · {2} techs) · Enter save to sync"),
                _graph.IsLive ? "" : "",
                _graph.DlcMode == "base" ? TrainerL10n.T("本体", "Base") : TrainerL10n.T("眼冒金星", "Spaced Out!"),
                _graph.Nodes.Count), false);
        }

        void SyncCanvasState()
        {
            if (_curPlan != null) _canvas.SetPlan(_curPlan.TechIds, _selectedPillId);
            else _canvas.SetPlan(new List<string>(), "");
        }

        void RebuildPills()
        {
            if (_flpPills == null) return;
            _flpPills.SuspendLayout();
            try
            {
                while (_flpPills.Controls.Count > 0)
                {
                    Control old = _flpPills.Controls[0];
                    _flpPills.Controls.RemoveAt(0);
                    old.Dispose();
                }
                if (_curPlan == null || _curPlan.TechIds.Count == 0)
                {
                    Label empty = new Label
                    {
                        Text = TrainerL10n.T("（当前方案为空，直接点击上方任意科技节点加入计划）", "(Plan is empty — click any node above to add)"),
                        ForeColor = C(SUB),
                        Font = _fontSmall,
                        AutoSize = true,
                        Padding = new Padding(8, 10, 8, 4)
                    };
                    _flpPills.Controls.Add(empty);
                    return;
                }
                for (int i = 0; i < _curPlan.TechIds.Count; i++)
                {
                    string tid = _curPlan.TechIds[i];
                    bool sel = string.Equals(tid, _selectedPillId, StringComparison.OrdinalIgnoreCase);
                    string disp = (i + 1).ToString(CultureInfo.InvariantCulture) + ". " + TechBilingualCatalog.TechName(tid, tid);
                    UiButton pill = new UiButton
                    {
                        Text = disp + "  ×",
                        AutoSize = true,
                        AutoSizeMode = AutoSizeMode.GrowAndShrink,
                        Height = 28,
                        Margin = new Padding(3, 5, 3, 2),
                        Padding = new Padding(8, 0, 6, 0),
                        Font = _fontSmall,
                        BackColor = sel ? C(ACC_BG) : C(INPUT),
                        ForeColor = sel ? C(ACC) : C(TXT),
                        Cursor = Cursors.Hand
                    };
                    pill.FlatAppearance.BorderSize = 1;
                    pill.FlatAppearance.BorderColor = sel ? C(ACC) : C(BORDER);
                    string captured = tid;
                    pill.MouseUp += (s, e) =>
                    {
                        if (e.X > pill.Width - 22 || e.Button == MouseButtons.Right)
                        {
                            RemoveTech(captured);
                        }
                        else
                        {
                            _selectedPillId = captured;
                            _canvas.CenterOnNode(captured);
                            SyncCanvasState();
                            RebuildPills();
                        }
                    };
                    _flpPills.Controls.Add(pill);
                }
            }
            finally { _flpPills.ResumeLayout(); }
        }

        void OnNodeLeftClicked(string techId)
        {
            if (_curPlan == null || string.IsNullOrEmpty(techId)) return;
            if (ContainsId(_curPlan.TechIds, techId))
                RemoveTech(techId);
            else
                AddTech(techId);
        }

        void OnNodeRightClicked(string techId, Point screenPt)
        {
            if (_curPlan == null || string.IsNullOrEmpty(techId)) return;
            bool inPlan = ContainsId(_curPlan.TechIds, techId);
            ContextMenuStrip menu = new ContextMenuStrip();
            if (!inPlan)
            {
                menu.Items.Add(TrainerL10n.T("加入计划（自动含前置）", "Add to Plan (+ Prereqs)"), null, delegate { AddTech(techId); });
            }
            else
            {
                menu.Items.Add(TrainerL10n.T("移到计划最前", "Move to Front"), null, delegate
                {
                    RemoveSingleId(_curPlan.TechIds, techId);
                    _curPlan.TechIds.Insert(0, techId);
                    SavePlanAndSync();
                });
                menu.Items.Add(TrainerL10n.T("从计划移除（含后继）", "Remove (+ Dependents)"), null, delegate { RemoveTech(techId); });
            }
            if (_bridge != null)
            {
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(TrainerL10n.T("立即在存档中研究此项", "Research This Now"), null, delegate
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        string st, err;
                        if (_service.ApplyPlanStep(_bridge, new ResearchPlan { Name = techId, TechIds = { techId } }, true, out st, out err))
                        {
                            BeginInvoke((Action)(() => SetStatus(TrainerL10n.T("已设为当前研究：", "Now researching: ") + TechBilingualCatalog.TechName(techId, techId), false)));
                            if (_log != null) _log("[研究计划] 立即研究：" + TechBilingualCatalog.TechName(techId, techId));
                        }
                        else
                        {
                            BeginInvoke((Action)(() => SetStatus(err ?? "失败", true)));
                        }
                    });
                });
            }
            menu.Show(screenPt);
        }

        void AddTech(string techId)
        {
            int before = _curPlan.TechIds.Count;
            ResearchPlanStore.AddTechWithPrereqs(_graph, _curPlan.TechIds, techId);
            _selectedPillId = techId;
            SavePlanAndSync();
            int added = _curPlan.TechIds.Count - before;
            SetStatus(string.Format(CultureInfo.InvariantCulture,
                TrainerL10n.T("已加入 {0}（共 +{1} 项，已自动包含前置）", "Added {0} (+{1} incl. prereqs)"),
                TechBilingualCatalog.TechName(techId, techId), added), false);
        }

        void RemoveTech(string techId)
        {
            int removed = ResearchPlanStore.RemoveTechWithDependents(_graph, _curPlan.TechIds, techId);
            if (string.Equals(_selectedPillId, techId, StringComparison.OrdinalIgnoreCase)) _selectedPillId = "";
            SavePlanAndSync();
            SetStatus(string.Format(CultureInfo.InvariantCulture,
                TrainerL10n.T("已移除 {0} 项（含后继依赖）", "Removed {0} item(s)"), removed), false);
        }

        void MoveSelectedPill(int dir)
        {
            if (_curPlan == null || string.IsNullOrEmpty(_selectedPillId)) return;
            int idx = IndexOfId(_curPlan.TechIds, _selectedPillId);
            if (idx < 0) return;
            int next = idx + dir;
            if (next < 0 || next >= _curPlan.TechIds.Count) return;
            string tmp = _curPlan.TechIds[idx];
            _curPlan.TechIds[idx] = _curPlan.TechIds[next];
            _curPlan.TechIds[next] = tmp;
            SavePlanAndSync();
        }

        void SavePlanAndSync()
        {
            if (_curPlan != null) ResearchPlanStore.SavePlan(_curPlan);
            SyncCanvasState();
            RebuildPills();
        }

        void CreateNewPlan()
        {
            string name = PromptText(TrainerL10n.T("新建研究方案", "New Research Plan"),
                TrainerL10n.T("方案名称：", "Plan Name:"),
                TrainerL10n.T("我的研发计划", "My Research Plan"));
            if (string.IsNullOrEmpty(name)) return;
            ResearchPlan p = new ResearchPlan { Name = name.Trim(), DlcScope = _viewMode };
            ResearchPlanStore.SavePlan(p);
            ReloadPlanCombo();
            SyncCanvasState();
        }

        void RenameCurrentPlan()
        {
            if (_curPlan == null) return;
            string name = PromptText(TrainerL10n.T("重命名方案", "Rename Plan"),
                TrainerL10n.T("新名称：", "New Name:"), _curPlan.Name);
            if (string.IsNullOrEmpty(name)) return;
            if (ResearchPlanStore.RenamePlan(_curPlan.Name, name.Trim()))
                ReloadPlanCombo();
        }

        void DeleteCurrentPlan()
        {
            if (_curPlan == null) return;
            if (!ResearchPlanStore.DeletePlan(_curPlan.Name))
            {
                SetStatus(TrainerL10n.T("至少需要保留 1 个方案", "At least 1 plan must remain"), true);
                return;
            }
            ReloadPlanCombo();
            SyncCanvasState();
        }

        void SetCurrentAsDefault()
        {
            if (_curPlan == null) return;
            ResearchPlanStore.SetDefaultPlan(_curPlan.Name);
            ReloadPlanCombo();
            SetStatus(TrainerL10n.T("已设为默认（开新档自动启用）", "Set as default (auto-enabled on new saves)"), false);
        }

        void ClearCurrentPlan()
        {
            if (_curPlan == null) return;
            _curPlan.TechIds.Clear();
            _selectedPillId = "";
            SavePlanAndSync();
            SetStatus(TrainerL10n.T("方案已清空", "Plan cleared"), false);
        }

        void ApplyPlanNow()
        {
            if (_curPlan == null || _curPlan.TechIds.Count == 0)
            {
                SetStatus(TrainerL10n.T("请先点击节点加入科技", "Click tech nodes to build a plan first"), true);
                return;
            }
            if (_bridge == null)
            {
                SetStatus(TrainerL10n.T("当前未进档；方案已本地保存，进档后将自动启用", "Saved locally — auto-starts once you load a save"), false);
                return;
            }
            ResearchPlan snap = _curPlan.Clone();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string st, err;
                if (_service.ApplyPlanStep(_bridge, snap, true, out st, out err))
                {
                    if (_log != null) _log("[研究计划] 已应用方案「" + snap.Name + "」：" + st);
                    BeginInvoke((Action)(() =>
                    {
                        SetStatus(_service.LastStatusText, false);
                        RefreshGraph(false);
                    }));
                }
                else
                {
                    BeginInvoke((Action)(() => SetStatus(err ?? "应用失败", true)));
                }
            });
        }

        void SetStatus(string text, bool isErr)
        {
            if (_lblStatus == null) return;
            _lblStatus.Text = text ?? "";
            _lblStatus.ForeColor = isErr ? C(ERR) : C(SUB);
        }

        static bool ContainsId(List<string> list, string id) { return IndexOfId(list, id) >= 0; }
        static int IndexOfId(List<string> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], id, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
        static void RemoveSingleId(List<string> list, string id)
        {
            int idx = IndexOfId(list, id);
            if (idx >= 0) list.RemoveAt(idx);
        }

        string PromptText(string title, string label, string initial)
        {
            using (Form dlg = new Form())
            {
                dlg.Text = title;
                dlg.ClientSize = new Size(340, 120);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = C(BG);
                dlg.ForeColor = C(TXT);
                dlg.Font = _fontReg;

                Label lbl = new Label { Text = label, Location = new Point(16, 16), Size = new Size(308, 20), ForeColor = C(SUB) };
                TextBox txt = new TextBox { Text = initial ?? "", Location = new Point(16, 40), Size = new Size(308, 24), BackColor = C(INPUT), ForeColor = C(TXT), BorderStyle = BorderStyle.FixedSingle };
                UiButton ok = MakeToolBtn(TrainerL10n.T("确定", "OK"), 160, 76, 78, true);
                UiButton cancel = MakeToolBtn(TrainerL10n.T("取消", "Cancel"), 246, 76, 78, false);
                ok.DialogResult = DialogResult.OK;
                cancel.DialogResult = DialogResult.Cancel;
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                dlg.Controls.Add(lbl);
                dlg.Controls.Add(txt);
                dlg.Controls.Add(ok);
                dlg.Controls.Add(cancel);
                DpiHelper.ScaleLayout(dlg);
                return dlg.ShowDialog(this) == DialogResult.OK ? txt.Text : null;
            }
        }
    }

    // ==================== 全幅双缓冲可缩放拖拽科技树画布 ====================
    internal sealed class TechTreeCanvas : Control
    {
        static readonly Color BgDark = Color.FromArgb(0x17, 0x1B, 0x24);
        static readonly Color BandA = Color.FromArgb(0x1D, 0x22, 0x2D);
        static readonly Color BandB = Color.FromArgb(0x17, 0x1B, 0x24);
        static readonly Color CardBody = Color.FromArgb(0x28, 0x2D, 0x3A);
        static readonly Color CardHead = Color.FromArgb(0x6D, 0x3B, 0x5A);
        static readonly Color CardHeadPlan = Color.FromArgb(0x1B, 0x6B, 0x54);
        static readonly Color CardHeadDone = Color.FromArgb(0x27, 0x4A, 0x3C);
        static readonly Color CardHeadActive = Color.FromArgb(0x8C, 0x6A, 0x1F);
        static readonly Color Mint = Color.FromArgb(0x36, 0xD6, 0xA4);
        static readonly Color Gold = Color.FromArgb(0xF2, 0xC4, 0x5B);
        static readonly Color LineBase = Color.FromArgb(0x52, 0x5D, 0x70);
        static readonly Color LineHi = Color.FromArgb(0x4E, 0xE3, 0xB5);

        TechGraphData _graph;
        readonly Dictionary<string, int> _planOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _hoverPrereqs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string _selectedId = "";
        string _hoverId = "";

        float _zoom = 0.85f;
        float _panX = 20f;
        float _panY = 20f;
        bool _panning;
        bool _dragMoved;
        Point _downPt;
        Point _lastPt;
        Point _curMouse;
        RectangleF _worldBounds = new RectangleF(0f, 0f, 1360f, 1880f);
        bool _yFlipped; // true if live game Y increases upwards (we flip so Food is top!)

        readonly Font _fCat = new Font("Microsoft YaHei UI", 14F, FontStyle.Bold);
        readonly Font _fTitle = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold);
        readonly Font _fItem = new Font("Microsoft YaHei UI", 7.25F);
        readonly Font _fBadge = new Font("Microsoft YaHei UI", 7.5F, FontStyle.Bold);

        public event Action<string> NodeLeftClicked;
        public event Action<string, Point> NodeRightClicked;

        public TechTreeCanvas()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public void SetGraph(TechGraphData graph)
        {
            _graph = graph;
            CalibrateOrientation();
            ComputeWorldBounds();
            Invalidate();
        }

        public void SetPlan(List<string> ids, string selectedId)
        {
            _planOrder.Clear();
            if (ids != null)
            {
                for (int i = 0; i < ids.Count; i++)
                    if (!_planOrder.ContainsKey(ids[i])) _planOrder[ids[i]] = i + 1;
            }
            _selectedId = selectedId ?? "";
            Invalidate();
        }

        public void FitToView()
        {
            if (ClientSize.Width < 100 || ClientSize.Height < 100) return;
            float zx = (ClientSize.Width - 32f) / Math.Max(400f, _worldBounds.Width);
            float zy = (ClientSize.Height - 32f) / Math.Max(400f, Math.Min(900f, _worldBounds.Height));
            _zoom = Math.Max(0.42f, Math.Min(1.05f, Math.Min(zx, zy)));
            _panX = 16f - _worldBounds.Left * _zoom;
            _panY = 16f - _worldBounds.Top * _zoom;
            Invalidate();
        }

        public void ZoomBy(float factor)
        {
            PointF center = new PointF(ClientSize.Width * 0.5f, ClientSize.Height * 0.5f);
            ZoomAt(center, factor);
        }

        public void CenterOnNode(string techId)
        {
            if (_graph == null || string.IsNullOrEmpty(techId)) return;
            TechNodeInfo n;
            if (!_graph.ById.TryGetValue(techId, out n) || n == null) return;
            RectangleF r = NodeWorldRect(n);
            _panX = ClientSize.Width * 0.5f - (r.Left + r.Width * 0.5f) * _zoom;
            _panY = ClientSize.Height * 0.5f - (r.Top + r.Height * 0.5f) * _zoom;
            Invalidate();
        }

        void CalibrateOrientation()
        {
            _yFlipped = false;
            if (_graph == null) return;
            TechNodeInfo food, power;
            if (_graph.ById.TryGetValue("FarmingTech", out food) && _graph.ById.TryGetValue("PowerRegulation", out power))
            {
                // Food must visually sit ABOVE Power (smaller screen Y)
                if (food.Y > power.Y) _yFlipped = true;
            }
        }

        RectangleF NodeWorldRect(TechNodeInfo n)
        {
            float y = _yFlipped ? -n.Y : n.Y;
            return new RectangleF(n.X, y, Math.Max(136f, n.W), Math.Max(70f, n.H));
        }

        void ComputeWorldBounds()
        {
            if (_graph == null || _graph.Nodes.Count == 0)
            {
                _worldBounds = new RectangleF(0f, 0f, 1360f, 1800f);
                return;
            }
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < _graph.Nodes.Count; i++)
            {
                RectangleF r = NodeWorldRect(_graph.Nodes[i]);
                if (r.Left < minX) minX = r.Left;
                if (r.Top < minY) minY = r.Top;
                if (r.Right > maxX) maxX = r.Right;
                if (r.Bottom > maxY) maxY = r.Bottom;
            }
            minX -= 160f;
            minY -= 28f;
            maxX += 48f;
            maxY += 48f;
            _worldBounds = new RectangleF(minX, minY, Math.Max(400f, maxX - minX), Math.Max(300f, maxY - minY));
        }

        void ZoomAt(PointF screenPt, float factor)
        {
            float oldZ = _zoom;
            float newZ = Math.Max(0.38f, Math.Min(1.85f, oldZ * factor));
            if (Math.Abs(newZ - oldZ) < 0.0001f) return;
            float wx = (screenPt.X - _panX) / oldZ;
            float wy = (screenPt.Y - _panY) / oldZ;
            _zoom = newZ;
            _panX = screenPt.X - wx * newZ;
            _panY = screenPt.Y - wy * newZ;
            Invalidate();
        }

        string HitTestNode(Point pt)
        {
            if (_graph == null) return "";
            float wx = (pt.X - _panX) / _zoom;
            float wy = (pt.Y - _panY) / _zoom;
            for (int i = _graph.Nodes.Count - 1; i >= 0; i--)
            {
                RectangleF r = NodeWorldRect(_graph.Nodes[i]);
                if (r.Contains(wx, wy)) return _graph.Nodes[i].Id;
            }
            return "";
        }

        void RebuildHoverPrereqs()
        {
            _hoverPrereqs.Clear();
            if (_graph == null || string.IsNullOrEmpty(_hoverId)) return;
            Stack<string> st = new Stack<string>();
            st.Push(_hoverId);
            while (st.Count > 0)
            {
                string id = st.Pop();
                if (!_hoverPrereqs.Add(id)) continue;
                TechNodeInfo n;
                if (_graph.ById.TryGetValue(id, out n) && n != null)
                {
                    for (int i = 0; i < n.RequiredIds.Count; i++) st.Push(n.RequiredIds[i]);
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Middle)
            {
                _panning = true;
                _dragMoved = false;
                _downPt = e.Location;
                _lastPt = e.Location;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _curMouse = e.Location;
            if (_panning)
            {
                int dx = e.X - _lastPt.X;
                int dy = e.Y - _lastPt.Y;
                if (Math.Abs(e.X - _downPt.X) > 4 || Math.Abs(e.Y - _downPt.Y) > 4) _dragMoved = true;
                _panX += dx;
                _panY += dy;
                _lastPt = e.Location;
                Invalidate();
                return;
            }
            string hit = HitTestNode(e.Location);
            if (!string.Equals(hit, _hoverId, StringComparison.OrdinalIgnoreCase))
            {
                _hoverId = hit;
                RebuildHoverPrereqs();
                Cursor = string.IsNullOrEmpty(hit) ? Cursors.Hand : Cursors.Hand;
                Invalidate();
            }
            else if (!string.IsNullOrEmpty(hit))
            {
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool wasDrag = _dragMoved;
            if (_panning)
            {
                _panning = false;
                Capture = false;
            }
            string hit = HitTestNode(e.Location);
            if (e.Button == MouseButtons.Right && !string.IsNullOrEmpty(hit))
            {
                Action<string, Point> cb = NodeRightClicked;
                if (cb != null) cb(hit, PointToScreen(e.Location));
            }
            else if (e.Button == MouseButtons.Left && !wasDrag && !string.IsNullOrEmpty(hit))
            {
                Action<string> cb = NodeLeftClicked;
                if (cb != null) cb(hit);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ZoomAt(e.Location, e.Delta > 0 ? 1.15f : (1f / 1.15f));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!string.IsNullOrEmpty(_hoverId))
            {
                _hoverId = "";
                _hoverPrereqs.Clear();
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BgDark);
            if (_graph == null) return;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(_panX, _panY);
            g.ScaleTransform(_zoom, _zoom);

            // 1. 分类水平条带 + 左侧大字分类名
            Dictionary<string, float[]> bands = new Dictionary<string, float[]>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _graph.Nodes.Count; i++)
            {
                TechNodeInfo n = _graph.Nodes[i];
                RectangleF nr = NodeWorldRect(n);
                string ck = string.IsNullOrEmpty(n.Category) ? "_Other" : n.Category;
                float[] mm;
                if (!bands.TryGetValue(ck, out mm))
                {
                    mm = new float[] { nr.Top - 10f, nr.Bottom + 10f };
                    bands[ck] = mm;
                }
                else
                {
                    if (nr.Top - 10f < mm[0]) mm[0] = nr.Top - 10f;
                    if (nr.Bottom + 10f > mm[1]) mm[1] = nr.Bottom + 10f;
                }
            }
            List<KeyValuePair<string, float[]>> bandList = new List<KeyValuePair<string, float[]>>(bands);
            bandList.Sort((a, b) => a.Value[0].CompareTo(b.Value[0]));
            for (int i = 0; i < bandList.Count; i++)
            {
                float top = bandList[i].Value[0];
                float h = Math.Max(90f, bandList[i].Value[1] - top);
                using (SolidBrush br = new SolidBrush((i % 2 == 0) ? BandA : BandB))
                    g.FillRectangle(br, _worldBounds.Left, top, _worldBounds.Width, h);
                using (Pen bp = new Pen(Color.FromArgb(40, 255, 255, 255), 1f))
                    g.DrawLine(bp, _worldBounds.Left, top, _worldBounds.Right, top);

                string catLabel = TechBilingualCatalog.CategoryName(bandList[i].Key, bandList[i].Key);
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(145, 0xC9, 0xD4, 0xE6)))
                    g.DrawString(catLabel, _fCat, tb, _worldBounds.Left + 18f, top + 14f);
            }

            // 2. 直角正交折线（依赖连线）
            using (Pen pBase = new Pen(LineBase, 1.8f))
            using (Pen pHi = new Pen(LineHi, 2.8f))
            {
                for (int i = 0; i < _graph.Nodes.Count; i++)
                {
                    TechNodeInfo dst = _graph.Nodes[i];
                    RectangleF dr = NodeWorldRect(dst);
                    bool dstInPlan = _planOrder.ContainsKey(dst.Id);
                    bool dstHover = _hoverPrereqs.Contains(dst.Id);
                    for (int k = 0; k < dst.RequiredIds.Count; k++)
                    {
                        TechNodeInfo src;
                        if (!_graph.ById.TryGetValue(dst.RequiredIds[k], out src) || src == null) continue;
                        RectangleF sr = NodeWorldRect(src);
                        float x1 = sr.Right;
                        float y1 = sr.Top + sr.Height * 0.5f;
                        float x2 = dr.Left;
                        float y2 = dr.Top + dr.Height * 0.5f;
                        float midX = x1 + (x2 - x1) * 0.5f;
                        bool hi = (dstHover && _hoverPrereqs.Contains(src.Id)) || (dstInPlan && _planOrder.ContainsKey(src.Id));
                        Pen p = hi ? pHi : pBase;
                        g.DrawLines(p, new PointF[]
                        {
                            new PointF(x1, y1),
                            new PointF(midX, y1),
                            new PointF(midX, y2),
                            new PointF(x2, y2)
                        });
                    }
                }
            }

            // 3. 科技节点卡片（同原版顶部紫红标题条、解锁物品图标签、底部研究点进度条）
            for (int i = 0; i < _graph.Nodes.Count; i++)
            {
                DrawTechCard(g, _graph.Nodes[i]);
            }

            // 4. 屏幕空间悬停详情气泡
            g.ResetTransform();
            DrawHoverTooltip(g);
        }

        void DrawTechCard(Graphics g, TechNodeInfo n)
        {
            RectangleF r = NodeWorldRect(n);
            int order;
            bool inPlan = _planOrder.TryGetValue(n.Id, out order);
            bool isHover = string.Equals(n.Id, _hoverId, StringComparison.OrdinalIgnoreCase);
            bool isSel = string.Equals(n.Id, _selectedId, StringComparison.OrdinalIgnoreCase);

            Rectangle ri = Rectangle.Round(r);
            using (SolidBrush bodyBr = new SolidBrush(CardBody))
                g.FillRectangle(bodyBr, ri);

            Color headCol = n.Active ? CardHeadActive : (inPlan ? CardHeadPlan : (n.Complete ? CardHeadDone : CardHead));
            Rectangle headR = new Rectangle(ri.Left, ri.Top, ri.Width, 21);
            using (SolidBrush hbr = new SolidBrush(headCol))
                g.FillRectangle(hbr, headR);

            // 解锁项预览标签（最多 4 项）
            int cx = ri.Left + 5;
            int cy = ri.Top + 26;
            int chipW = Math.Max(34, (ri.Width - 16) / 2);
            int maxShow = Math.Min(4, n.UnlockedItems.Count);
            for (int u = 0; u < maxShow; u++)
            {
                int col = u % 2;
                int row = u / 2;
                Rectangle cr = new Rectangle(cx + col * (chipW + 4), cy + row * 18, chipW, 15);
                using (SolidBrush cbr = new SolidBrush(Color.FromArgb(0x1E, 0x23, 0x2D)))
                    g.FillRectangle(cbr, cr);
                string txt = n.UnlockedItems[u];
                TextRenderer.DrawText(g, txt, _fItem, cr, Color.FromArgb(0xCF, 0xD8, 0xE6),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            if (n.UnlockedItems.Count > 4)
            {
                Rectangle mr = new Rectangle(ri.Right - 28, ri.Top + 24, 24, 14);
                TextRenderer.DrawText(g, "+" + (n.UnlockedItems.Count - 4), _fItem, mr, Mint,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            // 底部研究点色条
            int barY = ri.Bottom - 16;
            int barH = 4;
            int bi = 0;
            foreach (KeyValuePair<string, float> kv in n.Costs)
            {
                if (bi >= 3) break;
                Color bc = CostColor(kv.Key);
                Rectangle br = new Rectangle(ri.Left + 5, barY + bi * 5, ri.Width - 10, barH);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(0x14, 0x18, 0x20)))
                    g.FillRectangle(bg, br);
                float prog;
                n.Progress.TryGetValue(kv.Key, out prog);
                float frac = n.Complete ? 1f : (kv.Value > 0.01f ? Math.Min(1f, prog / kv.Value) : 0f);
                if (frac <= 0.01f) frac = 0.25f; // show bar color legend subtly
                int fw = Math.Max(4, (int)Math.Round(br.Width * frac));
                using (SolidBrush fb = new SolidBrush(n.Complete || prog > 0.01f ? bc : Color.FromArgb(145, bc.R, bc.G, bc.B)))
                    g.FillRectangle(fb, br.Left, br.Top, fw, br.Height);
                bi++;
            }

            // 标题 + 右上 #N / ✓ 徽章
            int badgeW = (inPlan || n.Complete) ? 30 : 4;
            Rectangle titleR = new Rectangle(ri.Left + 5, ri.Top + 1, ri.Width - badgeW - 6, 19);
            TextRenderer.DrawText(g, n.DisplayName(), _fTitle, titleR, Color.White,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (inPlan || n.Complete)
            {
                string bTxt = inPlan ? ("#" + order.ToString(CultureInfo.InvariantCulture)) : "✓";
                Color bBg = inPlan ? Mint : Color.FromArgb(0x2F, 0x9E, 0x73);
                Rectangle bR = new Rectangle(ri.Right - 30, ri.Top + 2, 27, 17);
                using (SolidBrush bb = new SolidBrush(bBg))
                    g.FillRectangle(bb, bR);
                TextRenderer.DrawText(g, bTxt, _fBadge, bR, Color.FromArgb(0x0B, 0x1E, 0x18),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            // 边框高亮
            Color borderCol = n.Active ? Gold : (isSel || isHover ? Mint : (inPlan ? Color.FromArgb(0x4E, 0xE3, 0xB5) : Color.FromArgb(0x49, 0x52, 0x64)));
            float borderW = (isSel || isHover || n.Active || inPlan) ? 2.2f : 1.1f;
            using (Pen bp = new Pen(borderCol, borderW))
                g.DrawRectangle(bp, ri);
        }

        static Color CostColor(string key)
        {
            if (string.IsNullOrEmpty(key)) return Color.FromArgb(0x7B, 0x9A, 0xE8);
            if (key.IndexOf("basic", StringComparison.OrdinalIgnoreCase) >= 0) return Color.FromArgb(0x7B, 0x9A, 0xE8);
            if (key.IndexOf("research", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("advanced", StringComparison.OrdinalIgnoreCase) >= 0) return Color.FromArgb(0xB2, 0x6C, 0xE0);
            if (key.IndexOf("orbital", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("space", StringComparison.OrdinalIgnoreCase) >= 0) return Color.FromArgb(0xE8, 0xC4, 0x4C);
            return Color.FromArgb(0x56, 0xD4, 0x8A); // nuclear / radbolt
        }

        void DrawHoverTooltip(Graphics g)
        {
            if (_graph == null || string.IsNullOrEmpty(_hoverId)) return;
            TechNodeInfo n;
            if (!_graph.ById.TryGetValue(_hoverId, out n) || n == null) return;

            List<string> lines = new List<string>();
            lines.Add(n.DisplayName() + " (" + n.Id + ")");
            if (n.RequiredIds.Count > 0)
            {
                List<string> rn = new List<string>();
                for (int i = 0; i < n.RequiredIds.Count; i++)
                    rn.Add(TechBilingualCatalog.TechName(n.RequiredIds[i], n.RequiredIds[i]));
                lines.Add(TrainerL10n.T("前置：", "Prereqs: ") + string.Join(" / ", rn.ToArray()));
            }
            if (n.UnlockedItems.Count > 0)
                lines.Add(TrainerL10n.T("解锁：", "Unlocks: ") + string.Join(" · ", n.UnlockedItems.ToArray()));
            lines.Add(TrainerL10n.T("左键加入或移除计划 · 右键菜单", "Left-click toggle · Right-click menu"));

            int tw = 290;
            int th = 16 + lines.Count * 19;
            int tx = Math.Min(ClientSize.Width - tw - 12, Math.Max(12, _curMouse.X + 16));
            int ty = Math.Min(ClientSize.Height - th - 12, Math.Max(12, _curMouse.Y + 18));
            Rectangle tr = new Rectangle(tx, ty, tw, th);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(242, 0x13, 0x17, 0x20)))
                g.FillRectangle(bg, tr);
            using (Pen bp = new Pen(Mint, 1f))
                g.DrawRectangle(bp, tr);
            for (int i = 0; i < lines.Count; i++)
            {
                Rectangle lr = new Rectangle(tx + 9, ty + 8 + i * 19, tw - 18, 18);
                TextRenderer.DrawText(g, lines[i], i == 0 ? _fTitle : _fItem, lr,
                    i == 0 ? Mint : Color.FromArgb(0xDC, 0xE3, 0xEE),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
