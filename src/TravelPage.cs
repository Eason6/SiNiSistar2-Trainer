using System;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sanctum.Status;

namespace SiNiSistar2Trainer
{
    internal sealed class TravelPage : UserControl
    {
        readonly Func<string> directory;
        readonly NumericUpDown speed = Multiplier(), height = Multiplier();
        readonly CheckBox map = new FeedbackCheckBox { Text = "启用原版地图点选传送", AutoSize = true };
        readonly CheckBox flight = Option("飞行"), repeat = Option("连续攻击（无后摇）"),
            aim = Option("自动瞄准"), attack = Option("自动攻击"), lead = Option("自动预瞄");
        readonly Button apply = new FeedbackButton { Text = "应用设置", AutoSize = true };
        readonly Button restore = new FeedbackButton { Text = "还原两个倍率", AutoSize = true };
        readonly Label state = new Label { AutoSize = true }, note = new Label { AutoSize = true };
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 900 };
        readonly SemaphoreSlim gate = new SemaphoreSlim(1);
        TravelFields dirty;
        decimal liveSpeed, liveHeight;
        bool liveMap, updating, sending;
        Assist liveModes;
        string path, session;

        internal TravelPage(Func<string> gameDirectory)
        {
            directory = gameDirectory;
            Dock = DockStyle.Fill;
            BackColor = Theme.BgAbyss;
            ForeColor = Theme.TextPrimary;
            AutoScroll = true;
            var panel = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Padding = new Padding(16) };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(panel);
            state.ForeColor = Theme.VioletSoft;
            AddRow(panel, 0, state);
            panel.Controls.Add(Caption("移动速度（倍）"), 0, 1); panel.Controls.Add(speed, 1, 1);
            panel.Controls.Add(Caption("跳跃高度（倍）"), 0, 2); panel.Controls.Add(height, 1, 2);
            AddRow(panel, 3, map);
            AddRow(panel, 4, Caption("打开游戏原版地图，左键点击道路中段或地点图标即可传送。"));
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
            foreach (var btn in new[] { apply, restore })
            {
                btn.FlatStyle = FlatStyle.Flat; btn.BackColor = Theme.CardHeaderBg;
                btn.FlatAppearance.BorderColor = Theme.BorderBright; buttons.Controls.Add(btn);
            }
            panel.Controls.Add(flight, 0, 5); panel.Controls.Add(repeat, 1, 5);
            panel.Controls.Add(aim, 0, 6); panel.Controls.Add(attack, 1, 6);
            panel.Controls.Add(lead, 0, 7);
            panel.Controls.Add(Caption("魔箭提前瞄准移动中的敌人"), 1, 7);
            AddRow(panel, 8, Caption("飞行用方向键或摇杆升降；连续攻击可按住普攻。"));
            AddRow(panel, 9, Caption("自动攻击近身挥击，远处释放已学会的魔箭。"));
            AddRow(panel, 10, buttons);
            note.ForeColor = Theme.TextSecondary;
            AddRow(panel, 11, note);
            speed.Tag = TravelFields.Speed; height.Tag = TravelFields.Height; map.Tag = TravelFields.Map;
            flight.Tag = TravelFields.Flight; repeat.Tag = TravelFields.Repeat;
            aim.Tag = TravelFields.Aim; attack.Tag = TravelFields.Attack; lead.Tag = TravelFields.Lead;
            foreach (var option in new[] { flight, repeat, aim, attack, lead }) option.CheckedChanged += Edited;
            speed.ValueChanged += Edited; height.ValueChanged += Edited; map.CheckedChanged += Edited;
            apply.Click += async (s,e) => await Send(true);
            restore.Click += async (s,e) => await Send(true, true);
            timer.Tick += async (s,e) => await Send(false);
            Load += async (s,e) => { timer.Enabled = Visible; if (Visible) await Send(false); };
            VisibleChanged += async (s,e) =>
            {
                timer.Enabled = Visible && !IsDisposed;
                if (timer.Enabled) await Send(false);
            };
            Disposed += (s,e) => timer.Dispose();
            Waiting("等待游戏插件");
        }

        static Label Caption(string text)
        {
            return new Label { AutoSize = true, Text = text, Anchor = AnchorStyles.Left };
        }
        static CheckBox Option(string text) { return new FeedbackCheckBox { Text = text, AutoSize = true }; }
        Assist SelectedModes()
        {
            return (flight.Checked ? Assist.Flight : 0) | (repeat.Checked ? Assist.Repeat : 0) |
                   (aim.Checked ? Assist.Aim : 0) | (attack.Checked ? Assist.Attack : 0) | (lead.Checked ? Assist.Lead : 0);
        }
        static void AddRow(TableLayoutPanel panel, int row, Control control)
        {
            control.Margin = new Padding(3, 8, 3, 8);
            panel.Controls.Add(control, 0, row);
            panel.SetColumnSpan(control, 2);
        }
        static NumericUpDown Multiplier()
        {
            return new FeedbackStepper { Minimum = .25m, Maximum = 5, Increment = .25m, Value = 1,
                DecimalPlaces = 2, Width = 100, BackColor = Theme.InputBg, ForeColor = Theme.TextPrimary };
        }
        void Edited(object sender, EventArgs e)
        {
            if (updating) return;
            var field = (TravelFields)((Control)sender).Tag;
            bool changed = sender == speed ? speed.Value != liveSpeed :
                sender == height ? height.Value != liveHeight :
                sender == map ? map.Checked != liveMap :
                ((CheckBox)sender).Checked != ((liveModes & field.ToAssists()) != 0);
            if (changed) dirty |= field;
            else dirty &= ~field;
        }
        void EnableControls(bool ready)
        {
            speed.Enabled = height.Enabled = map.Enabled = apply.Enabled = restore.Enabled = ready;
            flight.Enabled = repeat.Enabled = aim.Enabled = attack.Enabled = lead.Enabled = ready;
        }
        void Waiting(string message)
        {
            state.Text = message; session = null; dirty = TravelFields.None; EnableControls(false);
        }
        async Task Send(bool write, bool resetRates = false)
        {
            if (IsDisposed || !IsHandleCreated || !Visible) return;
            string dir = directory();
            if (string.IsNullOrEmpty(dir)) { Waiting("请先在「异常状态」页选择游戏目录"); return; }
            if (dir != path) { path = dir; Waiting("正在连接游戏插件"); }
            string key = session;
            if (write && (sending || key == null)) return;
            if (!write && (sending || !gate.Wait(0))) return;
            string command = "TRAVEL\tGETPATCH3";
            if (write)
            {
                sending = true; EnableControls(false);
                command = resetRates ? "TRAVEL\tRESET3\t" + key : string.Join("\t", "TRAVEL", "PATCH3", key, speed.Value.ToString(CultureInfo.InvariantCulture),
                    height.Value.ToString(CultureInfo.InvariantCulture), map.Checked ? "1" : "0", ((int)SelectedModes()).ToString(CultureInfo.InvariantCulture),
                    ((int)dirty).ToString(CultureInfo.InvariantCulture));
                await gate.WaitAsync();
            }
            try
            {
                if (IsDisposed || dir != directory() || (write && key != session)) return;
                var response = (await StatusPage.Call(dir, command)).Split('\t');
                if (IsDisposed || dir != directory()) return;
                if (response.Length != 10 || response[0] != Protocol.Version || response[1] != "TRAVEL")
                {
                    Waiting(response.Length >= 2 && response[1] == "WAIT" ? "等待进入存档" : "请退出游戏，在「异常状态」页初始化新版插件");
                    note.Text = ""; return;
                }
                if ((write && response[2] == "OK") || session != response[3]) dirty = TravelFields.None;
                session = response[3];
                state.Text = "当前场景  ·  " + Protocol.Dec(response[4]);
                liveSpeed = decimal.Parse(response[5], CultureInfo.InvariantCulture);
                liveHeight = decimal.Parse(response[6], CultureInfo.InvariantCulture);
                liveMap = response[7] == "1";
                liveModes = (Assist)int.Parse(response[9], CultureInfo.InvariantCulture);
                updating = true;
                try
                {
                    if ((dirty & TravelFields.Speed) == 0) speed.Value = liveSpeed;
                    if ((dirty & TravelFields.Height) == 0) height.Value = liveHeight;
                    if ((dirty & TravelFields.Map) == 0) map.Checked = liveMap;
                    foreach (var option in new[] { flight, repeat, aim, attack, lead })
                    {
                        var field = (TravelFields)option.Tag;
                        if ((dirty & field) == 0) option.Checked = (liveModes & field.ToAssists()) != 0;
                    }
                }
                finally { updating = false; }
                var message = Protocol.Dec(response[8]);
                if (write || message.Length != 0) note.Text = message;
            }
            catch (Exception ex)
            {
                if (!IsDisposed) { Waiting("等待游戏插件"); note.Text = write ? ex.GetBaseException().Message : ""; }
            }
            finally
            {
                if (write) sending = false;
                gate.Release();
                if (!IsDisposed) EnableControls(session != null && !sending);
            }
        }
    }
}
