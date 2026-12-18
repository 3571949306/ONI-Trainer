using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ONITrainer.Features;

namespace ONITrainer
{
    public class ElementPickerForm : Form
    {
        const int BG = 0x111318, CARD = 0x1B1F28, ACC = 0x36D6A4, TXT = 0xF2F5F8, SUB = 0x99A3B2;
        readonly List<Elem> _all;
        public Elem Selected;
        ComboBox _cat;
        TextBox _search;
        ListBox _list;
        Label _count;
        Button _btnFav;
        CheckBox _chkOnlyFav;

        public ElementPickerForm(List<Elem> all, Elem current)
        {
            _all = all;
            Selected = current;
            Text = "选择元素";
            Size = new Size(520, 594);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = C(BG);
            Font = new Font("Microsoft YaHei UI", 9F);
            Build();
            DpiHelper.ScaleLayout(this);
            RefreshList();
            if (Selected != null) SelectItem(Selected);
            RefreshFavButton();
        }

        Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        void Build()
        {
            Controls.Add(new Label { Text = "分类", ForeColor = C(TXT), Location = new Point(20, 22), Size = new Size(40, 24) });
            _cat = new ComboBox
            {
                Location = new Point(62, 20), Size = new Size(150, 26), DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = C(CARD), ForeColor = C(TXT), FlatStyle = FlatStyle.Flat
            };
            _cat.Items.AddRange(new object[] { "全部", "固体", "液体", "气体" });
            _cat.SelectedIndex = 0;
            _cat.SelectedIndexChanged += (s, e) => RefreshList();
            Controls.Add(_cat);

            Controls.Add(new Label { Text = "搜索", ForeColor = C(TXT), Location = new Point(230, 22), Size = new Size(40, 24) });
            _search = new TextBox { Location = new Point(272, 20), Size = new Size(220, 26), BackColor = C(CARD), ForeColor = C(TXT) };
            _search.TextChanged += (s, e) => RefreshList();
            Controls.Add(_search);

            _list = new ListBox
            {
                Location = new Point(20, 60), Size = new Size(472, 350), BackColor = C(CARD), ForeColor = C(TXT),
                BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false, HorizontalScrollbar = true,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 20
            };
            _list.MouseDoubleClick += (s, e) => { if (_list.SelectedItem != null) Confirm(); };
            _list.DrawItem += List_DrawItem;
            _list.SelectedIndexChanged += (s, e) => RefreshFavButton();
            Controls.Add(_list);

            _btnFav = new Button
            {
                Text = "☆ 收藏", Location = new Point(20, 416), Size = new Size(120, 28), FlatStyle = FlatStyle.Flat,
                BackColor = C(0x323642), ForeColor = C(TXT), Cursor = Cursors.Hand,
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold)
            };
            _btnFav.FlatAppearance.BorderColor = C(ACC);
            _btnFav.FlatAppearance.BorderSize = 1;
            _btnFav.Click += (s, e) => ToggleFavorite();
            Controls.Add(_btnFav);

            _chkOnlyFav = new CheckBox
            {
                Text = "只看收藏", ForeColor = C(TXT), BackColor = C(BG),
                Location = new Point(150, 421), Size = new Size(96, 20)
            };
            _chkOnlyFav.CheckedChanged += (s, e) => RefreshList();
            Controls.Add(_chkOnlyFav);

            _count = new Label { Text = "", ForeColor = C(SUB), Location = new Point(252, 421), Size = new Size(240, 20) };
            Controls.Add(_count);

            Button ok = new Button
            {
                Text = "确定", Location = new Point(252, 456), Size = new Size(116, 32), FlatStyle = FlatStyle.Flat,
                BackColor = C(ACC), ForeColor = C(0x0E231C), Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            ok.FlatAppearance.BorderSize = 0;
            ok.Click += (s, e) => Confirm();
            Controls.Add(ok);

            Button cancel = new Button
            {
                Text = "取消", Location = new Point(376, 456), Size = new Size(116, 32), FlatStyle = FlatStyle.Flat,
                BackColor = C(0x323642), ForeColor = C(TXT), Cursor = Cursors.Hand
            };
            cancel.FlatAppearance.BorderSize = 0;
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            Label hint = new Label
            {
                Text = "选择后回到主界面设置质量/温度，鼠标移到目标格按 F8 或点「在鼠标格刷出」",
                ForeColor = C(SUB), Location = new Point(20, 496), Size = new Size(472, 36)
            };
            Controls.Add(hint);
        }

