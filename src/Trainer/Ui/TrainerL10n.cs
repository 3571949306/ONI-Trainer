using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ONITrainer.Ui
{
    public static class TrainerL10n
    {
        static readonly Dictionary<string, string> s_exact = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly ConditionalWeakTable<object, string> s_origText = new ConditionalWeakTable<object, string>();
        static readonly ConditionalWeakTable<object, object> s_hooked = new ConditionalWeakTable<object, object>();
        static readonly object s_marker = new object();

        [ThreadStatic]
        static bool s_applying;
        static bool s_subscribed;

        public static bool IsEnglish
        {
            get { return TrainerSettings.IsEnglish; }
        }

        public static string T(string zh, string en)
        {
            return IsEnglish ? en : zh;
        }

        public static string F(string zhFmt, string enFmt, params object[] args)
        {
            return string.Format(IsEnglish ? enFmt : zhFmt, args);
        }

        static TrainerL10n()
        {
            InitExactDictionary();
        }

        static void A(string zh, string en)
        {
            s_exact[zh] = en;
        }

        static void EnsureSubscribed()
        {
            if (s_subscribed) return;
            s_subscribed = true;
            TrainerSettings.LanguageChanged += OnLanguageChanged;
        }

        static void OnLanguageChanged()
        {
            ApplyAllOpenForms();
        }

        public static void ApplyAllOpenForms()
        {
            try
            {
                FormCollection open = Application.OpenForms;
                List<Form> snap = new List<Form>();
                for (int i = 0; i < open.Count; i++)
                    snap.Add(open[i]);

                for (int i = 0; i < snap.Count; i++)
                {
                    Form form = snap[i];
                    if (form == null || form.IsDisposed) continue;
                    if (form.InvokeRequired)
                    {
                        Form target = form;
                        try { target.BeginInvoke((Action)(delegate { ApplyToFormTree(target); })); }
                        catch { }
                    }
                    else
                    {
                        ApplyToFormTree(form);
                    }
                }
            }
            catch { }
        }

        public static void AttachAndApply(Form form)
        {
            if (form == null || form.IsDisposed) return;
            EnsureSubscribed();
            AttachRecursive(form);
            ApplyToFormTree(form);
        }

        public static void AttachMenuStrip(ToolStrip strip)
        {
            if (strip == null || strip.IsDisposed) return;
            EnsureSubscribed();
            AttachToolStripItems(strip.Items);
            ApplyToolStripItems(strip.Items);
        }

        static void AttachRecursive(Control c)
        {
            if (c == null || c.IsDisposed) return;
            object dummy;
            if (!s_hooked.TryGetValue(c, out dummy))
            {
                s_hooked.Add(c, s_marker);
                if (!(c is TextBoxBase) && !(c is NumericUpDown) && !(c is RichTextBox))
                {
                    string cur = c.Text ?? "";
                    if (ContainsCjk(cur) || cur.Length == 0)
                        CacheOriginal(c, cur);
                    c.TextChanged += OnControlTextChanged;
                }
                c.ControlAdded += OnControlAdded;

                ComboBox cb = c as ComboBox;
                if (cb != null)
                {
                    cb.FormattingEnabled = true;
                    cb.Format += OnComboFormat;
                }

                ListView lv = c as ListView;
                if (lv != null)
                {
                    for (int i = 0; i < lv.Columns.Count; i++)
                        CacheOriginal(lv.Columns[i], lv.Columns[i].Text ?? "");
                }

                DataGridView dgv = c as DataGridView;
                if (dgv != null)
                {
                    for (int i = 0; i < dgv.Columns.Count; i++)
                        CacheOriginal(dgv.Columns[i], dgv.Columns[i].HeaderText ?? "");
                    dgv.ColumnAdded += OnDgvColumnAdded;
                }

                if (c.ContextMenuStrip != null)
                    AttachToolStripItems(c.ContextMenuStrip.Items);

                ToolStrip ts = c as ToolStrip;
                if (ts != null)
                    AttachToolStripItems(ts.Items);
            }

            TabControl tabs = c as TabControl;
            if (tabs != null)
            {
                for (int i = 0; i < tabs.TabPages.Count; i++)
                    AttachRecursive(tabs.TabPages[i]);
            }

            for (int i = 0; i < c.Controls.Count; i++)
                AttachRecursive(c.Controls[i]);
        }

        static void AttachToolStripItems(ToolStripItemCollection items)
        {
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                ToolStripItem item = items[i];
                if (item == null) continue;
                object dummy;
                if (!s_hooked.TryGetValue(item, out dummy))
                {
                    s_hooked.Add(item, s_marker);
                    CacheOriginal(item, item.Text ?? "");
                    item.TextChanged += OnToolStripItemTextChanged;
                }
                ToolStripDropDownItem dd = item as ToolStripDropDownItem;
                if (dd != null && dd.DropDownItems != null)
                    AttachToolStripItems(dd.DropDownItems);
            }
        }

        static void CacheOriginal(object obj, string text)
        {
            if (obj == null) return;
            s_origText.Remove(obj);
            s_origText.Add(obj, text ?? "");
        }

        static void OnControlAdded(object sender, ControlEventArgs e)
        {
            if (e != null && e.Control != null)
            {
                AttachRecursive(e.Control);
                if (IsEnglish) ApplyToControlTree(e.Control);
            }
        }

        static void OnDgvColumnAdded(object sender, DataGridViewColumnEventArgs e)
        {
            if (e != null && e.Column != null)
            {
                CacheOriginal(e.Column, e.Column.HeaderText ?? "");
                if (IsEnglish)
                {
                    string orig;
                    if (s_origText.TryGetValue(e.Column, out orig) && !string.IsNullOrEmpty(orig))
                        e.Column.HeaderText = Translate(orig);
                }
            }
        }

        static void OnControlTextChanged(object sender, EventArgs e)
        {
            if (s_applying) return;
            Control c = sender as Control;
            if (c == null || c.IsDisposed) return;
            string cur = c.Text ?? "";
            if (ContainsCjk(cur))
            {
                CacheOriginal(c, cur);
                if (IsEnglish)
                {
                    string tr = Translate(cur);
                    if (!string.Equals(tr, cur, StringComparison.Ordinal))
                    {
                        s_applying = true;
                        try { c.Text = tr; }
                        finally { s_applying = false; }
                    }
                }
            }
            else if (!IsEnglish)
            {
                string prevOrig;
                if (s_origText.TryGetValue(c, out prevOrig))
                {
                    if (!string.Equals(Translate(prevOrig), cur, StringComparison.Ordinal))
                        CacheOriginal(c, cur);
                }
                else
                {
                    CacheOriginal(c, cur);
                }
            }
        }

        static void OnToolStripItemTextChanged(object sender, EventArgs e)
        {
            if (s_applying) return;
            ToolStripItem item = sender as ToolStripItem;
            if (item == null) return;
            string cur = item.Text ?? "";
            if (ContainsCjk(cur))
            {
                CacheOriginal(item, cur);
                if (IsEnglish)
                {
                    string tr = Translate(cur);
                    if (!string.Equals(tr, cur, StringComparison.Ordinal))
                    {
                        s_applying = true;
                        try { item.Text = tr; }
                        finally { s_applying = false; }
                    }
                }
            }
        }

        static void OnComboFormat(object sender, ListControlConvertEventArgs e)
        {
            if (!IsEnglish || e == null || e.Value == null) return;
            string s = e.Value.ToString();
            if (ContainsCjk(s))
                e.Value = Translate(s);
        }

        static void ApplyToFormTree(Form form)
        {
            if (form == null || form.IsDisposed) return;
            AttachRecursive(form);
            ApplyToControlTree(form);
            form.Invalidate(true);
        }

        static void ApplyToControlTree(Control c)
        {
            if (c == null || c.IsDisposed) return;
            if (!(c is TextBoxBase) && !(c is NumericUpDown) && !(c is RichTextBox))
            {
                string orig;
                if (s_origText.TryGetValue(c, out orig))
                {
                    string target = IsEnglish ? Translate(orig) : orig;
                    if (!string.Equals(c.Text ?? "", target ?? "", StringComparison.Ordinal))
                    {
                        s_applying = true;
                        try { c.Text = target; }
                        finally { s_applying = false; }
                    }
                }
            }

            ListView lv = c as ListView;
            if (lv != null)
            {
                for (int i = 0; i < lv.Columns.Count; i++)
                {
                    ColumnHeader col = lv.Columns[i];
                    string origCol;
                    if (s_origText.TryGetValue(col, out origCol))
                    {
                        string target = IsEnglish ? Translate(origCol) : origCol;
                        if (!string.Equals(col.Text ?? "", target ?? "", StringComparison.Ordinal))
                            col.Text = target;
                    }
                }
            }

            DataGridView dgv = c as DataGridView;
            if (dgv != null)
            {
                for (int i = 0; i < dgv.Columns.Count; i++)
                {
                    DataGridViewColumn col = dgv.Columns[i];
                    string origCol;
                    if (s_origText.TryGetValue(col, out origCol))
                    {
                        string target = IsEnglish ? Translate(origCol) : origCol;
                        if (!string.Equals(col.HeaderText ?? "", target ?? "", StringComparison.Ordinal))
                            col.HeaderText = target;
                    }
                }
            }

            ComboBox cb = c as ComboBox;
            if (cb != null && cb.IsHandleCreated)
            {
                try
                {
                    int idx = cb.SelectedIndex;
                    cb.BeginUpdate();
                    cb.Refresh();
                    cb.SelectedIndex = idx;
                    cb.EndUpdate();
                }
                catch { }
            }

            if (c.ContextMenuStrip != null)
                ApplyToolStripItems(c.ContextMenuStrip.Items);

            ToolStrip ts = c as ToolStrip;
            if (ts != null)
                ApplyToolStripItems(ts.Items);

            TabControl tabs = c as TabControl;
            if (tabs != null)
            {
                for (int i = 0; i < tabs.TabPages.Count; i++)
                    ApplyToControlTree(tabs.TabPages[i]);
                tabs.Invalidate();
            }

            for (int i = 0; i < c.Controls.Count; i++)
                ApplyToControlTree(c.Controls[i]);
        }

        static void ApplyToolStripItems(ToolStripItemCollection items)
        {
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                ToolStripItem item = items[i];
                if (item == null) continue;
                string orig;
                if (s_origText.TryGetValue(item, out orig))
                {
                    string target = IsEnglish ? Translate(orig) : orig;
                    if (!string.Equals(item.Text ?? "", target ?? "", StringComparison.Ordinal))
                    {
                        s_applying = true;
                        try { item.Text = target; }
                        finally { s_applying = false; }
                    }
                }
                ToolStripDropDownItem dd = item as ToolStripDropDownItem;
                if (dd != null && dd.DropDownItems != null)
                    ApplyToolStripItems(dd.DropDownItems);
            }
        }

        public static bool ContainsCjk(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch >= '\u4E00' && ch <= '\u9FFF') return true;
            }
            return false;
        }

        public static string Translate(string text)
        {
            if (!IsEnglish || string.IsNullOrEmpty(text)) return text;
            string found;
            if (s_exact.TryGetValue(text, out found)) return found;
            string trimmed = text.Trim();
            if (trimmed.Length != text.Length && s_exact.TryGetValue(trimmed, out found))
            {
                int lead = 0;
                while (lead < text.Length && char.IsWhiteSpace(text[lead])) lead++;
                int tail = text.Length;
                while (tail > lead && char.IsWhiteSpace(text[tail - 1])) tail--;
                return text.Substring(0, lead) + found + text.Substring(tail);
            }
            return TranslateDynamic(text);
        }

        static string TranslateDynamic(string s)
        {
            // Log tag prefixes
            if (s.StartsWith("[完成] ", StringComparison.Ordinal)) return "[Done] " + Translate(s.Substring(5));
            if (s.StartsWith("[就绪] ", StringComparison.Ordinal)) return "[Ready] " + Translate(s.Substring(5));
            if (s.StartsWith("[提示] ", StringComparison.Ordinal)) return "[Tip] " + Translate(s.Substring(5));
            if (s.StartsWith("[失败] ", StringComparison.Ordinal)) return "[Failed] " + Translate(s.Substring(5));
            if (s.StartsWith("[警告] ", StringComparison.Ordinal)) return "[Warn] " + Translate(s.Substring(5));
            if (s.StartsWith("[状态] ", StringComparison.Ordinal)) return "[Status] " + Translate(s.Substring(5));
            if (s.StartsWith("[未就绪] ", StringComparison.Ordinal)) return "[Wait] " + Translate(s.Substring(6));
            if (s.StartsWith("[取消] ", StringComparison.Ordinal)) return "[Canceled] " + Translate(s.Substring(5));
            if (s.StartsWith("[更新] ", StringComparison.Ordinal)) return "[Update] " + Translate(s.Substring(5));
            if (s.StartsWith("[保护] ", StringComparison.Ordinal)) return "[Backup] " + Translate(s.Substring(5));
            if (s.StartsWith("[执行中] ", StringComparison.Ordinal)) return "[Working] " + Translate(s.Substring(6));
            if (s.StartsWith("[详情] ", StringComparison.Ordinal)) return "[Detail] " + Translate(s.Substring(5));
            if (s.StartsWith("[部分完成] ", StringComparison.Ordinal)) return "[Partial] " + Translate(s.Substring(7));
            if (s.StartsWith("[实用] ", StringComparison.Ordinal)) return "[Tool] " + Translate(s.Substring(5));
            if (s.StartsWith("[工坊] ", StringComparison.Ordinal)) return "[Tool] " + Translate(s.Substring(5));
            if (s.StartsWith("[收藏] ", StringComparison.Ordinal)) return "[Favorite] " + Translate(s.Substring(5));
            if (s.StartsWith("[高级] ", StringComparison.Ordinal)) return "[Editor] " + Translate(s.Substring(5));

            // Dynamic readouts / patterns
            Match m;
            m = Regex.Match(s, @"^游戏状态：周期 (\d+)（本周期 ([0-9.]+)%） · 存活复制人 (\d+) 名(?: · 平均压力 ([^·]+) · 平均士气 (.+))?$");
            if (m.Success)
            {
                string r = string.Format("Colony: Cycle {0} ({1}%) · {2} Dupes", m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value);
                if (m.Groups[4].Success) r += string.Format(" · Avg Stress {0} · Avg Morale {1}", m.Groups[4].Value.Trim(), m.Groups[5].Value.Trim());
                return r;
            }
            m = Regex.Match(s, @"^游戏状态：已连接 · 存活复制人 (\d+) 名（周期读数不可用）(?: · 平均压力 ([^·]+) · 平均士气 (.+))?$");
            if (m.Success)
            {
                string r = string.Format("Colony: Connected · {0} Dupes", m.Groups[1].Value);
                if (m.Groups[2].Success) r += string.Format(" · Avg Stress {0} · Avg Morale {1}", m.Groups[2].Value.Trim(), m.Groups[3].Value.Trim());
                return r;
            }
            m = Regex.Match(s, @"^当前：(\d+(?:\.\d+)?)x（退出自动恢复）$");
            if (m.Success) return string.Format("Now: {0}x (resets on exit)", m.Groups[1].Value);

            m = Regex.Match(s, @"^已开启：(.+)$");
            if (m.Success) return "On: " + Translate(m.Groups[1].Value);

            m = Regex.Match(s, @"^已记住：(.+)$");
            if (m.Success) return "Saved: " + Translate(m.Groups[1].Value);

            m = Regex.Match(s, @"^拖动：(.+)$");
            if (m.Success) return "Set: " + Translate(m.Groups[1].Value);

            m = Regex.Match(s, @"^可用 (\d+) / (\d+)$");
            if (m.Success) return string.Format("Ready {0} / {1}", m.Groups[1].Value, m.Groups[2].Value);

            m = Regex.Match(s, @"^已收藏 (\d+)$");
            if (m.Success) return string.Format("Favorites: {0}", m.Groups[1].Value);

            m = Regex.Match(s, @"^已存 (\d+) 份$");
            if (m.Success) return string.Format("{0} saved", m.Groups[1].Value);

            m = Regex.Match(s, @"^可撤销 (\d+) 步$");
            if (m.Success) return string.Format("Undo ({0})", m.Groups[1].Value);

            m = Regex.Match(s, @"^全部科技解锁\s+\[(.+)\]$");
            if (m.Success) return string.Format("Unlock All Research  [{0}]", m.Groups[1].Value);

            m = Regex.Match(s, @"^全体技能点 \+1\s+\[(.+)\]$");
            if (m.Success) return string.Format("All Dupes +1 Skill Pt  [{0}]", m.Groups[1].Value);

            m = Regex.Match(s, @"^全体技能学满\s+\[(.+)\]$");
            if (m.Success) return string.Format("Max All Dupe Skills  [{0}]", m.Groups[1].Value);

            m = Regex.Match(s, @"^写入目标格\s+\[(.+)\]$");
            if (m.Success) return string.Format("Spawn at Target Cell  [{0}]", m.Groups[1].Value);

            m = Regex.Match(s, @"^选中科技路径\s+\[(.+)\]$");
            if (m.Success) return string.Format("Unlock Tech Prereqs  [{0}]", m.Groups[1].Value);

            m = Regex.Match(s, @"^按名字指定技能点…\s+\[(.+)\]$");
            if (m.Success) return string.Format("Give Skill Points by Dupe...  [{0}]", m.Groups[1].Value);

            m = Regex.Match(s, @"^排除特质\((\d+)\)…$");
            if (m.Success) return string.Format("Exclude Traits ({0})...", m.Groups[1].Value);

            m = Regex.Match(s, @"^上传记录\((\d+)\)$");
            if (m.Success) return string.Format("Upload ({0})", m.Groups[1].Value);

            m = Regex.Match(s, @"^上传全部记录 \((\d+)\)…$");
            if (m.Success) return string.Format("Upload All ({0})...", m.Groups[1].Value);

            m = Regex.Match(s, @"^自动推荐 \((\d+) 进程\)$");
            if (m.Success) return string.Format("Auto ({0} Workers)", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) 进程(?:（低占用）)?$");
            if (m.Success) return m.Groups[1].Value + " Worker(s)";

            m = Regex.Match(s, @"^共 (\d+) 名复制人$");
            if (m.Success) return string.Format("{0} Duplicants", m.Groups[1].Value);

            m = Regex.Match(s, @"^透(\d+)%$");
            if (m.Success) return "Op" + m.Groups[1].Value + "%";

            m = Regex.Match(s, @"^(\d+)\s*周期$");
            if (m.Success) return m.Groups[1].Value + " cycles";

            m = Regex.Match(s, @"^共 (\d+) 项$");
            if (m.Success) return m.Groups[1].Value + " items";

            // Targeted phrase replacements as graceful fallback for long compound strings
            string outStr = s;
            outStr = outStr.Replace("（", " (").Replace("）", ") ");
            outStr = outStr.Replace("「", "\"").Replace("」", "\"");
            outStr = outStr.Replace("。", ".").Replace("、", ", ").Replace("：", ": ");
            outStr = outStr.Replace("未开启", "Off").Replace("已开启", "On").Replace("未连接", "Disconnected");
            outStr = outStr.Replace("已连接存档", "Connected to Save").Replace("等待进入存档", "Waiting for Save");
            outStr = outStr.Replace("等待启动游戏", "Waiting for Game").Replace("已连接", "Connected");
            outStr = outStr.Replace("复制人", "Duplicants").Replace("间歇泉/火山", "Geysers / Volcanoes");
            outStr = outStr.Replace("小行星", "Asteroids").Replace("星群", "Cluster");
            outStr = outStr.Replace("关闭", "Close").Replace("保存", "Save").Replace("取消", "Cancel");
            outStr = outStr.Replace("刷新", "Refresh").Replace("应用", "Apply").Replace("确定", "OK");
            return outStr.Trim();
        }

        static void InitExactDictionary()
        {
            // MainForm header, tabs, status, buttons
            A("ONI 修改器", "ONI-Trainer");
            A("ONI 修改器  ·  Oxygen Not Included", "ONI-Trainer  ·  Oxygen Not Included");
            A("缺氧外部修改器 · 不装 Mod · 成就安全", "ONI External Trainer · No Mod · Achievement Safe");
            A("游戏状态：未连接", "Colony: Disconnected");
            A("开局种子筛选", "Seed Finder");
            A("浮窗", "Overlay");
            A("浮窗✓", "Overlay✓");
            A("设置", "Settings");
            A("● 等待启动游戏…", "● Waiting for game...");
            A("● 等待进入存档…", "● Waiting for save...");
            A("● 检测到游戏，正在等待启动…", "● Game detected, starting...");
            A("● 检测到 OniMoono 启动器，等待开始游戏…", "● Launcher detected, waiting for game...");
            A("● OniMoono 已开启沙盒，暂不支持连接", "● OniMoono Sandbox is enabled");
            A("● 权限不足，请以管理员运行", "● Access denied (run as Admin)");
            A("● 启动组件异常", "● Startup component error");
            A("● 正在连接游戏…", "● Connecting to game...");
            A("● 连接游戏失败", "● Failed to connect");
            A("● 游戏已运行 (Moono)，等待进入存档…", "● Game running (Moono), load a save...");
            A("● 游戏已运行，等待进入存档…", "● Game running, load a save...");
            A("● 已连接存档 (Moono) · 功能就绪", "● Save connected (Moono) · Ready");
            A("● 已连接存档 · 功能就绪", "● Save connected · Ready");

            A("执行记录", "Activity Log");
            A("实时反馈操作状态与结果（可在「设置」打开日志目录）", "Live status and action results (open log folder in Settings)");
            A("清空记录", "Clear Log");

            A("常用基础", "Quick Basics");
            A("复制人", "Duplicants");
            A("物质与世界", "Matter & World");
            A("工具与存档", "Tools & Saves");
            A("实用辅助", "Utility Suite");
            A("工坊功能", "Utility Suite");

            // Tab 1: Quick Basics
            A("科技解锁与游戏倍速", "Research Unlock & Game Speed");
            A("全部科技解锁  [F5]", "Unlock All Research  [F5]");
            A("选中科技路径  [F9]", "Unlock Tech Prereqs  [F9]");
            A("解锁后自动刷新建造菜单，无需重进", "Build menu refreshes automatically without reload");
            A("游戏倍速", "Game Speed");
            A("倍", "x");
            A("应用", "Apply");
            A("当前：1x（退出自动恢复）", "Now: 1x (resets on exit)");
            A("当前：1x（空格暂停 / Tab切速）", "Now: 1x (Space: Pause / Tab: Cycle)");
            A("⏸ 暂停", "⏸ Pause");
            A("▶ 继续", "▶ Play");
            A("Tab 切速", "Tab Cycle");
            A("速度设置", "Speed Settings");
            A("速度设置…", "Speed Settings...");
            A("研究计划 / 科技树…", "Research Planner...");
            A("解锁后自动刷新建造菜单，无需重进；也可按研究计划自动研发", "Build menu refreshes automatically; or auto-research via Research Planner");
            A("打印舱方案…", "Pod Presets...");
            A("无限刷选（持续保持就绪）", "Keep Printing Pod ready");
            A("工作效率 +", "Work +");
            A("不影响成就", "Achievement safe");
            A("5锁全开", "All 5 On");
            A("全关", "None");
            A("调温增量℃", "Delta °C");
            A("升温 (+Δ)", "Heat (+Δ)");
            A("降温 (-Δ)", "Cool (-Δ)");
            A("3×3 抽真空", "Vac 3×3");
            A("5×5 抽真空", "Vac 5×5");
            A("自动保护建筑", "Protects buildings");
            A("单格管道", "Empty Pipe");
            A("清液管", "Clear Liq");
            A("清气管", "Clear Gas");
            A("清理连通杂质", "Clear Mixed");
            A("抽空整段", "Empty Seg");
            A("开启喷泉周期浮窗", "Geyser Timer HUD");
            A("一键清理消息", "Clear Notices");
            A("清理消息", "Clear Msgs");
            A("关闭全部辅助浮窗", "Close All Overlays");
            A("速度设置 · 原版速度替换", "Speed Settings · Slot Map");
            A("替换游戏左上角 暂停 / 1× / 2× / 3×", "Remap HUD Pause / 1× / 2× / 3×");
            A("替换开关与快捷预设", "Toggle & Quick Presets");
            A("启用游戏原版速度替换（同步生效于左上角按钮、空格 / Tab 切速）", "Enable native speed replacement (HUD buttons & Space / Tab)");
            A("原版默认 (停/1/2/3)", "Vanilla (P/1/2/3)");
            A("常用提速 (停/1/3/6)", "Fast (P/1/3/6)");
            A("极速推图 (停/2/6/12)", "Turbo (P/2/6/12)");
            A("自定义各档位对应倍率（点击即保存并生效）", "Slot Mapping (Click to apply immediately)");
            A("原「暂停」", "Native Pause");
            A("原「1 倍速」", "Native 1×");
            A("原「2 倍速」", "Native 2×");
            A("原「3 倍速」", "Native 3×");
            A("暂停", "Pause");
            A("恢复原版默认", "Reset Vanilla");
            A("提示：即使将「原暂停」设为倍速，按 ESC 打开系统菜单时游戏仍会正常暂停；上方滑块与 1×~12× 按钮也可随时直接使用。", "Tip: Even if Native Pause is mapped to a speed, ESC / system menus still pause normally. Slider and 1×–12× buttons remain usable.");
            A("已暂停（当前档位）", "Paused (Slot)");
            A("启用游戏内迷你快捷浮窗（Alt+~ 显隐，Alt+Z 展开，Ctrl+Alt+~ 穿透）", "Enable in-game quick mini overlay (Alt+~ toggle, Alt+Z expand, Ctrl+Alt+~ pass-through)");
            A("切出游戏时自动隐藏浮窗", "Auto-hide overlay when game loses focus");

            A("复制人技能与打印舱", "Duplicant Skills & Printing Pod");
            A("全体技能点 +1  [F6]", "All Dupes +1 Skill Pt  [F6]");
            A("全体技能学满  [F7]", "Max All Dupe Skills  [F7]");
            A("按名字指定技能点…  [F10]", "Give Skill Points by Dupe...  [F10]");
            A("立即激活打印舱", "Activate Pod Now");
            A("无限刷选（持续保持打印舱就绪）", "Infinite Pod Reroll (keep pod ready)");
            A("移民重抽…", "Pod Reroll...");
            A("未开启", "Off");

            A("地图视野与喷泉分析", "Map Reveal & Geyser Analysis");
            A("揭开全图迷雾（含遗迹与间歇泉）", "Reveal Entire Map Fog & POIs");
            A("分析全部间歇泉 / 火山", "Analyze All Geysers / Volcanoes");
            A("间歇泉 / 火山编辑器…", "Geyser / Volcano Editor...");

            // Tab 2: Duplicants
            A("压力与士气调节", "Stress & Morale Controls");
            A("压力上限", "Stress Cap");
            A("%（0 = 无压力，持续校准）", "% (0 = zero stress, continuous)");
            A("关闭", "Off");
            A("士气加成", "Morale Bonus");
            A("点（普通 / 仿生人均支持）", "pts (Standard & Bionic Dupes)");
            A("士气需求上限", "Morale Need");
            A("点（0 = 无需求，不写存档）", "pts (0 = no need, non-persistent)");
            A("工作效率与复制人保护", "Work Speed & Duplicant Protection");
            A("工作效率", "Work Speed");
            A("建造挖掘 +50", "Build/Dig +50");
            A("极速 +200", "Turbo +200");
            A("恢复", "Reset");
            A("独立属性加成，不影响成就", "Attribute buff only, achievements safe");
            A("防死救援", "Anti-Death");
            A("防活埋脱困", "Anti-Burial");
            A("防淹死/窒息", "Anti-Drown");
            A("防困死回城", "Anti-Trap");
            A("防烫冻/免死", "Anti-Hazard");
            A("一键防死", "Protect All");
            A("立即解救", "Rescue Now");
            A("守护中", "Active");
            A("状态持续锁", "Vital Locks");
            A("生存持续锁", "Vital Locks");
            A("开启「防死救援」可防止复制人被活埋、淹死、困死或烫伤暴毙（兼容仿生人，不影响正常吃喝睡玩法）", "Enable Anti-Death to auto-rescue dupes from burial, drowning, getting trapped, or thermal death (Bionic supported; keeps normal needs intact)");
            A("不饿/满电", "No Hunger");
            A("不困", "Rest");
            A("不涨膀胱/无污", "No Bladder");
            A("不窒息", "Breath");
            A("满血/抗辐", "HP / Rad");
            A("立即补满全员", "Heal All Now");
            A("深度属性与特质编辑", "Advanced Attributes & Traits");
            A("打开属性与特质编辑器…", "Open Attribute & Trait Editor...");
            A("按名字指定技能点…", "Give Skill Points by Dupe...");
            A("打印舱方案…", "Pod Templates...");
            A("支持 12 维工作属性（含驾驶）、正负面特质、技能兴趣模板与打印舱候选套用", "Edit 12 attributes (incl. Piloting), traits, interest templates, and Printing Pod presets");

            // Tab 3: Matter & World
            A("目标格元素写入（支持气体 / 液体 / 任意自然固体块）", "Cell Element Spawner (Gas / Liquid / Natural Solid)");
            A("选择元素…", "Select Element...");
            A("（进入存档后自动加载）", "(Loads automatically in save)");
            A("相变边界：—", "Phase points: —");
            A("质量", "Mass");
            A("温度", "Temp");
            A("℃", "°C");
            A("写入目标格  [F8]", "Spawn at Target Cell  [F8]");
            A("覆盖自然固体砖(保建筑/中子质)", "Replace natural solids (protects tiles/neutronium)");
            A("快捷", "Quick");
            A("氧气", "Oxygen");
            A("水", "Water");
            A("石油", "Petroleum");
            A("超冷剂", "Super Coolant");
            A("液氢", "Liquid H2");
            A("泥土", "Dirt");
            A("深渊晶石", "Abyssalite");
            A("花岗岩", "Granite");
            A("★ 收藏循环", "★ Cycle Fav");

            A("格子微调、管道清杂与撤销", "Cell Tools, Conduit Cleaner & Undo");
            A("目标格工具", "Cell Tools");
            A("升温 +20℃", "Heat +20°C");
            A("降温 -20℃", "Cool -20°C");
            A("单格抽真空", "Vacuum Cell");
            A("作用于游戏内选中或悬停格，建筑/生物自动跳过", "Targets selected/hovered cell; skips buildings and critters");
            A("管道与撤销", "Conduits & Undo");
            A("抽空单格管道", "Empty Conduit Cell");
            A("清理连通段杂质", "Clean Mixed Conduit");
            A("抽空整段管道", "Empty Full Line");
            A("撤销操作", "Undo");
            A("暂无可撤销操作", "Nothing to undo");
            A("间歇泉与火山改造", "Geysers & Volcanoes");
            A("自定义喷孔产率 / 周期 / S-A-B-C 评级、替换种类及镜头定位", "Customize geyser output, dormancy/eruption cycles, S-A-B-C grade, replace type, or focus camera");

            // Tab 4: Tools & Saves
            A("存档状态与磁盘持久化快照（重开修改器仍可恢复）", "Save Status & Persistent Disk Snapshots");
            A("存档头：等待连接存档…", "Save header: Waiting for save...");
            A("存档头：进入存档后自动读取", "Save header: Loads automatically in save");
            A("创建快照", "Create Snapshot");
            A("恢复选中快照", "Restore Selected");
            A("删除选中", "Delete Selected");
            A("打开存档目录", "Open Save Folder");
            A("快照目录", "Snapshot Folder");
            A("尚未快照", "No snapshots");
            A("殖民地诊断与开局规划", "Colony Diagnostics & World Planning");
            A("殖民地卡顿诊断与无损清理…", "Colony Lag Diagnostics & Safe Cleanup...");
            A("开局种子筛选与地图预览…", "World Seed Finder & Map Preview...");
            A("同格合并碎片、飞行定位与开局规划", "Merge debris, jump & world plan");

            // Tab 5: Utility Suite (FeaturePage)
            A("进入存档后自动探测可用辅助功能 · 无需安装 Mod · 不修改游戏文件", "Colony utility tools auto-enabled inside a save · No Mod · Game files untouched");
            A("可用 0 / 12", "Ready 0 / 10");
            A("游戏连接状态", "Game Connection Status");
            A("● 未连接（进入存档后自动探测）", "● Not connected (auto-detects inside save)");
            A("● 游戏已连接 · 存档就绪 · 辅助功能可用", "● Game connected · Save ready · Utility tools active");
            A("● 游戏已连接 · 等待进入存档", "● Game connected · Waiting for save");
            A("● 正在初始化游戏连接…", "● Connecting to game...");
            A("重新探测", "Refresh Status");
            A("科研与元素", "Research & Elements");
            A("物流与补给", "Logistics & Supply");
            A("复制人与打印舱", "Dupes & Printing Pod");
            A("镜头与覆盖层", "Read-Only Overlays");
            A("实时辅助浮窗", "Live Helper Windows");
            A("研究队列", "Research Queue");
            A("科技入队、排序与自动推进", "Queue, reorder, and auto-advance research");
            A("禁止人力运送", "No Manual Delivery");
            A("仅限自动清扫器搬运，白名单优先", "Auto-Sweeper only with building whitelist priority");
            A("高效补给", "Efficient Supply");
            A("合并补货与滞回防抖低库存优先", "Batch refills & hysteresis priority for low stock");
            A("喷泉周期提示", "Geyser Cycle Tooltip");
            A("显示周期均产与活跃/休眠状态", "Show average yield and active/dormant countdown");
            A("移民候选重抽", "Immigrants Reroll");
            A("预览并替换下一批复制人", "Preview & reroll care package candidates");
            A("打印舱方案", "Pod Templates");
            A("属性、特质与压力反应模板", "Attribute, trait & reaction templates for dupes");
            A("增强信息卡", "Enhanced Info Card");
            A("鼠标悬停格建筑与库存信息浮窗", "Live cell material, buildings & storage window");
            A("气体分布浮窗", "Gas Distribution");
            A("按压力或温度显示气体分布", "Real-time gas pressure, oxygen & temperature map");
            A("实时地图覆盖", "Live Map Overlay");
            A("当前存档地形与 POI 实时地图", "Live terrain & geyser/dupe mini-map");
            A("自动化信号浮窗", "Automation Signals");
            A("只读显示信号网络与异常连接", "Read-only logic grid & fault diagnostics");
            A("打开…", "Open...");
            A("管理收藏…", "Manage...");
            A("可用", "Ready");
            A("规划中", "Planned");
            A("待连接", "Idle");
            A("运行中", "Running");
            A("自动套用", "Auto-Apply");
            A("已收藏 0", "Favorites: 0");
            A("打开右侧「打开…」可配置建筑黑白名单并查看拦截记录", "Click Open... to set building whitelist/rules and view blocked jobs");
            A("打开右侧「打开…」可调整补货阈值、滞回防抖与排除建筑", "Click Open... to tune refill thresholds, hysteresis & excluded buildings");
            A("当前为手动套用模式（点右侧「打开…」管理方案）", "Manual mode (click Open... to manage templates)");
            A("开启左侧开关或点右侧「打开…」即可启停此实时辅助浮窗", "Toggle switch or click Open... to launch this helper window");

            // SettingsForm
            A("设置与关于  ·  ONI Trainer", "Settings & About  ·  ONI-Trainer");
            A("功能、更新与关于", "Settings & About");
            A("01  高级功能开关", "01  Advanced Features");
            A("启用高级功能（开局喷泉筛选规则 + 地图纯元素/温度图层）", "Enable advanced features (geyser filter rules + element/temp map layers)");
            A("关闭（默认）：保持开局种子筛选界面简洁，保留「交互式地图预览 + 间歇泉/火山清单」。", "Off (default): Keep Seed Finder clean with interactive map & POI list.");
            A("开启：解锁「按间歇泉/火山数量、距离、产率与 S-A-B-C 评级多进程筛选」及\r\n  地图预览的「纯元素色 / 温度热力图切换与分类标注过滤」。", "On: Unlock multi-core geyser/POI filtering (count, distance, yield, S-A-B-C) and\r\n  Pure Element / Temperature Heatmap layers in Map Preview.");
            A("02  全局快捷键", "02  Global Hotkeys");
            A("启用全局快捷键", "Enable Global Hotkeys");
            A("点击按钮后按下新键；Delete/Backspace 禁用，Esc 取消", "Click a key, press new key; Del/Backspace=Off, Esc=Cancel");
            A("一键解锁全部科技：", "Unlock All Research:");
            A("全部复制人 +1 技能点：", "All Dupes +1 Skill Pt:");
            A("全员满级（全部精通）：", "Max All Dupe Skills:");
            A("鼠标位置刷资源：", "Spawn at Target Cell:");
            A("解锁选中科技前置路径：", "Unlock Tech Prereqs:");
            A("打开单个复制人技能编辑器：", "Open Dupe Skill Editor:");
            A("恢复默认 (F5 - F10)", "Reset Defaults (F5-F10)");
            A("03  实用体验、存档保护与更新", "03  Experience, Backups & Updates");
            A("游戏内浮动提示（使用快捷键或一键功能时在屏幕中弹窗提醒）", "In-game popups when triggering hotkeys or quick actions");
            A("每次加载存档首次执行修改前，自动备份当前 .sav 为 .bak", "Auto-backup .sav to .bak before first modification per load");
            A("启用迷你高透明浮窗（Alt+~ 显隐，Alt+Z 展开，Ctrl+Alt+~ 穿透，Alt+1/2/3 倍速）", "Enable mini transparent HUD (Alt+~ toggle, Alt+Z expand, Ctrl+Alt+~ click-through)");
            A("待机%", "Idle%");
            A("悬停%", "Hover%");
            A("悬停渐显", "Hover fade");
            A("切出游戏隐藏", "Hide out of game");
            A("启动时自动检查 GitHub 发布更新（默认关闭）", "Check GitHub updates on startup (off by default)");
            A("立即检查更新", "Check Updates");
            A("检查中…", "Checking...");
            A("04  关于", "04  About");
            A("开源仓库：", "GitHub:");
            A("打开日志目录", "Open Logs");
            A("功能引导", "Guide");
            A("保存", "Save");
            A("取消", "Cancel");
            A("请按键…", "Press key...");
            A("禁用", "Off");

            // OverlayForm (Desktop HUD)
            A("ONI · 未连接", "ONI · Offline");
            A("穿透", "Pass");
            A("已穿透", "Pass✓");
            A("常用", "Core");
            A("复制", "Dupes");
            A("世界", "World");
            A("工坊", "Tools");
            A("Alt+~ 显隐 · 滚轮调透明度 · Ctrl+Alt+~ 穿透", "Alt+~ Toggle · Wheel Opacity · Ctrl+Alt+~ Pass");
            A("压力=0", "0 Stress");
            A("士气+", "Morale+");
            A("需求=0", "Need=0");
            A("建造+50", "Work+50");
            A("立即打印舱", "Activate Pod");
            A("补满全员", "Heal All");
            A("全解锁科技", "All Research");
            A("揭全图迷雾", "Reveal Map");
            A("不涨膀胱", "No Bladder");
            A("满血抗辐", "Full HP");
            A("5锁全开", "All 5 On");
            A("防死保护", "Rescue");
            A("无限打印舱", "Infinite Pod");
            A("极速+200", "Turbo+200");
            A("技能+1", "Skill+1");
            A("全学满", "All Max");
            A("重抽…", "Reroll...");
            A("属性…", "Stats...");
            A("F8: 未选择 ↻", "F8: None ↻");
            A("立即刷", "Spawn");
            A("真空", "Vac");
            A("清管", "Clean");
            A("撤销", "Undo");
            A("分析全喷泉", "Scan Geysers");
            A("合并碎片", "Merge Debris");
            A("悬停游戏格子按 F8 或点上方工具即刻生效", "Hover a cell + press F8 or click tools above");
            A("信息卡", "InfoCard");
            A("喷泉提示", "Geysers");
            A("禁手搬", "NoManual");
            A("高效补给", "Supply");
            A("气体图", "GasMap");
            A("实时图", "LiveMap");
            A("自动化", "Logic");
            A("研究队列…", "Queue...");
            A("关全浮层", "Close All");
            A("主窗口", "Main UI");
            A("开关与主窗第5页双向同步 · 绝不抢游戏焦点", "Synced with Utility Suite tab · Never steals focus");
            A("展开 / 收起快捷面板 (Alt+Z)", "Expand / Collapse Panel (Alt+Z)");
            A("待机透明度", "Idle Opacity");
            A("切换鼠标穿透 (Ctrl+Alt+~)", "Toggle Click-Through (Ctrl+Alt+~)");
            A("离开后自动淡出", "Auto-Fade on Leave");
            A("操作后自动收起为胶囊", "Auto-Collapse After Action");
            A("停靠到顶部居中", "Dock Top-Center");
            A("打开修改器主窗口", "Show Main Trainer Window");
            A("隐藏浮窗 (Alt+~ 唤回)", "Hide HUD (Alt+~ to Restore)");

            // ConfirmDialog / AppUpdater
            A("请确认 · ONI 修改器", "Confirm · ONI-Trainer");
            A("请确认", "Confirm");
            A("继续", "Continue");
            A("发现新版本  ·  ONI 修改器", "Update Available  ·  ONI-Trainer");
            A("更新说明", "Release Notes");
            A("打开发布页", "Open Releases");
            A("立即下载并更新", "Download & Update");
            A("稍后", "Later");
            A("取消下载", "Cancel Download");

            // Subforms: DupeSkillForm / DupeEditorForm / ElementPickerForm / GeyserEditorForm / DiagnosticsForm
            A("指定复制人技能点", "Give Skill Points by Dupe");
            A("搜索名字", "Search Name");
            A("技能点数量", "Skill Points");
            A("添加技能点", "Give Points");
            A("支持普通复制人和仿生人；默认 +1，可调 1–100；每人上限 50 点。", "Works for Standard & Bionic Dupes; default +1, range 1-100, cap 50.");

            A("高级工具 · 复制人属性与特质编辑器", "Duplicant Attribute & Trait Editor");
            A("当前复制人", "Duplicants");
            A("刷新列表", "Refresh List");
            A("读取中…", "Loading...");
            A("工作属性等级（0 ~ 99，含驾驶共 12 项）", "Work Attributes (0-99, 12 skills incl. Piloting)");
            A("应用全部属性", "Apply All Attributes");
            A("一键全部设为 20 级", "Set All to 20");
            A("拥有与添加特质（绿=正面 红=负面，点选查看说明）", "Traits (Green=Positive, Red=Negative, select to view)");
            A("点选上方已拥有特质或下方待添加特质，即可查看其游戏效果说明。", "Click any current or available trait to see its description.");
            A("新增特质", "Add Trait");
            A("添加选中特质", "Add Trait");
            A("移除选中特质", "Remove Trait");
            A("建造", "Construction");
            A("挖掘", "Digging");
            A("机械", "Machinery");
            A("运动", "Athletics");
            A("科学", "Science");
            A("烹饪", "Cooking");
            A("医疗", "Medicine");
            A("力量", "Strength");
            A("创作", "Creativity");
            A("农业", "Farming");
            A("畜牧", "Ranching");
            A("驾驶", "Piloting");

            A("选择元素", "Select Element");
            A("分类", "State");
            A("全部", "All");
            A("固体", "Solid");
            A("液体", "Liquid");
            A("气体", "Gas");
            A("☆ 收藏", "☆ Favorite");
            A("★ 已收藏", "★ Favorited");
            A("只看收藏", "Favorites Only");
            A("确定", "OK");
            A("选择后回到主界面设置质量/温度，鼠标移到目标格按 F8 或点「在鼠标格刷出」", "Select an element, set mass/temp on main tab, hover a cell and press F8");

            A("高级工具 · 存档内间歇泉 / 火山编辑器", "In-Save Geyser / Volcano Editor");
            A("类别", "Type");
            A("全部类别", "All Types");
            A("水泉/液泉", "Water / Liquid");
            A("气体喷口", "Gas Vents");
            A("金属火山", "Metal Volc.");
            A("定位镜头", "Focus Camera");
            A("一键全部分析", "Analyze All");
            A("读取存档喷孔中…", "Loading geysers...");
            A("存档内已发现 / 已生成间歇泉与火山（点击编辑）", "Geysers & Volcanoes in Save (click to edit)");
            A("当前喷孔实时属性与官方边界范围", "Selected Geyser Properties & Game Bounds");
            A("请在左侧选择一座间歇泉或火山", "Select a geyser or volcano on the left");
            A("产率与喷发周期参数修改（边界 0% ~ 100% 对应官方理论下限 ~ 上限，永久写入存档）", "Yield & Cycle Tuning (0%-100% maps to game bounds, saved permanently)");
            A("快捷预设：", "Presets:");
            A("满产 (100%)", "Max (100%)");
            A("S 级 (95%)", "S-Tier (95%)");
            A("中位 (50%)", "Mid (50%)");
            A("下限 (0%)", "Min (0%)");
            A("随机", "Random");
            A("活跃期产率 (rateRoll)", "Active Rate (rateRoll)");
            A("活跃期占比 (yearPct)", "Active Ratio (yearPct)");
            A("单次喷发占比 (iterPct)", "Erupt % (iterPct)");
            A("单次周期长 (iterLen)", "Erupt Len (iterLen)");
            A("大周期总长 (yearLen)", "Cycle Len (yearLen)");
            A("修改后预计：—", "Projected: —");
            A("应用时同时标记为已分析", "Mark as Analyzed");
            A("应用产率与周期修改", "Apply Yield & Cycle Changes");
            A("替换喷孔 / 火山种类（保留中子物质底座与上方产率设置）", "Replace Geyser Type (keeps neutronium & sliders)");
            A("替换种类 / 在选中格新增喷泉与火山", "Replace Type / Spawn at Selected Tile");
            A("新增时自动铺设中子物质底座并清开占地", "Auto-place neutronium base & clear footprint");
            A("提示：「在选中格新增」将按上方产率参数，在游戏内鼠标左键选中的白色虚线格刷出目标喷泉/火山；「替换」会原地重建并保留中子物质底座。", "Tip: Spawn places the geyser on the in-game selected tile (white dashed box) using the sliders above; Swap rebuilds in-place.");
            A("在选中格新增", "Spawn Here");
            A("撤销上次新增", "Undo Last");
            A("删除选中喷孔…", "Delete Selected...");
            A("目标种类", "New Type");
            A("提示：替换会销毁当前喷孔并在原坐标重建目标种类（不破坏下方中子物质）。", "Note: Rebuilds target geyser at same tile without touching neutronium.");
            A("替换为选中种类…", "Replace Selected Type...");

            // 生物与蛋生成器
            A("生物与蛋生成（好吃哈奇及变种 / 幼崽 / 成体 / 数据磁盘）", "Creature & Egg Spawner (Hatch variants / babies / adults / data banks)");
            A("生物与蛋生成器…", "Creature & Egg Spawner...");
            A("走游戏原生孵化 / 产蛋链路，自动拒绝固体格与建筑格，可撤销最近一次生成", "Uses the game's own hatch/lay-egg path; solid & building tiles are rejected; last spawn is undoable");
            A("生物与蛋生成 · 蛋 / 幼崽 / 成体 / 数据磁盘", "Creature & Egg Spawner · Eggs / Babies / Adults / Data Banks");
            A("可生成对象（官方名称 · 按当前 DLC 过滤）", "Spawnable Entries (official names, filtered by active DLC)");
            A("蛋", "Eggs");
            A("幼崽", "Babies");
            A("成体", "Adults");
            A("数据磁盘", "Data Banks");
            A("刷新生物目录", "Refresh Catalog");
            A("生成设置", "Spawn Settings");
            A("用指定坐标", "Use coordinates");
            A("生成到目标格", "Spawn at Target");
            A("定位该格", "Focus Tile");
            A("撤销生成", "Undo");
            A("不勾选坐标时用游戏鼠标格（修改器抢焦点时自动改用游戏内选中格）；固体格 / 建筑格 / 太空格会被拒绝。",
                "Without coordinates the in-game cursor tile is used (falls back to the in-game selection when the trainer has focus); solid, building and space tiles are rejected.");
            A("先在列表里选一个对象。蛋会自然孵化，幼崽会长大，成体可直接产蛋。",
                "Pick an entry: eggs hatch on their own, babies grow up, adults can lay eggs.");

            A("殖民地卡顿诊断与无损清理  ·  ONI Trainer", "Colony Lag Diagnostics & Safe Cleanup  ·  ONI-Trainer");
            A("殖民地卡顿源诊断与清理", "Colony Lag Diagnostics & Cleanup");
            A("立即采样", "Sample Now");
            A("同格无损合并碎片", "Safe Merge Debris (Same-Cell)");
            A("飞往最密碎片区", "Jump to Densest Pile");
            A("导出 CSV", "Export CSV");
            A("地面碎片堆", "Ground Debris Piles");
            A("小动物（含飞行）", "Critters (Flying)");
            A("喷气服", "Atmo/Jet Suits");
            A("气液混合度", "Mixed Cells");
            A("液+气管格数", "Conduit Cells");
            A("已加载小行星", "Loaded Worlds");
            A("地面碎片排行（Top 10）", "Top 10 Ground Debris");
            A("物品 / 材料", "Item / Material");
            A("堆数", "Piles");
            A("总质量 (kg)", "Total Mass (kg)");
            A("各小行星负载分布（双击或选中后点击「飞往最密碎片区」）", "World Load Breakdown (double-click to jump camera)");
            A("散落堆数", "Debris Piles");
            A("生物数", "Critters");
            A("管道格数", "Conduit Cells");
            A("最密格堆数", "Densest Cell");
            A("每 3 秒自动采样（只读；关闭可减少主线程占用）", "Auto-sample every 3s (read-only)");
            A("点击「立即采样」查看各星球实时负载", "Click 'Sample Now' to inspect world load");

            // SeedFinder / MapPreview / Starmap / ClusterOverview / ResourceLedger / CommunitySeed / History
            A("开局种子 / 星球特质筛选器  ·  Oxygen Not Included", "World Seed & Trait Finder  ·  Oxygen Not Included");
            A("开局种子筛选器", "World Seed Finder");
            A("按本机 DLC 与游戏规则模拟开局，后台自动筛选星球特质", "Simulate worldgen by local DLCs & filter traits/geysers");
            A("规则预设", "Presets");
            A("社区库", "Community DB");
            A("读取游戏设置", "Read Game Setup");
            A("选择游戏目录…", "Game Folder...");
            A("检测游戏目录中…", "Detecting game folder...");
            A("开局环境设置（自动识别本机 DLC，可手动调整）", "Startup Setup (auto-detected DLCs)");
            A("已启用 DLC", "Active DLCs");
            A("修改 DLC 开关将实时更新可选星群", "Changing DLCs updates available clusters");
            A("小行星风格", "Style");
            A("选择星群", "Cluster");
            A("保留坐标后缀", "Keep Suffix");
            A("星群行星（点击选择要定制的行星）", "Cluster Worlds (select to customize)");
            A("行星特质定制（必选特质）", "World Traits (Required)");
            A("请先在左侧选择一颗行星", "Select a world on the left first");
            A("要求该行星无特质", "Require No Traits");
            A("排除特质(0)…", "Exclude Traits (0)...");
            A("清空本星", "Clear World");
            A("清空全部", "Clear All");
            A("筛选控制与结果坐标（粘贴进游戏「坐标」框即可应用）", "Filter Controls & Result Coordinate");
            A("开始后台筛选", "Start Search");
            A("换下一个种子", "Next Seed");
            A("目的地坐标", "Coordinate");
            A("复制坐标", "Copy Coord");
            A("复制种子", "Copy Seed");
            A("预览地图", "Preview Map");
            A("历史/收藏", "History/Favs");
            A("纯种子：—", "Seed: —");
            A("高级功能：按间歇泉 / 火山 / 遗迹筛选（支持离线多进程极速筛选）", "Advanced: Filter by Geysers / Volcanoes / POIs (Multi-Core)");
            A("目标行星", "World");
            A("泉/火山类型", "POI / Geyser");
            A("至少 ≥", "Min >=");
            A("至多 ≤", "Max <=");
            A("个", "");
            A("距起点 ≤", "Dist <=");
            A("格", "tiles");
            A("均产 ≥", "Yield >=");
            A("不限", "Any");
            A("仅 S 级 (≥85%)", "S-Tier (>=85%)");
            A("A 级以上 (≥65%)", "A-Tier+ (>=65%)");
            A("B 级以上 (≥35%)", "B-Tier+ (>=35%)");
            A("添加条件", "Add Rule");
            A("并行进程", "Workers");
            A("眼冒金星！", "Spaced Out!");
            A("寒霜行星包", "Frosty Planet");
            A("仿生增幅包", "Bionic");
            A("史前行星包", "Prehistoric");
            A("汪洋行星包", "Water Planet");

            A("自适应", "Fit");
            A("适应", "Fit");
            A("重生成", "Regenerate");
            A("整星群总览", "Cluster Overview");
            A("导出高清图", "Export HD PNG");
            A("导出全星群", "Export Cluster");
            A("★ 收藏", "★ Favorite");
            A("☆ 已收藏", "☆ Favorited");
            A("太空星图", "Starmap");
            A("准备加载…", "Loading...");
            A("高级图层", "Layers");
            A("生态地形", "Biome Map");
            A("纯元素色", "Elements");
            A("温度热力图", "Temp Heatmap");
            A("导出种子战报", "Export Report PNG");
            A("间歇泉 / 火山 / 遗迹清单", "Geysers / Volcanoes / POIs");
            A("重试生成", "Retry");
            A("取消导出", "Cancel Export");
            A("资源总账", "Resource Ledger");
            A("开始/继续扫描", "Start/Resume Scan");
            A("导出全星群大图", "Export Cluster Map");
            A("停止", "Stop");
            A("小行星", "World");
            A("归属", "Owner");
            A("状态", "Status");
            A("尺寸", "Size");
            A("水/气/油", "Water/Gas/Oil");
            A("遗迹/故事", "POI/Story");
            A("重点特质 / S-A 级喷孔亮点", "Traits & Top S/A Tier Geysers");
            A("待扫描", "Pending");
            A("完成", "Done");
            A("失败", "Failed");
            A("重新计算", "Recalculate");
            A("耗氧口径", "O2 Profile");
            A("保守预留", "Reserve");
            A("类型", "Category");
            A("数量", "Count");
            A("流体均产 kg/s", "Fluid Avg kg/s");
            A("等效纯水 kg/s", "Water Eq kg/s");
            A("金属均产 g/s", "Metal Avg g/s");
            A("发电潜能 W", "Power W");
            A("副产水 kg/s", "Byproduct H2O");
            A("说明", "Notes");
            A("太空星图 · 小行星与战略 POI 分布", "DLC Starmap · Worlds & Strategic POIs");
            A("适应视角", "Fit View");
            A("重新生成", "Regenerate");
            A("导出高分 PNG", "Export HD PNG");
            A("名称", "Name");
            A("距离", "Distance");
            A("类别 / 资源", "Type / Resources");

            A("种子历史与收藏夹  ·  ONI Seed Vault", "Seed History & Favorites  ·  ONI Seed Vault");
            A("候选种子历史 & 持久化收藏夹", "Seed History & Persistent Favorites");
            A("我的收藏（持久保存）", "My Favorites");
            A("本次会话历史", "Session History");
            A("坐标", "Coordinate");
            A("特质 / 间歇泉摘要", "Traits / Geyser Summary");
            A("备注", "Note");
            A("记录时间", "Time");
            A("载入并预览地图", "Load & Preview Map");
            A("应用到主窗口", "Send to Seed Finder");
            A("★ 收藏/取消收藏", "★ Toggle Favorite");
            A("编辑备注…", "Edit Note...");
            A("删除收藏", "Delete Favorite");

            A("社区种子快速索引库 (GitHub)", "Community Seed Index (GitHub)");
            A("同步社区索引", "Sync Index");
            A("数据源设置…", "Source Settings...");
            A("导入数据包…", "Import Bundle...");
            A("只看匹配筛选条件", "Only Show Matches");
            A("仅显示满足当前筛选器条件", "Only Show Matching Seeds");
            A("搜索", "Search");
            A("种子坐标", "Coordinate");
            A("行星特质（全星群）", "World Traits (Cluster)");
            A("已索引喷孔 / 火山 / 遗迹（不含预览图）", "Indexed Geysers / Volcanoes / POIs");
            A("来源", "Source");
            A("应用并预览地图", "Apply & Preview");
            A("填入筛选器", "Fill Seed Finder");
            A("上传全部筛选记录 (0)…", "Upload All (0)...");

            // Feature subforms
            A("研究队列 · Workshop Features", "Research Queue · Utility Suite");
            A("刷新目录", "Refresh Techs");
            A("科技目录", "Tech Catalog");
            A("队列顺序（从上到下）", "Queue Order (Top to Bottom)");
            A("加入 →", "Add →");
            A("← 移除", "← Remove");
            A("上移", "Move Up");
            A("下移", "Move Down");
            A("按顺序入队", "Apply Queue");
            A("就绪", "Ready");

            A("增强信息卡 · 工坊功能", "Enhanced Info Card · Utility Suite");
            A("坐标 (—, —)", "Cell (—, —)");
            A("穿", "Pass");
            A("物质：等待鼠标/选中格子…", "Element: Hover or select a cell...");
            A("环境：菌落 — · 光照 — lx · 辐射 —", "Env: Germs — · Light — lx · Rad —");
            A("建筑：无", "Building: None");
            A("房间：—", "Room: —");
            A("电网：—", "Power: —");
            A("自动化：—", "Logic: —");
            A("库存：无", "Storage: None");
            A("实体：无", "Entities: None");
            A("5 Hz 光标格实时采样 · 滚轮调透明度 · 拖动顶栏移动", "5 Hz cell sampling · Wheel=Opacity · Drag top bar");

            A("喷泉周期提示 · 工坊功能", "Geyser Cycle Tooltip · Utility Suite");
            A("喷泉周期提示 · 5 Hz", "Geyser Cycle Tooltip · 5 Hz");
            A("跟随屏幕中心 30% 范围喷泉（关后手动选）", "Follow geyser within 30% of screen center");
            A("跟随镜头 6 格内喷泉（关后手动选）", "Follow geyser within 30% of screen center");
            A("等待喷泉数据…", "Waiting for geyser data...");
            A("等待中", "Waiting");
            A("位置：—", "Location: —");
            A("初始化…", "Initializing...");

            A("禁止人力运送 · 自动清扫器优先（工坊功能）", "No Manual Delivery · Sweeper Priority");
            A("规则模式", "Mode");
            A("按建筑列表禁止（推荐）", "Block Listed Buildings (Recommended)");
            A("全建筑禁止，仅白名单放行", "Block All Except Whitelist");
            A("停用并恢复", "Disable & Restore");
            A("仅清扫器覆盖到的建筑才禁止手搬", "Block only within Sweeper range");
            A("紧急/建造/维修/医疗/喂食始终放行", "Allow Urgent/Build/Repair/Med/Ranch");
            A("开启时立即中止已在手搬的小人", "Cancel active manual deliveries immediately");
            A("建筑规则（白名单优先级最高）", "Building Rules (Whitelist Highest Priority)");
            A("刷新存档建筑", "Refresh Buildings");
            A("设为禁止手搬", "Set No-Manual");
            A("设为★白名单", "Set ★ Whitelist");
            A("恢复默认放行", "Reset Default");
            A("一键加入常用清扫器配套建筑", "Add Common Sweeper Buildings");
            A("拦截与取消原因记录", "Blocked & Canceled Log");
            A("刷新运行状态", "Refresh Status");

            A("高效补给 · 合并补货与滞回防抖（工坊功能）", "Efficient Supply · Batch & Hysteresis");
            A("保存并应用", "Save & Apply");
            A("停用并恢复原值", "Disable & Restore");
            A("补给合并与滞回防抖参数", "Batch Supply & Hysteresis Settings");
            A("单次补货触发阈值 (%)", "Refill Trigger (%)");
            A("低库存优先阈值 (%)", "Low-Stock Priority (%)");
            A("滞回防抖回差 (%)", "Hysteresis Band (%)");
            A("低库存优先级加权", "Low-Stock Boost");
            A("合并同设备重复空闲搬运（保留最大量，5 秒防抖）", "Merge duplicate idle errands (5s debounce)");
            A("排除优化的建筑（跳过以下建筑，保留其游戏原补货节奏）", "Excluded Buildings");
            A("刷新建筑", "Refresh");
            A("加入排除", "Exclude");
            A("移除选中排除", "Remove Selected");
            A("清空排除列表", "Clear List");
            A("实时状态与优化记录", "Live Status & Supply Log");

            A("打印舱方案 · 自定义小人模板", "Pod Templates · Custom Duplicant Presets");
            A("默认方案", "Default Template");
            A("打开打印舱时自动套用（覆盖手动）", "Auto-apply when opening Printing Pod");
            A("当前：手动套用", "Mode: Manual");
            A("停用自动并恢复", "Disable Auto-Apply");
            A("已保存方案", "Saved Templates");
            A("新建方案", "New");
            A("复制当前", "Duplicate");
            A("删除方案…", "Delete...");
            A("保存修改", "Save Changes");
            A("方案名", "Name");
            A("适用型号", "Model");
            A("普通复制人", "Standard Dupe");
            A("仿生复制人", "Bionic Dupe");
            A("启用随机范围 [小~大]", "Random range [Min~Max]");
            A("12 维初始属性等级（0 ~ 99）", "12 Starting Attributes (0-99)");
            A("全部归零", "All 0");
            A("推荐 5~10", "5~10");
            A("全部置 20", "All 20");
            A("技能偏好 / 兴趣（最多 3 项）", "Interests (max 3)");
            A("添加", "Add");
            A("特质与反应（自动校验互斥/DLC）", "Traits & Reactions (DLC/conflict checked)");
            A("添加 / 移除", "Add / Remove");
            A("压力反应", "Stress Response");
            A("愉悦反应", "Joy Response");
            A("保持系统默认随机", "Keep Game Random");
            A("已有小人", "Live Dupe");
            A("应用到已有小人…", "Apply to Live Dupe...");
            A("首个小人槽", "First Dupe Slot");
            A("打印舱槽位 1", "Pod Slot 1");
            A("打印舱槽位 2", "Pod Slot 2");
            A("打印舱槽位 3", "Pod Slot 3");
            A("应用到候选槽", "Apply to Pod Slot");
            A("重骰样例", "Roll Preview");

            A("移民候选重抽 · 工坊功能", "Immigrants Reroll · Utility Suite");
            A("打印舱状态", "Printing Pod Status");
            A("● 等待读取…", "● Waiting...");
            A("刷新候选", "Refresh Slots");
            A("全部重抽预览", "Reroll All Preview");
            A("放弃暂存", "Discard Staged");
            A("确认替换到游戏", "Apply Staged to Game");
            A("型号", "Model");
            A("跟随", "Auto");
            A("普通", "Standard");
            A("仿生", "Bionic");
            A("偏好", "Interest");
            A("任意", "Any");
            A("重抽预览", "Reroll Preview");
            A("确认替换此槽", "Apply Slot");

            A("气体分布浮窗 · 只读压力与温度（工坊功能）", "Gas Distribution · Pressure & Temperature");
            A("等待采样", "Waiting...");
            A("当前活动星球", "Current Active World");
            A("视图", "View");
            A("按气体元素", "By Element");
            A("按气压分布", "By Pressure");
            A("按气体温度", "By Temperature");
            A("按氧气含量", "By O2 / pO2");
            A("筛选", "Filter");
            A("全部气体", "All Gases");
            A("立即刷新", "Refresh Now");
            A("刷新率", "Rate");
            A("4 Hz (快)", "4 Hz (Fast)");
            A("2.5 Hz (推荐)", "2.5 Hz (Default)");
            A("1 Hz (省资源)", "1 Hz (Light)");
            A("精度", "Step");
            A("每格 (最细)", "1x1 (Fine)");
            A("隔 1 格", "2x2 Step");
            A("隔 3 格 (省)", "4x4 (Light)");
            A("点击穿透", "Click-Through");
            A("窗口置顶", "Always on Top");
            A("半透明显示", "Translucent");
            A("当前星球气体 / 液体总量排行", "World Gas / Liquid Mass Totals");

            A("实时地图覆盖 · 只读总览与跳转（工坊功能）", "Live Map Overlay · Terrain & Jump");
            A("等待加载", "Loading...");
            A("底图模式", "Map Mode");
            A("元素地貌", "Element Biome");
            A("温度热力", "Temperature");
            A("透视（忽略迷雾）", "X-Ray (Ignore Fog)");
            A("标出间歇泉/火山", "Show Geysers");
            A("标出复制人位置", "Show Dupes");
            A("星球目标列表（双击条目跳镜头）", "World Targets (double-click to jump)");
            A("间歇泉 / 火山（金点）", "Geysers / Volcanoes (Gold)");
            A("存活复制人（绿普通 / 蓝仿生）", "Living Dupes (Green/Blue)");

            A("自动化信号浮窗 · 只读信号诊断（工坊功能）", "Automation Signals · Logic Diagnostics");
            A("仅高亮异常网络", "Highlight Faults Only");
            A("网络与异常诊断清单（双击跳镜头）", "Logic Networks & Faults (double-click to jump)");
            A("定位游戏镜头到选中网络", "Jump Camera to Selected Network");
            A("按钮", "Button");

            A("高效补给 · 搬运与自动清扫器优化", "Efficient Supply · Delivery & Auto-Sweeper");
            A("设备储量扩容、负重/自动清扫器增强、断料插队与可选传送补料", "Capacity, carry/sweeper boosts, urgent jump & optional refill");
            A("未开启 · 设备按游戏原版逻辑运行", "Disabled · Machines use vanilla supply logic");
            A("开启并应用", "Enable & Apply");
            A("停用并还原", "Disable & Restore");
            A("一键选择后勤模式（点一下自动配好全部参数）", "One-Click Logistics Modes");
            A("通俗参数微调（想改哪里调哪里）", "Simple Tuning Options");
            A("全图缺料雷达 · 实时监控", "Shortage Radar · Live Monitor");
            A("设备储量扩容", "Machine Cap");
            A("复制人搬运负重", "Dupe Carry");
            A("自动清扫器", "Sweeper");
            A("快断料自动插队", "Urgent Boost");
            A("仅插队关键设备（发电 / 供氧 / 净水 / 食物 / 畜牧）", "Critical only (Power / O2 / Water / Food / Ranch)");
            A("合并同一台机器的重复待领单（减少小人白跑）", "Merge duplicate idle fetch chores");
            A("每次补货尽量一趟补满（治好小人零碎送一点）", "Fill to full capacity on each delivery");
            A("📡 全图缺料雷达", "📡 Shortage Radar");
            A("📋 优化记录", "📋 Activity Log");
            A("🎯 飞过去", "🎯 Locate");
            A("⚡ 立刻补满", "⚡ Refill Now");
            A("🚫 跳过此类", "🚫 Skip Type");
            A("🔄 刷新", "🔄 Refresh");
            A("原版省跑腿", "Eco");
            A("高效物流", "Fast");
            A("超级后勤", "Super");
            A("自动传送补料", "Auto Refill");

            A("小动物与蛋生成（好吃哈奇及变种 / 幼崽 / 成体 / 数据磁盘）", "Critter & Egg Spawner (Hatch variants / babies / adults / data banks)");
            A("小动物与蛋生成器…", "Critter & Egg Spawner…");
            A("默认落在选中格虚线框内，不挡牧场建筑，仅拒绝固体砖与太空，支持撤销", "Defaults to selected dashed-box tile; allows ranch buildings, rejects solids & space, supports undo");
            A("小动物与蛋生成 · 蛋 / 幼崽 / 成体 / 数据磁盘", "Critter & Egg Spawner · Eggs / Babies / Adults / Data Banks");
            A("类别", "Type");
            A("全部", "All");
            A("蛋", "Eggs");
            A("幼崽", "Babies");
            A("成体", "Adults");
            A("数据磁盘", "Data Banks");
            A("搜索", "Search");
            A("刷新目录", "Refresh Catalog");
            A("读取游戏小动物目录中…", "Loading critter catalog...");
            A("可生成对象（官方名称 · 按当前 DLC 过滤）", "Spawnable Entries (Official names · Filtered by DLC)");
            A("生成设置", "Spawn Options");
            A("位置", "Target");
            A("选中格（虚线框，推荐）", "Selected Tile (Dashed Box, Rec)");
            A("镜头中心附近", "Near Camera Center");
            A("打印舱旁", "Near Printing Pod");
            A("指定坐标 (X, Y)", "Coordinates (X, Y)");
            A("生成时已驯化", "Spawn Tamed");
            A("生成到目标格", "Spawn at Target");
            A("定位该格", "Locate Tile");
            A("撤销生成", "Undo Spawn");
            A("不挡牧场建筑，仅拒绝固体砖与太空。数据磁盘单堆最多 500。", "Allows ranch buildings; rejects solids & space. Data Banks stack up to 500.");
            A("撤销栈：空", "Undo stack: empty");

            A("目标格写入（元素 / 小动物与蛋 / 数据磁盘）", "Tile Spawner (Elements / Critters & Eggs / Data Banks)");
            A("选择物质 / 生物…", "Browse Matter / Critters…");
            A("自定义快捷", "Customize");
            A("自定义快捷元素栏", "Customize Quick Bar");
            A("物质与生物浏览器", "Matter & Critter Browser");
            A("固体", "Solid");
            A("液体", "Liquid");
            A("气体", "Gas");
            A("生物", "Critter");
            A("建造", "Build");
            A("金属/矿石", "Metal/Ore");
            A("燃料/能源", "Fuel");
            A("食物/烹饪", "Food");
            A("农业/牧场", "Farm");
            A("过滤/升华", "Filter/Sub");
            A("冰/稀有", "Ice/Rare");
            A("水基", "Water");
            A("燃料/油", "Fuel/Oil");
            A("冷却液", "Coolant");
            A("食物/农业", "Food/Farm");
            A("熔融", "Molten");
            A("可呼吸", "Breathable");
            A("燃料/发电", "Fuel/Power");
            A("农业/工业", "Ind/Farm");
            A("高温蒸汽", "Hot Vapor");
            A("模组管理器", "Mod Manager");
            A("模组管理与更新", "Mod Manager & Updater");
            A("统一管理已安装模组、启停排序、预设方案与 Steam 创意工坊更新", "Enable/disable, reorder, presets & Steam Workshop updates");
            A("模组管理器与统一更新", "Mod Manager & Updater");
            A("一键更新全部", "Update Outdated");
            A("强制更新选中", "Sync Selected");
            A("全部启用", "Enable All");
            A("全部禁用", "Disable All");
            A("保留本修改器", "Keep self");
            A("打开模组目录", "Mods Dir");
            A("保存当前为方案", "Save Preset");
            A("应用方案", "Apply");
            A("删除方案", "Delete");
            A("DLC 管理器", "DLC Manager");
            A("管理与更新", "Management & Updates");
            A("火箭与太空", "Rockets & Space");
            A("火箭与太空辅助", "Rocket Assist");
            A("选中火箭一键补满燃料/氧化剂/舱内氧气，支持航速倍增与一键直达", "Refill fuel/oxidizer/cabin O2, speed boost & instant arrival");
            A("识别全部 7 个官方扩展与装扮包，支持预设方案与依赖防呆提示", "All 7 DLCs with presets & save/mod dependency warnings");
            A("本体+装扮", "Base+Cosmetic");
            A("仅眼冒金星", "SO Only");
            A("依赖提醒", "Dependency");
            A("保存当前方案", "Save Preset");
            A("植物与种子", "Seeds");
            A("物品与文物", "Items/Art.");
            A("产煤", "Coal");
            A("产油/塑", "Oil/Plast");
            A("产金属", "Metal");
            A("发光", "Glow");
            A("寒霜", "Frosty");
            A("史前", "Prehist.");
            A("水生", "Aquatic");
            A("粮食", "Crop");
            A("装饰", "Decor");
            A("实用/工业", "Utility");
            A("DLC专属", "DLC Only");
            A("装备/服装", "Suits");
            A("太空文物", "Artifacts");
            A("食物", "Food");
            A("药物", "Medicine");
            A("特殊道具", "Special");
            A("种子", "Seeds");
            A("物品", "Items");
            A("工具", "Tool");
            A("DLC 管理", "DLC Manager");
            A("DLC 管理器（扩展与装扮包）", "DLC Manager (Expansions & Cosmetics)");
            A("识别全部 7 个官方扩展与装扮包，支持一键启用/关闭并重启生效", "Manage all 7 official expansions & cosmetic packs");
            A("中子装扮包", "Neutronium Cosmetics Pack");
            A("经典小动物装扮包", "Classic Critter Cosmetics Pack");
            A("玩法扩展", "Expansion");
            A("装扮包", "Cosmetic");
            A("刷新状态", "Refresh");
            A("全部启用已购", "Enable Owned");
            A("仅本体(全关)", "Base Only");
            A("打开配置目录", "Config Dir");
            A("保存并重启游戏", "Restart Game");
            A("启用 / 禁用选中", "Toggle Selected");
            A("启用选中 DLC", "Enable Selected");
            A("禁用选中 DLC", "Disable Selected");
            A("选择特质后点「开始后台筛选」；留空后缀默认 -0-0-0（可粘贴游戏坐标）", "Pick traits then click Start Search; empty suffix defaults to -0-0-0");
            A("本地索引就绪（筛选时自动检索）", "Local index ready (auto-searched during filter)");
        }
    }
}
