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
        readonly GothicStepper speed, height;
        readonly GothicSwitch map, flight, repeat, aim, attack, lead;
        readonly GothicButton apply, restore;
        readonly Label state = new Label(), note = new Label();
        readonly float scale;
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
            AutoScaleMode = AutoScaleMode.None;
            AutoScroll = true;
            using (var g = CreateGraphics()) scale = Math.Max(1f, g.DpiX / 96f);
            var layout = new TableLayoutPanel {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1, Padding = new Padding(Px(14), Px(9), Px(14), Px(8)), Margin = Padding.Empty
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(layout);
            state.BackColor = Theme.CardHeaderBg;
            state.ForeColor = Theme.GoldAntique;
            state.TextAlign = ContentAlignment.MiddleLeft;
            state.Padding = new Padding(Px(12), 0, Px(10), 0);
            state.AccessibleName = "游戏连接状态";
            AddSection(layout, state, 37);

            var rates = Card(layout, "移动参数", 119);
            speed = AddRate(rates, "移动速度（倍）", 40);
            height = AddRate(rates, "跳跃高度（倍）", 77);
            var movement = Card(layout, "地图与飞行", 146);
            map = AddOption(movement, "地图点选传送", "在原版地图上左键点击道路中段或地点图标即可传送。", 36);
            flight = AddOption(movement, "飞行", "用方向键或摇杆升降，松开后悬停。", 89);
            var combat = Card(layout, "战斗辅助", 252);
            repeat = AddOption(combat, "连续攻击（无后摇）", "按住普攻可连续出招。", 36);
            aim = AddOption(combat, "自动瞄准", "辅助角色朝向敌人，并修正魔箭的初始方向。", 89);
            attack = AddOption(combat, "自动攻击", "近身挥击，远处施放已学会且魔力足够的魔箭。", 142);
            lead = AddOption(combat, "魔箭自动预瞄", "根据敌人的移动提前瞄准，可独立开启。", 195);

            var buttons = new FlowLayoutPanel { WrapContents = false, Padding = Padding.Empty };
            apply = ActionButton("应用设置", true);
            restore = ActionButton("还原两个倍率", false);
            buttons.Controls.AddRange(new Control[] { apply, restore });
            AddSection(layout, buttons, 37);
            note.ForeColor = Theme.TextSecondary;
            note.AutoSize = true;
            note.MinimumSize = new Size(0, Px(22));
            note.Margin = new Padding(Px(3), 0, Px(3), 0);
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(note, 0, layout.RowStyles.Count - 1);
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

        int Px(int value) => (int)Math.Round(value * scale);

        void AddSection(TableLayoutPanel layout, Control control, int h)
        {
            control.Dock = DockStyle.Fill;
            control.Margin = new Padding(0, 0, 0, Px(8));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(h) + control.Margin.Vertical));
            layout.Controls.Add(control, 0, layout.RowStyles.Count - 1);
        }

        Panel Card(TableLayoutPanel layout, string title, int h)
        {
            var card = Theme.CreateCard(title, "", 540, h, Px);
            AddSection(layout, card, h);
            return card;
        }

        GothicStepper AddRate(Panel card, string title, int y)
        {
            var label = new Label { Text = title, ForeColor = Theme.TextSecondary, AutoSize = true,
                Location = new Point(Px(15), Px(y + 4)) };
            var stepper = new GothicStepper(card.Width - Px(140), Px(y), Px(124), Px(28), .25m, 5m, 1m, 2, .25m, scale);
            stepper.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            stepper.AccessibleName = title;
            card.Controls.AddRange(new Control[] { label, stepper });
            return stepper;
        }

        GothicSwitch AddOption(Panel card, string title, string help, int y)
        {
            var toggle = new GothicSwitch(title, Theme.VioletMain, card.Width - Px(30), Px(23)) {
                Location = new Point(Px(15), Px(y)), Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right
            };
            var caption = new Label { Text = help, ForeColor = Theme.TextSecondary,
                Location = new Point(Px(15), Px(y + 24)), Size = new Size(card.Width - Px(30), Px(27)),
                Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right };
            card.Controls.AddRange(new Control[] { toggle, caption });
            return toggle;
        }

        GothicButton ActionButton(string text, bool primary)
        {
            return new GothicButton(text, primary ? Theme.VioletDark : Theme.BtnStone,
                Theme.BtnStoneHover, primary ? Theme.VioletMain : Theme.BorderSubtle,
                Theme.TextPrimary, Px(primary ? 100 : 122), Px(30)) { Margin = new Padding(0, 0, Px(8), 0) };
        }

        Assist SelectedModes()
        {
            return (flight.Checked ? Assist.Flight : 0) | (repeat.Checked ? Assist.Repeat : 0) |
                   (aim.Checked ? Assist.Aim : 0) | (attack.Checked ? Assist.Attack : 0) | (lead.Checked ? Assist.Lead : 0);
        }
        void Edited(object sender, EventArgs e)
        {
            if (updating) return;
            var field = (TravelFields)((Control)sender).Tag;
            bool changed = sender == speed ? speed.Value != liveSpeed :
                sender == height ? height.Value != liveHeight :
                sender == map ? map.Checked != liveMap :
                ((GothicSwitch)sender).Checked != ((liveModes & field.ToAssists()) != 0);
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
            state.ForeColor = Theme.GoldAntique; state.Text = message; session = null; dirty = TravelFields.None; EnableControls(false);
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
                bool newSession = session != response[3];
                if ((write && response[2] == "OK") || newSession) dirty = TravelFields.None;
                session = response[3];
                state.ForeColor = Theme.VioletSoft;
                state.Text = "当前场景  ·  " + Protocol.Dec(response[4]);
                liveSpeed = decimal.Parse(response[5], CultureInfo.InvariantCulture);
                liveHeight = decimal.Parse(response[6], CultureInfo.InvariantCulture);
                liveMap = response[7] == "1";
                liveModes = (Assist)int.Parse(response[9], CultureInfo.InvariantCulture);
                updating = true;
                try
                {
                    if ((dirty & TravelFields.Speed) == 0 && (newSession || write || !speed.IsEditing)) speed.Value = liveSpeed;
                    if ((dirty & TravelFields.Height) == 0 && (newSession || write || !height.IsEditing)) height.Value = liveHeight;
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
