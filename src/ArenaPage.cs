using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sanctum.Status;

namespace SiNiSistar2Trainer
{
    internal sealed class ArenaPage : UserControl
    {
        sealed class Choice
        {
            internal int Id, HP, Max, Target, Hits;
            internal string Name, Source = "", Issue = "", Move = "", Mode = "", Action = "";
            internal bool Native;
            internal bool Player => Id == ArenaRules.PlayerId;
            internal string Label
            {
                get
                {
                    return Player ? "主角" : Source.Length > 0 ? Name + "  ·  " + Source : (Name + "  #" + Id);
                }
            }

            public override string ToString()
            {
                return Label;
            }
        }

        readonly TextBox speciesFilter = new TextBox();
        readonly NumericUpDown quantity = new NumericUpDown();
        List<Choice> catalog = new List<Choice>();
        readonly Func<string> root;
        readonly ComboBox template = new ComboBox(), first = new ComboBox(), second = new ComboBox(), mode = new ComboBox();
        readonly Label scene = new Label(), message = new Label(), hint = new Label();
        readonly DataGridView roster = new DataGridView();
        readonly Button place = new FeedbackButton(), cancel = new FeedbackButton(), wait = new FeedbackButton(), attack = new FeedbackButton(), duel = new FeedbackButton(), remove = new FeedbackButton();
        bool inFlight;
        string queued;
        readonly Timer poll = new Timer
        {
            Interval = 750
        };
        List<Choice> actors = new List<Choice>();
        string session = "", path = "", lastStatus = "";
        bool busy, ready, armed, rebuilding;
        float scale;
        bool closing;
        int viewGeneration;
        bool Available
        {
            get
            {
                return !closing && !IsDisposed && !Disposing && IsHandleCreated;
            }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            viewGeneration++;
            inFlight = false;
            busy = false;
            queued = null;
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                closing = true;
                poll.Stop();
                poll.Dispose();
            }

            base.Dispose(disposing);
        }

