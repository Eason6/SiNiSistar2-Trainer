using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sanctum.Status;

namespace SiNiSistar2Trainer
{
    internal sealed class TrainerTabs : TabControl
    {
        internal TrainerTabs()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.BgAbyss);
            for (int i = 0; i < TabCount; i++)
            {
                var rect = GetTabRect(i);
                bool current = i == SelectedIndex;
                if (current)
                {
                    using (var bg = new SolidBrush(Theme.CardHeaderBg))
                        e.Graphics.FillRectangle(bg, rect);
                    int line = Math.Max(2, rect.Height / 15);
                    using (var accent = new SolidBrush(Theme.VioletMain))
                        e.Graphics.FillRectangle(accent, rect.Left, rect.Bottom - line, rect.Width, line);
                }

                TextRenderer.DrawText(e.Graphics, TabPages[i].Text, Font, rect, current ? Theme.TextPrimary : Theme.TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                if (current && Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(rect, -3, -3));
            }
        }
    }

    internal sealed partial class StatusPage
    {
        readonly Button faq = new FeedbackButton();
        StatusFaq faqWindow;
        readonly TextBox search = new TextBox();
        readonly RichTextBox description = new RichTextBox();
        readonly ComboBox filter = new ComboBox();
        readonly Label section = new Label(), location = new Label(), selection = new Label(), matches = new Label();
        readonly ToolTip tips = new ToolTip();
        float scale;
        bool rendering;
        const string NoAction = "—";
        int Px(int n)
        {
            return (int)Math.Round(n * scale);
        }

        Padding Pad(int x, int y)
        {
            return new Padding(Px(x), Px(y), Px(x), Px(y));
        }

        static TableLayoutPanel Band(int columns, int rowCount)
        {
            var band = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                ColumnCount = columns,
                RowCount = rowCount
            };
            if (rowCount == 1)
                band.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            return band;
        }

        static void LabelStyle(Label l, Color color)
        {
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.AutoEllipsis = true;
            l.ForeColor = color;
            l.Margin = Padding.Empty;
        }

        void SetColumns(TableLayoutPanel band, params int[] widths)
        {
            foreach (int width in widths)
                band.ColumnStyles.Add(width < 0 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.Absolute, Px(width)));
        }

        void DarkCombo(ComboBox combo, string accessibleName)
        {
            combo.AccessibleName = accessibleName;
            combo.Dock = DockStyle.Fill;
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.DrawMode = DrawMode.OwnerDrawFixed;
            combo.ItemHeight = Px(20);
            combo.FlatStyle = FlatStyle.Flat;
            combo.BackColor = Theme.InputBg;
            combo.ForeColor = Theme.TextPrimary;
            combo.Margin = Pad(2, 2);
            combo.DrawItem += (sender, e) =>
            {
                if (e.Index < 0)
                    return;
                bool selected = (e.State & DrawItemState.Selected) != 0;
                using (var b = new SolidBrush(selected ? Theme.BtnStoneHover : Theme.InputBg))
                    e.Graphics.FillRectangle(b, e.Bounds);
                var rect = Rectangle.Inflate(e.Bounds, -Px(4), 0);
                TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), combo.Font, rect, Theme.TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if ((e.State & DrawItemState.Focus) != 0)
                    e.DrawFocusRectangle();
            };
        }

        void StyleButton(Button b, string label, bool primary)
        {
            b.Text = b.AccessibleName = label;
            b.Dock = DockStyle.Fill;
            b.Margin = Pad(2, 2);
            b.Padding = Padding.Empty;
            b.UseVisualStyleBackColor = false;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = primary ? Theme.VioletDark : Theme.CardBg;
            b.ForeColor = Theme.TextPrimary;
            b.FlatAppearance.BorderColor = primary ? Theme.BorderBright : Theme.BorderSubtle;
            b.FlatAppearance.MouseOverBackColor = Theme.BtnStoneHover;
        }

        void BuildLayout()
        {
            Dock = DockStyle.Fill;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.BgAbyss;
            ForeColor = Theme.TextPrimary;
            var body = new Font("Microsoft YaHei UI", 9f);
            Font = body;
            using (var g = CreateGraphics())
                scale = Math.Max(1f, g.DpiX / 96f);
            var heading = new Font(body.FontFamily, 14f, FontStyle.Bold);
            var strong = new Font(body, FontStyle.Bold);
            var layout = Band(1, 7);
            layout.Padding = Pad(12, 8);
            SetColumns(layout, -1);
            foreach (int h in new[]
            {
                71,
                32,
                33,
                43,
                -1,
                90,
                32
            }

            )
                layout.RowStyles.Add(h < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, Px(h)));
            var header = Band(2, 2);
            header.BackColor = Theme.CardHeaderBg;
            header.Padding = Pad(12, 5);
            SetColumns(header, -1, 132);
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            LabelStyle(section, Theme.TextPrimary);
            section.Font = heading;
            LabelStyle(state, Theme.VioletSoft);
            state.TextAlign = ContentAlignment.MiddleRight;
            LabelStyle(location, Theme.TextSecondary);
            header.Controls.Add(section, 0, 0);
            header.Controls.Add(state, 1, 0);
            header.Controls.Add(location, 0, 1);
            header.SetColumnSpan(location, 2);
            layout.Controls.Add(header, 0, 0);
            var folders = Band(3, 1);
            SetColumns(folders, 67, -1, 84);
            var folderCaption = new Label
            {
                Text = "游戏目录"
            };
            LabelStyle(folderCaption, Theme.TextSecondary);
            DarkCombo(paths, "游戏安装目录");
            StyleButton(browse, "选择目录", false);
            folders.Controls.Add(folderCaption, 0, 0);
            folders.Controls.Add(paths, 1, 0);
            folders.Controls.Add(browse, 2, 0);
            layout.Controls.Add(folders, 0, 1);
            var actions = Band(5, 1);
            SetColumns(actions, 100, 92, 76, 92, -1);
            StyleButton(launch, "启动游戏", true);
            StyleButton(init, "初始化", false);
            StyleButton(retry, "刷新", false);
            StyleButton(faq, "常见问题", false);
            faq.Click += delegate { OpenFaq(); };
            tips.SetToolTip(retry, "重新读取状态，重试缺失的数据");
            actions.Controls.Add(launch, 0, 0);
            actions.Controls.Add(init, 1, 0);
            actions.Controls.Add(retry, 2, 0);
            actions.Controls.Add(faq, 3, 0);
            layout.Controls.Add(actions, 0, 2);
            var tools = Band(4, 1);
            tools.Padding = new Padding(0, Px(7), 0, Px(3));
            SetColumns(tools, 45, -1, 104, 65);
            var find = new Label
            {
                Text = "搜索"
            };
            LabelStyle(find, Theme.TextSecondary);
            var input = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BtnStone,
                Padding = Pad(7, 4),
                Margin = Pad(2, 2)
            };
            search.BorderStyle = BorderStyle.None;
            search.Dock = DockStyle.Fill;
            search.BackColor = input.BackColor;
            search.ForeColor = Theme.TextPrimary;
            search.HandleCreated += (s, e) => SetCue(search.Handle, 0x1501, IntPtr.Zero, "名称或 ID");
            search.AccessibleName = "按状态名或 ID 搜索";
            tips.SetToolTip(search, "输入游戏名称、社区名称或状态 ID；按 Esc 清空");
            search.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && search.TextLength > 0)
                {
                    search.Clear();
                    e.SuppressKeyPress = true;
                }
            };
            input.Controls.Add(search);
            DarkCombo(filter, "筛选状态");
            filter.Items.AddRange(new object[] { "全部状态", "已开启", "有风险" });
            filter.SelectedIndex = 0;
            LabelStyle(matches, Theme.TextSecondary);
            matches.TextAlign = ContentAlignment.MiddleRight;
            tools.Controls.Add(find, 0, 0);
            tools.Controls.Add(input, 1, 0);
            tools.Controls.Add(filter, 2, 0);
            tools.Controls.Add(matches, 3, 0);
            layout.Controls.Add(tools, 0, 3);
            BuildGrid();
            layout.Controls.Add(grid, 0, 4);
            var info = Band(1, 2);
            SetColumns(info, -1);
            info.BackColor = Theme.CardHeaderBg;
            info.Padding = Pad(9, 5);
            info.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(25)));
            info.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            LabelStyle(selection, Theme.VioletSoft);
            selection.Font = strong;
            description.Multiline = true;
            description.ReadOnly = true;
            description.BorderStyle = BorderStyle.None;
            description.Dock = DockStyle.Fill;
            description.BackColor = info.BackColor;
            description.ForeColor = Theme.TextPrimary;
            description.DetectUrls = false;
            description.ScrollBars = RichTextBoxScrollBars.Vertical;
            description.AccessibleName = "状态说明和风险";
            info.Controls.Add(selection, 0, 0);
            info.Controls.Add(description, 0, 1);
            layout.Controls.Add(info, 0, 5);
            LabelStyle(outcome, Theme.TextSecondary);
            layout.Controls.Add(outcome, 0, 6);
            outcome.TextChanged += (s, e) => tips.SetToolTip(outcome, outcome.Text);
            Controls.Add(layout);
            search.TextChanged += (s, e) => ApplyFilter();
            filter.SelectedIndexChanged += (s, e) => ApplyFilter();
            Disposed += (s, e) =>
            {
                if (faqWindow != null) faqWindow.Close();
                tips.Dispose();
                heading.Dispose();
                strong.Dispose();
                body.Dispose();
            };
        }

        void OpenFaq()
        {
            if (faqWindow != null && !faqWindow.IsDisposed)
            {
                if (faqWindow.WindowState == FormWindowState.Minimized) faqWindow.WindowState = FormWindowState.Normal;
                faqWindow.Activate();
                return;
            }
            int index = grid.CurrentCell == null ? -1 : grid.CurrentCell.RowIndex;
            int id = rows != null && index >= 0 && index < rows.Count ? rows[index].Id : 0;
            faqWindow = new StatusFaq(id, Screen.FromControl(this).WorkingArea);
            faqWindow.FormClosed += delegate { faqWindow = null; };
            faqWindow.Show(FindForm());
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SetCue(IntPtr window, int message, IntPtr showWhenFocused, string text);
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == (Keys.Control | Keys.F))
            {
                search.Focus();
                search.SelectAll();
                return true;
            }

            return base.ProcessCmdKey(ref msg, key);
        }

        void BuildGrid()
        {
            grid.AccessibleName = "异常状态列表";
            grid.Dock = DockStyle.Fill;
            grid.Margin = Padding.Empty;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.AllowUserToResizeColumns = false;
            grid.MultiSelect = false;
            grid.RowHeadersVisible = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.BorderStyle = BorderStyle.None;
            grid.EnableHeadersVisualStyles = false;
            grid.BackgroundColor = Theme.CardBg;
            grid.GridColor = Theme.BorderSubtle;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = Px(28);
            grid.RowTemplate.Height = Px(30);
            grid.DefaultCellStyle.BackColor = Theme.CardBg;
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(27, 24, 36);
            grid.DefaultCellStyle.ForeColor = Theme.TextPrimary;
            grid.DefaultCellStyle.SelectionBackColor = Theme.VioletDark;
            grid.DefaultCellStyle.SelectionForeColor = Theme.TextPrimary;
            grid.DefaultCellStyle.Padding = new Padding(Px(6), 0, 0, 0);
            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.BtnStone;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.TextSecondary;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(Px(6), 0, 0, 0);
            grid.Columns.Add("name", "状态名称");
            grid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            grid.Columns.Add("level", "当前等级");
            grid.Columns[1].Width = Px(86);
            foreach (var title in new[]
            {
                "开关",
                "降级",
                "升级"
            }

            )
                grid.Columns.Add(new DataGridViewButtonColumn { HeaderText = title, Width = Px(title == "开关" ? 62 : 46), FlatStyle = FlatStyle.Flat });
            foreach (DataGridViewColumn c in grid.Columns)
                c.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.CellPainting += PaintAction;
            grid.CellFormatting += (s, e) =>
            {
                if (rows == null || e.RowIndex < 0 || e.RowIndex >= rows.Count)
                    return;
                var r = rows[e.RowIndex];
                if (e.ColumnIndex == 0 && r.Risk.Length > 0)
                    e.CellStyle.ForeColor = Theme.GoldAntique;
                if (e.ColumnIndex == 1)
                    e.CellStyle.ForeColor = r.Level > 0 ? Theme.VioletSoft : Theme.TextSecondary;
            };
        }

        void PaintAction(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 2)
                return;
            e.PaintBackground(e.ClipBounds, true);
            string text = Convert.ToString(e.FormattedValue);
            var rect = Rectangle.Inflate(e.CellBounds, -Px(4), -Px(4));
            bool usable = text != NoAction && text.Length > 0;
            if (usable)
            {
                using (var b = new SolidBrush(e.ColumnIndex == 2 ? Theme.VioletDark : Theme.BtnStone))
                    e.Graphics.FillRectangle(b, rect);
                using (var pen = new Pen(Theme.BorderBright))
                    e.Graphics.DrawRectangle(pen, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
                if (grid.Focused && grid.CurrentCell != null && grid.CurrentCell.RowIndex == e.RowIndex && grid.CurrentCell.ColumnIndex == e.ColumnIndex)
                    ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(rect, -2, -2), Theme.TextPrimary, Theme.VioletDark);
            }

            TextRenderer.DrawText(e.Graphics, usable ? text : NoAction, Font, rect, usable ? Theme.TextPrimary : Theme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            e.Handled = true;
        }

        void ApplyFilter()
        {
            if (rows == null || grid.Rows.Count != rows.Count)
                return;
            string keyword = search.Text.Trim();
            int selected = grid.CurrentCell == null ? -1 : grid.CurrentCell.RowIndex;
            int first = -1, count = 0;
            rendering = true;
            try
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    bool visible = (filter.SelectedIndex != 1 || (ready && r.Level > 0)) && (filter.SelectedIndex != 2 || r.Risk.Length > 0) && (keyword.Length == 0 || r.Name.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0 || Protocol.Catalog[i].Name.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0 || r.Id.ToString().Contains(keyword));
                    if (visible)
                    {
                        count++;
                        if (first < 0)
                            first = i;
                    }

                    if (grid.Rows[i].Visible != visible)
                        grid.Rows[i].Visible = visible;
                }

                if (first < 0)
                    grid.CurrentCell = null;
                else if (selected < 0 || !grid.Rows[selected].Visible)
                    grid.CurrentCell = grid.Rows[first].Cells[0];
                matches.Text = count + " 项";
            }
            finally
            {
                rendering = false;
            }

            ShowDetails();
        }

        static string SlotCaption(string raw)
        {
            var slot = Protocol.SlotName(raw);
            if (slot.Length == 0)
                return "槽位未确认";
            if (slot.Equals("FileAuto", StringComparison.OrdinalIgnoreCase))
                return "自动存档";
            int number;
            if (slot.StartsWith("File", StringComparison.OrdinalIgnoreCase) && int.TryParse(slot.Substring(4), out number) && number > 0)
                return "存档 " + number.ToString("00");
            return slot;
        }

        void Connected(string slot, string scene)
        {
            section.Text = SlotCaption(slot);
            state.Text = "已连接   " + rows.Count(r => r.Error.Length == 0) + "/" + rows.Count;
            state.ForeColor = Theme.VioletSoft;
            location.Text = string.Join("   ·   ", new[] { build, scene }.Where(t => !string.IsNullOrEmpty(t)));
            tips.SetToolTip(section, Protocol.SlotName(slot));
            tips.SetToolTip(location, location.Text);
        }

        void Waiting(string message)
        {
            section.Text = message;
            state.Text = "未就绪";
            state.ForeColor = Theme.GoldAntique;
            location.Text = build;
            tips.SetToolTip(section, message);
            tips.SetToolTip(location, location.Text);
        }
    }
}