        static string StateName(int s)
        {
            int b = s & 3;
            if (b == 0) return "真空";
            if (b == 1) return "气体";
            if (b == 2) return "液体";
            return "固体";
        }

        bool MatchCat(Elem el)
        {
            int b = el.State & 3;
            switch (_cat.SelectedIndex)
            {
                case 1: return b == 3;
                case 2: return b == 2;
                case 3: return b == 1;
                default: return true;
            }
        }

        void RefreshList()
        {
            string q = _search.Text.Trim();
            string selName = _list.SelectedItem != null ? ((Elem)_list.SelectedItem).Name : null;
            bool onlyFav = _chkOnlyFav != null && _chkOnlyFav.Checked;
            List<Elem> favs = new List<Elem>();
            List<Elem> others = new List<Elem>();
            foreach (Elem el in _all)
            {
                if (!MatchCat(el)) continue;
                if (q.Length > 0 && el.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                bool isFav = FavoriteResources.Contains(el.Hash);
                if (onlyFav && !isFav) continue;
                if (isFav) favs.Add(el);
                else others.Add(el);
            }
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (Elem el in favs) _list.Items.Add(el);
            foreach (Elem el in others) _list.Items.Add(el);
            _list.EndUpdate();
            _count.Text = "共 " + _list.Items.Count + " 项"
                + (favs.Count > 0 ? "（收藏 " + favs.Count + "）" : "")
                + (q.Length > 0 ? "（匹配「" + q + "」）" : "");
            if (_list.Items.Count > 0)
            {
                int idx = 0;
                if (selName != null)
                    for (int i = 0; i < _list.Items.Count; i++)
                        if (((Elem)_list.Items[i]).Name == selName) { idx = i; break; }
                _list.SelectedIndex = idx;
            }
            else
            {
                _list.SelectedIndex = -1;
            }
            RefreshFavButton();
        }

        void List_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _list.Items.Count) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush bg = new SolidBrush(selected ? C(0x2E3A4E) : C(CARD)))
                e.Graphics.FillRectangle(bg, e.Bounds);
            Elem el = _list.Items[e.Index] as Elem;
            if (el == null) return;
            string text = (FavoriteResources.Contains(el.Hash) ? "★ " : "   ") + el.ToString();
            using (SolidBrush fg = new SolidBrush(selected ? C(0xFFFFFF) : C(TXT)))
                e.Graphics.DrawString(text, e.Font ?? Font, fg,
                    new RectangleF(e.Bounds.X + 4, e.Bounds.Y + 2, e.Bounds.Width - 8, e.Bounds.Height - 2));
        }

        void RefreshFavButton()
        {
            if (_btnFav == null) return;
            Elem el = _list.SelectedItem as Elem;
            bool fav = el != null && FavoriteResources.Contains(el.Hash);
            _btnFav.Text = fav ? "★ 已收藏" : "☆ 收藏";
            _btnFav.BackColor = fav ? C(0x1F4A3C) : C(0x323642);
            _btnFav.ForeColor = fav ? C(ACC) : C(TXT);
        }

        void ToggleFavorite()
        {
            Elem el = _list.SelectedItem as Elem;
            if (el == null)
            {
                MessageBox.Show(this, "请先选择要收藏的元素。", "ONI 修改器", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            bool nowFav = FavoriteResources.Toggle(el.Hash);
            RefreshList();
            for (int i = 0; i < _list.Items.Count; i++)
                if (((Elem)_list.Items[i]).Hash == el.Hash) { _list.SelectedIndex = i; break; }
            _list.Invalidate();
            RefreshFavButton();
        }

        void SelectItem(Elem el)
        {

            int b = el.State & 3;
            if (b == 3) _cat.SelectedIndex = 1;
            else if (b == 2) _cat.SelectedIndex = 2;
            else if (b == 1) _cat.SelectedIndex = 3;
            else _cat.SelectedIndex = 0;
            RefreshList();
            for (int i = 0; i < _list.Items.Count; i++)
                if (((Elem)_list.Items[i]).Name == el.Name) { _list.SelectedIndex = i; return; }
        }

        void Confirm()
        {
            Elem el = _list.SelectedItem as Elem;
            if (el == null)
            {
                MessageBox.Show(this, "请先从列表中选择一个元素。", "ONI 修改器", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Selected = el;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