        internal ArenaPage(Func<string> getRoot)
        {
            root = getRoot;
            Dock = DockStyle.Fill;
            BackColor = Theme.BgAbyss;
            ForeColor = Theme.TextPrimary;
            AutoScaleMode = AutoScaleMode.None;
            using (var g = CreateGraphics())
                scale = Math.Max(1f, g.DpiX / 96f);
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 9,
                Padding = new Padding(Px(12))
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int h in new[]
            {
                44,
                36,
                36,
                -1,
                35,
                35,
                35,
                43,
                52
            }

            )
                layout.RowStyles.Add(h < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, Px(h)));
            LabelStyle(scene, Theme.VioletSoft);
            scene.BackColor = Theme.CardHeaderBg;
            scene.Padding = new Padding(Px(8), 0, 0, 0);
            layout.Controls.Add(scene, 0, 0);
            Combo(template, "怪物模板");
            Combo(first, "行动方");
            Combo(second, "对手");
            Combo(mode, "对战模式");
            template.AutoCompleteSource = AutoCompleteSource.ListItems;
            template.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            var pick = Line(40, 105, 42, -1);
            speciesFilter.AccessibleName = "搜索物种";
            speciesFilter.Dock = DockStyle.Fill;
            speciesFilter.BackColor = Theme.InputBg;
            speciesFilter.ForeColor = Theme.TextPrimary;
            pick.Controls.Add(Caption("搜索"), 0, 0);
            pick.Controls.Add(speciesFilter, 1, 0);
            pick.Controls.Add(Caption("物种"), 2, 0);
            pick.Controls.Add(template, 3, 0);
            layout.Controls.Add(pick, 0, 1);
            speciesFilter.TextChanged += (sender, args) => { FilterSpecies(); EnableActions(); };
            var spawn = Line(40, 62, 138, 82, -1);
            quantity.Minimum = quantity.Value = 1;
            quantity.Maximum = ArenaRules.Capacity;
            quantity.AccessibleName = "放置数量";
            quantity.Dock = DockStyle.Fill;
            quantity.ValueChanged += (sender, args) => EnableActions();
            spawn.Controls.Add(Caption("数量"), 0, 0);
            spawn.Controls.Add(quantity, 1, 0);
            ButtonStyle(place, "在场景点选放置", true);
            ButtonStyle(cancel, "取消选点", false);
            spawn.Controls.Add(place, 2, 0);
            spawn.Controls.Add(cancel, 3, 0);
            layout.Controls.Add(spawn, 0, 2);
            roster.Dock = DockStyle.Fill;
            roster.ReadOnly = true;
            roster.RowHeadersVisible = false;
            roster.AllowUserToAddRows = false;
            roster.AllowUserToDeleteRows = false;
            roster.AllowUserToResizeRows = false;
            roster.MultiSelect = false;
            roster.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            roster.BackgroundColor = Theme.CardBg;
            roster.BorderStyle = BorderStyle.None;
            roster.GridColor = Theme.BorderSubtle;
            roster.EnableHeadersVisualStyles = false;
            roster.DefaultCellStyle.BackColor = Theme.CardBg;
            roster.DefaultCellStyle.ForeColor = Theme.TextPrimary;
            roster.DefaultCellStyle.SelectionBackColor = Theme.VioletDark;
            roster.ColumnHeadersDefaultCellStyle.BackColor = Theme.BtnStone;
            roster.ColumnHeadersDefaultCellStyle.ForeColor = Theme.TextSecondary;
            roster.RowTemplate.Height = Px(27);
            roster.ColumnHeadersHeight = Px(27);
            roster.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            foreach (string title in new[]
            {
                "召唤个体",
                "生命",
                "当前行动",
                "命中"
            }

            )
            {
                var col = roster.Columns[roster.Columns.Add(title, title)];
                col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                col.SortMode = DataGridViewColumnSortMode.NotSortable;
            }

            roster.Columns[0].FillWeight = 155;
            roster.Columns[1].FillWeight = 65;
            roster.Columns[2].FillWeight = 185;
            roster.Columns[3].FillWeight = 42;
            layout.Controls.Add(roster, 0, 3);
            var target = Line(54, -1, 46, -1);
            target.ColumnStyles[1].Width = 50;
            target.ColumnStyles[3].Width = 50;
            target.Controls.Add(Caption("行动方"), 0, 0);
            target.Controls.Add(first, 1, 0);
            target.Controls.Add(Caption("对手"), 2, 0);
            target.Controls.Add(second, 3, 0);
            layout.Controls.Add(target, 0, 4);
            mode.Items.AddRange(new object[] { "原生招式", "自定义对战" });
            mode.SelectedIndex = 0;
            layout.Controls.Add(Field("对战模式", mode), 0, 5);
            LabelStyle(hint, Theme.TextSecondary);
            layout.Controls.Add(hint, 0, 6);
            var orders = Line(78, 102, 104, 95, -1);
            ButtonStyle(wait, "待命", false);
            ButtonStyle(attack, "攻击对手", false);
            ButtonStyle(duel, "双方互攻", true);
            ButtonStyle(remove, "移除个体", false);
            orders.Controls.Add(wait, 0, 0);
            orders.Controls.Add(attack, 1, 0);
            orders.Controls.Add(duel, 2, 0);
            orders.Controls.Add(remove, 3, 0);
            layout.Controls.Add(orders, 0, 7);
            LabelStyle(message, Theme.GoldAntique);
            layout.Controls.Add(message, 0, 8);
            Controls.Add(layout);
            foreach (var box in new[]
            {
                template,
                first,
                second,
                mode
            }

            )
                box.SelectedIndexChanged += (s, e) =>
                {
                    if (!rebuilding)
                        EnableActions();
                };
            place.Click += (s, e) =>
            {
                var item = template.SelectedItem as Choice;
                if (item != null)
                    Exchange("ARM\t" + session + "\t" + item.Id + (quantity.Value == 1 ? "" : "\t" + (int)quantity.Value));
            };
            cancel.Click += (s, e) => Exchange("CANCEL\t" + session);
            wait.Click += (s, e) => Order("WAIT");
            remove.Click += (s, e) => Order("REMOVE");
            attack.Click += (s, e) => Order("ATTACK");
            duel.Click += (s, e) => Order("DUEL");
            roster.CellClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.RowIndex < actors.Count)
                    first.SelectedIndex = e.RowIndex;
            };
            poll.Tick += (s, e) =>
            {
                if (Visible)
                    Exchange("GET");
            };
            VisibleChanged += (s, e) =>
            {
                if (closing)
                    return;
                if (Visible && !IsDisposed)
                {
                    poll.Start();
                    Exchange("GET");
                }
                else
                    poll.Stop();
            };
            SetWaiting("启动游戏并进入存档");
        }

        int Px(int n)
        {
            return (int)Math.Round(n * scale);
        }

        TableLayoutPanel Line(params int[] widths)
        {
            var p = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 1,
                ColumnCount = widths.Length,
                Margin = Padding.Empty
            };
            p.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            foreach (int w in widths)
                p.ColumnStyles.Add(w < 0 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.Absolute, Px(w)));
            return p;
        }

        TableLayoutPanel Field(string name, Control c)
        {
            var p = Line(76, -1);
            p.Controls.Add(Caption(name), 0, 0);
            p.Controls.Add(c, 1, 0);
            return p;
        }

        static void LabelStyle(Label l, Color c)
        {
            l.Dock = DockStyle.Fill;
            l.ForeColor = c;
            l.AutoEllipsis = true;
            l.TextAlign = ContentAlignment.MiddleLeft;
        }

        static Label Caption(string s)
        {
            var l = new Label
            {
                Text = s
            };
            LabelStyle(l, Theme.TextSecondary);
            return l;
        }

        static void Combo(ComboBox b, string title)
        {
            b.AccessibleName = title;
            b.Dock = DockStyle.Fill;
            b.DropDownStyle = ComboBoxStyle.DropDownList;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Theme.InputBg;
            b.ForeColor = Theme.TextPrimary;
        }

        static void ButtonStyle(Button b, string s, bool accent)
        {
            b.Text = b.AccessibleName = s;
            b.Dock = DockStyle.Fill;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Theme.BorderBright;
            b.BackColor = accent ? Theme.VioletDark : Theme.BtnStone;
            b.ForeColor = Theme.TextPrimary;
        }

        void SetWaiting(string why)
        {
            catalog.Clear();
            ready = false;
            armed = false;
            session = "";
            scene.Text = why;
            lastStatus = "";
            message.Text = "";
            if (template.Items.Count + first.Items.Count > 0)
            {
                template.Items.Clear();
                first.Items.Clear();
                second.Items.Clear();
                roster.Rows.Clear();
                actors.Clear();
            }

            EnableActions();
        }

        void EnableActions()
        {
            if (closing || Disposing || IsDisposed)
                return;
            var a = actors.Find(u => u.Id == (first.SelectedItem as Choice)?.Id);
            var selected = second.SelectedItem as Choice;
            var b = selected != null && selected.Player ? selected : actors.Find(u => u.Id == selected?.Id);
            var t = template.SelectedItem as Choice;
            bool valid = ready && !busy;
            bool pair = valid && a != null && b != null && a.Id != b.Id && a.HP > 0 && b.HP > 0;
            bool native = mode.SelectedIndex == 0;
            place.Enabled = valid && !armed && t != null && t.Issue.Length == 0 && ArenaRules.Fits(actors.Count, (int)quantity.Value);
            cancel.Enabled = valid && armed;
            wait.Enabled = remove.Enabled = valid && a != null;
            attack.Enabled = pair && (!native || a.Native);
            duel.Enabled = attack.Enabled && !b.Player && (!native || b.Native);
            hint.Text = native ? (a == null ? "选择攻击方，查看原生招式" : a.Name + " · " + a.Move) : "独立追击和攻击间隔，伤害交由游戏结算";
            if (t != null && t.Issue.Length > 0)
                hint.Text = t.Issue;
            else if (ready && !ArenaRules.Fits(actors.Count, (int)quantity.Value)) hint.Text = "场内剩余 " + (ArenaRules.Capacity - actors.Count) + " 个位置，请调整数量";
        }

        void Order(string action)
        {
            var a = first.SelectedItem as Choice;
            var b = second.SelectedItem as Choice;
            if (a == null)
                return;
            Exchange(string.Join("\t", "ORDER", session, a.Id, b == null ? 0 : b.Id, action, mode.SelectedIndex == 0 ? "N" : "C"));
        }

        void FilterSpecies()
        {
            string term = speciesFilter.Text.Trim();
            Choices(template, catalog.Where(t => t.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0).ToList(), 0);
        }

        static void Choices(ComboBox box, List<Choice> values, int fallback)
        {
            int id = box.SelectedItem is Choice old ? old.Id : int.MinValue;
            if (box.Items.Count == values.Count && values.Select((v, i) => ((Choice)box.Items[i]).Id == v.Id && ((Choice)box.Items[i]).Label == v.Label && ((Choice)box.Items[i]).Issue == v.Issue).All(ok => ok))
                return;
            box.BeginUpdate();
            try
            {
                box.Items.Clear();
                box.Items.AddRange(values.Cast<object>().ToArray());
                int kept = values.FindIndex(v => v.Id == id);
                if (values.Count > 0)
                    box.SelectedIndex = kept >= 0 ? kept : Math.Min(fallback, values.Count - 1);
            }
            finally
            {
                box.EndUpdate();
            }
        }

        void Exchange(string command)
        {
            if (busy || !Available)
                return;
            var dir = root();
            if (string.IsNullOrEmpty(dir))
            {
                SetWaiting("请先在异常状态页选择游戏目录");
                return;
            }

            if (dir != path)
            {
                SetWaiting("等待连接");
                path = dir;
            }

            if (command != "GET")
            {
                busy = true;
                EnableActions();
            }

            if (inFlight)
            {
                if (command != "GET")
                    queued = command;
                return;
            }

            Send(dir, command);
        }

        async void Send(string dir, string command)
        {
            inFlight = true;
            int generation = viewGeneration;
            string answer = null;
            string failure = null;
            try
            {
                answer = await StatusPage.Call(dir, "ARENA\t" + command).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                failure = ex.GetBaseException().Message;
            }

            // A pipe reply may come from a pool thread, including during disposal.
            try
            {
                if (!IsHandleCreated || IsDisposed)
                    return;
                BeginInvoke((Action)(() => Finish(generation, dir, command, answer, failure)));
            }
            catch (InvalidOperationException)
            {
                if (!closing && IsHandleCreated && !IsDisposed)
                    throw;
            }
        }

        void Finish(int generation, string dir, string command, string answer, string failure)
        {
            if (!Available || generation != viewGeneration)
                return;
            inFlight = false;
            try
            {
                if (dir != root())
                {
                    queued = null;
                    busy = false;
                    SetWaiting("游戏目录已改变");
                    return;
                }

                if (failure != null)
                {
                    SetWaiting("等待游戏插件");
                    message.Text = command == "GET" ? "" : failure;
                }
                else
                    ApplyResponse(command, answer);
            }
            catch (FormatException ex)
            {
                SetWaiting("状态数据无效");
                message.Text = ex.Message;
            }
            catch (InvalidOperationException ex)
            {
                SetWaiting("状态数据不可用");
                message.Text = ex.Message;
            }
            finally
            {
                if (command != "GET")
                    busy = false;
                EnableActions();
                if (queued != null)
                {
                    string next = queued;
                    queued = null;
                    Send(dir, next);
                }
            }
        }

        void ApplyResponse(string command, string answer)
        {
            var lines = answer.Split('\n');
            var h = lines[0].Split('\t');
            if (h.Length != 7 || h[0] != Protocol.Version || h[1] != "ARENA")
            {
                SetWaiting("请退出游戏并初始化新版插件");
                return;
            }

            string msg = Protocol.Dec(h[5]);
            if (h[2] == "WAIT")
            {
                SetWaiting(msg);
                message.Text = "";
                return;
            }

            if (h[2] != "OK")
            {
                message.Text = msg;
                return;
            }

            if (session != h[3])
            {
                SetWaiting("正在读取场景");
                session = h[3];
            }

            var types = new List<Choice>();
            var rosterData = new List<Choice>();
            foreach (string line in lines.Skip(1))
            {
                var f = line.Split('\t');
                if (f[0] == "P" && f.Length == 5)
                    types.Add(new Choice { Id = int.Parse(f[1]), Name = Protocol.Dec(f[2]), Source = f[3], Issue = Protocol.Dec(f[4]) });
                else if (f[0] == "U" && f.Length == 11)
                    rosterData.Add(new Choice { Id = int.Parse(f[1]), Name = Protocol.Dec(f[2]), HP = int.Parse(f[3]), Max = int.Parse(f[4]), Target = int.Parse(f[5]), Mode = f[6], Hits = int.Parse(f[7]), Action = Protocol.Dec(f[8]), Move = Protocol.Dec(f[9]), Native = f[10] == "1" });
                else
                    throw new InvalidOperationException("斗蛐蛐数据格式不匹配");
            }

            rebuilding = true;
            try
            {
                catalog = types;
                FilterSpecies();
                Choices(first, rosterData, 0);
                var opponents = new List<Choice>(rosterData);
                opponents.Add(new Choice { Id = ArenaRules.PlayerId, Name = "主角", HP = 1 });
                Choices(second, opponents, 1);
                actors = rosterData;
                while (roster.Rows.Count > actors.Count)
                    roster.Rows.RemoveAt(roster.Rows.Count - 1);
                for (int i = 0; i < actors.Count; i++)
                {
                    if (i == roster.Rows.Count)
                        roster.Rows.Add();
                    var u = actors[i];
                    var cells = roster.Rows[i].Cells;
                    cells[0].Value = u.Label;
                    cells[1].Value = u.HP + " / " + u.Max;
                    cells[2].Value = u.HP <= 0 ? "已落败" : u.Target != 0 ? (u.Mode == "N" ? "原生 · " : "自定义 · ") + u.Action : u.Action.Length == 0 ? "待命" : u.Action;
                    cells[3].Value = u.Hits;
                }
            }
            finally
            {
                rebuilding = false;
            }

            armed = h[6] == "1";
            ready = true;
            scene.Text = Protocol.Dec(h[4]) + "   ·   已召唤 " + actors.Count + "/16";
            if (command != "GET" || msg != lastStatus)
            {
                message.Text = msg;
                lastStatus = msg;
            }
        }
    }
}
