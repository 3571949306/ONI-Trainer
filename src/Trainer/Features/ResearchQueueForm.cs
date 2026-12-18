using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using ONITrainer.Ui;

namespace ONITrainer.Features
{
    // 工坊功能 · 研究队列：读取游戏原生 Techs 列表，按顺序用 AddTechToQueue 入队
    public class ResearchQueueForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, ACC = 0x36D6A4, TXT = 0xF2F5F8, SUB = 0x99A3B2, BORDER = 0x343C4A;

        readonly Bridge _bridge;
        readonly Action<string> _log;
        readonly List<TechEntry> _all = new List<TechEntry>();
        readonly List<string> _queue = new List<string>();
        ListBox _techList, _queueList;
        TextBox _search;
        Label _status;
        Button _btnAdd, _btnRemove, _btnUp, _btnDown, _btnApply, _btnRefresh;
        volatile bool _applying;

        public ResearchQueueForm(Bridge bridge, Action<string> log)
        {
            _bridge = bridge;
            _log = log;
            Text = "研究队列 · Workshop Features";
            ClientSize = new Size(660, 566);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            Font = new Font("Microsoft YaHei UI", 9F);
            Build();
            DpiHelper.ScaleLayout(this);
            LoadQueue();
            LoadTechs();
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void Build()
        {
            Controls.Add(new Label
            {
                Text = "科技入队（游戏原生 Research.AddTechToQueue，不直接写 complete）",
                ForeColor = C(ACC), Location = new Point(16, 12), Size = new Size(620, 22),
                Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold)
            });

            _search = new TextBox
            {
                Location = new Point(16, 44), Size = new Size(300, 24), BackColor = C(CARD), ForeColor = C(TXT)
            };
            _search.TextChanged += (s, e) => FillTechList();
            Controls.Add(_search);

            _btnRefresh = Btn("刷新目录", 326, 42, 92, 28, false);
            _btnRefresh.Click += (s, e) => LoadTechs();
            Controls.Add(_btnRefresh);

            Controls.Add(Lbl("科技目录", 16, 74));
            Controls.Add(Lbl("队列顺序（从上到下）", 356, 74));

            _techList = ListBoxAt(16, 96, 300, 392);
            _techList.DoubleClick += (s, e) => AddSelected();
            Controls.Add(_techList);

            _queueList = ListBoxAt(356, 96, 288, 392);
            Controls.Add(_queueList);

            _btnAdd = Btn("加入 →", 16, 496, 120, 30, true);
            _btnAdd.Click += (s, e) => AddSelected();
            Controls.Add(_btnAdd);

            _btnRemove = Btn("← 移除", 144, 496, 104, 30, false);
            _btnRemove.Click += (s, e) => RemoveSelected();
            Controls.Add(_btnRemove);

            _btnUp = Btn("上移", 356, 496, 76, 30, false);
            _btnUp.Click += (s, e) => MoveSelected(-1);
            Controls.Add(_btnUp);

            _btnDown = Btn("下移", 440, 496, 76, 30, false);
            _btnDown.Click += (s, e) => MoveSelected(1);
            Controls.Add(_btnDown);

            _btnApply = Btn("按顺序入队", 524, 496, 120, 30, true);
            _btnApply.Click += (s, e) => ApplyQueue();
            Controls.Add(_btnApply);

            _status = new Label
            {
                Text = "就绪", ForeColor = C(SUB), BackColor = C(CARD), BorderStyle = BorderStyle.FixedSingle,
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0),
                Location = new Point(16, 532), Size = new Size(628, 26), AutoEllipsis = true
            };
            Controls.Add(_status);
        }

        Label Lbl(string t, int x, int y)
        {
            return new Label { Text = t, ForeColor = C(SUB), Location = new Point(x, y), Size = new Size(280, 20) };
        }

        ListBox ListBoxAt(int x, int y, int w, int h)
        {
            return new ListBox
            {
                Location = new Point(x, y), Size = new Size(w, h), BackColor = C(CARD), ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false, HorizontalScrollbar = true,
                Font = new Font("Consolas", 9F)
            };
        }

        Button Btn(string t, int x, int y, int w, int h, bool accent)
        {
            Button b = new Button
            {
                Text = t, Location = new Point(x, y), Size = new Size(w, h), FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold), Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = accent ? C(0x59E5B8) : C(BORDER);
            b.BackColor = accent ? C(ACC) : C(0x2A3140);
            b.ForeColor = accent ? C(0x0E231C) : C(TXT);
            return b;
        }

        void LoadQueue()
        {
            _queue.Clear();
            _queue.AddRange(FeatureSettings.GetResearchQueue());
            FillQueueList();
        }

        void LoadTechs()
        {
            if (_bridge == null) { SetStatus(TrainerL10n.T("未连接游戏", "Not connected"), true); return; }
            string err;
            List<TechEntry> list = _bridge.TechList(out err);
            if (list == null)
            {
                SetStatus("读取科技目录失败：" + (err ?? "未知错误"), true);
                return;
            }
            _all.Clear();
            list.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));
            _all.AddRange(list);
            FillTechList();
            SetStatus("科技目录 " + _all.Count + " 项", false);
        }

        bool IsQueued(string id)
        {
            return _queue.Contains(id);
        }

        void FillTechList()
        {
          try
          {
            string q = _search != null ? _search.Text.Trim() : "";
            string keep = _techList.SelectedItem != null ? _techList.SelectedItem.ToString() : null;
            _techList.BeginUpdate();
            _techList.SelectedIndex = -1;   // 先清选择：防止可访问性/UIA 在 Clear 与 Add 之间读到越界索引
            _techList.Items.Clear();
            foreach (TechEntry t in _all)
            {
                if (q.Length > 0 && t.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                string text = (IsQueued(t.Id) ? "● " : "  ") + t.Id
                    + (t.Required.Length > 0 ? "   ← " + t.Required : "");
                _techList.Items.Add(text);
            }
            _techList.EndUpdate();
            if (keep != null)
                for (int i = 0; i < _techList.Items.Count; i++)
                    if (string.Equals(_techList.Items[i].ToString(), keep, StringComparison.Ordinal)) { _techList.SelectedIndex = i; break; }
          }
          catch (Exception e)
          {
            try { _techList.EndUpdate(); } catch { }
            SetStatus("科技列表刷新异常：" + e.Message, true);
          }
        }

        void FillQueueList()
        {
          try
          {
            _queueList.BeginUpdate();
            _queueList.SelectedIndex = -1;   // 同上：避免刷新瞬间留下越界选择
            _queueList.Items.Clear();
            for (int i = 0; i < _queue.Count; i++)
                _queueList.Items.Add((i + 1).ToString("00") + "  " + _queue[i]);
            _queueList.EndUpdate();
            FeatureSettings.SetResearchQueue(_queue);
          }
          catch (Exception e)
          {
            try { _queueList.EndUpdate(); } catch { }
            SetStatus("队列刷新异常：" + e.Message, true);
          }
        }

        string SelectedTechId()
        {
            string s = _techList.SelectedItem as string;
            if (string.IsNullOrEmpty(s)) return null;
            s = s.TrimStart('●', ' ');
            int cut = s.IndexOf("   ←", StringComparison.Ordinal);
            if (cut > 0) s = s.Substring(0, cut);
            return s.Trim();
        }

        void AddSelected()
        {
            string id = SelectedTechId();
            if (string.IsNullOrEmpty(id)) return;
            if (_queue.Contains(id)) { SetStatus("「" + id + "」已在队列中", false); return; }
            _queue.Add(id);
            FillQueueList();
            FillTechList();
            SetStatus("已加入 " + id + "（共 " + _queue.Count + " 项）", false);
        }

        void RemoveSelected()
        {
            int i = _queueList.SelectedIndex;
            if (i < 0 || i >= _queue.Count) return;
            string id = _queue[i];
            _queue.RemoveAt(i);
            FillQueueList();
            FillTechList();
            SetStatus("已移除 " + id, false);
        }

        void MoveSelected(int delta)
        {
            int i = _queueList.SelectedIndex;
            int j = i + delta;
            if (i < 0 || j < 0 || j >= _queue.Count) return;
            string tmp = _queue[i];
            _queue[i] = _queue[j];
            _queue[j] = tmp;
            FillQueueList();
            if (j >= 0 && j < _queueList.Items.Count) _queueList.SelectedIndex = j;
        }

        void ApplyQueue()
        {
            if (_applying) return;
            if (_queue.Count == 0) { SetStatus("队列为空", true); return; }
            if (_bridge == null) { SetStatus(TrainerL10n.T("未连接游戏", "Not connected"), true); return; }
            _applying = true;
            _btnApply.Enabled = false;
            List<string> snapshot = new List<string>(_queue);
            Thread t = new Thread(() =>
            {
                int ok = 0;
                string lastErr = "";
                try
                {
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        string err;
                        bool done = _bridge.QueueTech(snapshot[i], out err);
                        if (done) ok++;
                        else lastErr = snapshot[i] + " → " + (err ?? "失败");
                        Ui(() => SetStatus("入队 " + (i + 1) + "/" + snapshot.Count + "：" + snapshot[i], false));
                        Thread.Sleep(150);
                    }
                }
                catch (Exception e) { lastErr = e.Message; }
                finally
                {
                    int total = snapshot.Count;
                    Ui(() =>
                    {
                        SetStatus(ok == total
                            ? "已按顺序入队 " + ok + "/" + total + "（在游戏研究界面查看队列）"
                            : "入队 " + ok + "/" + total + "，首个失败：" + lastErr, ok != total);
                        if (_log != null) _log("[工坊] 研究队列入队 " + ok + "/" + total);
                        _applying = false;
                        _btnApply.Enabled = true;
                    });
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        void Ui(Action act)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) BeginInvoke(act);
                else act();
            }
            catch { }
        }

        void SetStatus(string text, bool warn)
        {
            if (_status == null) return;
            _status.Text = text;
            _status.ForeColor = warn ? C(0xF0747B) : C(SUB);
        }
    }
}
