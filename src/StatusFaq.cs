using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace SiNiSistar2Trainer
{
    internal sealed class StatusFaq : Form
    {
        sealed class Item
        {
            internal string Id, Name, Alias, Key, Body;
            internal bool Ambiguous;
            internal string Label => Name == Alias ? Name : Name + "（" + Alias + "）";
            public override string ToString() => Ambiguous ? Label + "  ·  " + Key : Label;
            internal bool Matches(string query) =>
                Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                Alias.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                Id.Contains(query) || Key.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        readonly List<Item> guide = new List<Item>();
        readonly ListBox results = new ListBox();
        readonly RichTextBox detail = Reader("逐级实测说明");
        readonly TextBox search = new TextBox();
        readonly Label count = new Label();
        readonly Font heading;
        readonly float scale;

        internal StatusFaq(int selectedId, Rectangle workArea)
        {
            Text = "异常状态 · 常见问题";
            Name = "StatusFaq";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.BgAbyss;
            ForeColor = Theme.TextPrimary;
            Font = SystemFonts.MessageBoxFont;
            heading = new Font(Font, FontStyle.Bold);
            using (var g = CreateGraphics()) scale = Math.Max(1f, g.DpiX / 96f);
            MinimumSize = new Size(Math.Min(Px(380), workArea.Width), Math.Min(Px(290), workArea.Height));
            Size = new Size(Math.Min(Px(660), workArea.Width), Math.Min(Px(560), workArea.Height));
            int dark = 1;
            Native.DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            var tabs = new TrainerTabs { Dock = DockStyle.Fill, SizeMode = TabSizeMode.Fixed, ItemSize = new Size(Px(132), Px(31)) };
            var faq = new TabPage("常见问题") { BackColor = Theme.CardBg, Padding = new Padding(Px(12)) };
            var catalog = new TabPage("70 项状态实测") { BackColor = Theme.CardBg, Padding = new Padding(Px(10)) };
            tabs.TabPages.AddRange(new[] { faq, catalog });
            Controls.Add(tabs);

            var answers = Reader("异常状态常见问题");
            faq.Controls.Add(answers);
            Question(answers, "状态栏有图标，为什么看不出变化？",
                "图标表示角色持有该状态。有些效果要在行动时才明显：迟钝 Lv1 会把行走速度降到一半，污秽主要影响被抓后的挣脱。若悬浮菜单开启了自动暂停，先收起菜单，再观察动作和计时。");
            Question(answers, "打开状态会自动播放 CG 吗？",
                "隔离存档逐项测试了 70 个状态的 103 个等级。直接开启后的约 2.3 秒内，15 项切换了主角动作，11 项有带动画轨道或帧变化的图形小窗，没有一项直接启动独立剧情或画廊。部分画廊片段会在播放时给角色挂上状态。");
            Question(answers, "哪些效果需要特定等级、时间或地点？",
                "石化诅咒从 Lv3 开始切换动作。睡意 Lv1 在未锁血、正常计时的测试里约 8 秒后令 HP 归零。结局型触手卵 Lv2 约 5 秒后播放 Egg_Born；普通触手卵团是另一个 ID。携带寄生 Lv4 进入村庄第四区 Dungeon_Village4，会进入特殊剧情时间线。");
            Question(answers, "同名状态怎么区分？",
                "「黑暗」这个游戏名称被基础目盲、套索拘束和倒地变体共用。切到「70 项状态实测」，用游戏名、社区名、英文标识或数字 ID 搜索。打开帮助时，实测页会预选异常状态表当前选中的条目。");
            Question(answers, "等待插件或显示「—」时怎么办？",
                "在异常状态页选择游戏安装目录。首次使用或需要升级插件时，退出游戏后点「初始化」，再启动游戏、载入存档并等到角色可操作。点「刷新」可重新读取等级，也会重试缺失的状态数据。帮助和实测说明可离线查看。");
            Question(answers, "改完会保存在存档里吗？",
                "页面会读回当前游戏里的等级，之后游戏可能通过手动或自动存档保存它。带有风险提示的状态可能卡住操作或影响读档，建议用独立测试档体验。");
            answers.Select(0, 0);
            answers.ScrollToCaret();

            LoadGuide();
            foreach (var group in guide.GroupBy(i => i.Label).Where(g => g.Count() > 1))
                foreach (var item in group) item.Ambiguous = true;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(36)));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 32));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 68));
            var filters = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(45)));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(70)));
            filters.Controls.Add(new Label { Text = "搜索", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.TextSecondary }, 0, 0);
            search.Dock = DockStyle.Fill;
            search.AccessibleName = "搜索状态名称或 ID";
            search.BackColor = Theme.InputBg;
            search.ForeColor = Theme.TextPrimary;
            filters.Controls.Add(search, 1, 0);
            count.Dock = DockStyle.Fill;
            count.TextAlign = ContentAlignment.MiddleRight;
            count.ForeColor = Theme.VioletSoft;
            filters.Controls.Add(count, 2, 0);
            results.Dock = DockStyle.Fill;
            results.IntegralHeight = false;
            results.DrawMode = DrawMode.OwnerDrawFixed;
            results.ItemHeight = Px(24);
            results.DrawItem += DrawResult;
            results.BackColor = Theme.InputBg;
            results.ForeColor = Theme.TextPrimary;
            results.AccessibleName = "匹配的异常状态";
            layout.Controls.Add(filters, 0, 0);
            layout.Controls.Add(results, 0, 1);
            layout.Controls.Add(detail, 0, 2);
            catalog.Controls.Add(layout);
            results.SelectedIndexChanged += delegate { ShowItem(); };
            search.TextChanged += delegate { Filter(null); };
            Filter(selectedId.ToString());
        }

        int Px(int n) => (int)Math.Round(n * scale);

        static RichTextBox Reader(string name) => new RichTextBox {
            Dock = DockStyle.Fill, ReadOnly = true, BackColor = Theme.CardBg, ForeColor = Theme.TextPrimary,
            BorderStyle = BorderStyle.None, DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical,
            AccessibleName = name, ShortcutsEnabled = true, Margin = new Padding(3, 8, 3, 3)
        };

        void Question(RichTextBox box, string title, string answer)
        {
            AppendLine(box, title, true);
            AppendLine(box, answer, false);
            box.AppendText(Environment.NewLine);
        }

        void AppendLine(RichTextBox box, string line, bool isHeading)
        {
            box.SelectionFont = isHeading ? heading : Font;
            box.SelectionColor = isHeading ? Theme.VioletSoft : Theme.TextPrimary;
            box.AppendText(line + Environment.NewLine);
        }

        void LoadGuide()
        {
            using (var stream = typeof(StatusFaq).Assembly.GetManifestResourceStream("status-guide.txt"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                Item item = null;
                var body = new StringBuilder();
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var fields = line.Split('\t');
                    if (fields.Length == 4)
                    {
                        if (item != null) item.Body = body.ToString().Trim();
                        item = new Item { Id = fields[0], Name = fields[1], Alias = fields[2], Key = fields[3] };
                        guide.Add(item);
                        body.Clear();
                    }
                    else body.AppendLine(line);
                }
                if (item != null) item.Body = body.ToString().Trim();
            }
        }

        void DrawResult(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(selected ? Theme.VioletDark : Theme.InputBg))
                e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, results.Items[e.Index].ToString(), results.Font,
                Rectangle.Inflate(e.Bounds, -Px(6), 0), Theme.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            e.DrawFocusRectangle();
        }

        void Filter(string preferred)
        {
            var previous = results.SelectedItem as Item;
            string key = preferred ?? previous?.Id;
            var matches = guide.Where(i => i.Matches(search.Text.Trim())).ToList();
            results.BeginUpdate();
            try
            {
                results.Items.Clear();
                results.Items.AddRange(matches.ToArray());
                if (matches.Count != 0) results.SelectedIndex = Math.Max(0, matches.FindIndex(i => i.Id == key));
            }
            finally { results.EndUpdate(); }
            count.Text = matches.Count + " / " + guide.Count;
            ShowItem();
        }

        void ShowItem()
        {
            detail.Clear();
            var item = results.SelectedItem as Item;
            if (item == null) detail.Text = "没有匹配项，可换用社区名或数字 ID。";
            else
            {
                AppendLine(detail, item.Name + "　·　" + item.Key + "　·　" + item.Id, true);
                foreach (var line in item.Body.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries))
                {
                    bool section = (line.StartsWith("Lv", StringComparison.Ordinal) && !line.Contains(" · ")) ||
                        line == "动作、受击与延时复测" || line == "关卡内的实际对照" || line == "原场景与画廊的配置线索";
                    if (section) detail.AppendText(Environment.NewLine);
                    AppendLine(detail, line, section);
                }
            }
            detail.Select(0, 0);
            detail.ScrollToCaret();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) heading?.Dispose();
        }
    }
}
