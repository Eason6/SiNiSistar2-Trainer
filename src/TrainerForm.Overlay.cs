using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sanctum.Status;

namespace SiNiSistar2Trainer
{
    public sealed partial class TrainerForm
    {
        readonly Timer orbTimer = new Timer
        {
            Interval = 450
        };
        readonly ToolTip orbTip = new ToolTip();
        readonly Button orbButton = new Button();
        readonly string orbOwner = Guid.NewGuid().ToString("N");
        static readonly string OrbPreference = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SiNiSistar2_Trainer", "overlay-auto-pause.txt");
        bool orbWanted, orbConnected, orbBusy, orbClosing, orbMinimizedForSession, orbAutoPause = true;
        const int ShowNoActivate = 4, MinimizeNoActivate = 7;
        [DllImport("user32.dll")]
        static extern bool ShowWindowAsync(IntPtr window, int command);
        string orbRoot;
        int orbAck, verifiedOrbFlags;
        void BuildOverlayButton()
        {
            try
            {
                if (File.Exists(OrbPreference))
                    orbAutoPause = File.ReadAllText(OrbPreference).Trim() != "off";
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            orbButton.Text = orbButton.AccessibleName = "悬浮球模式";
            orbButton.Size = new Size(S(119), S(25));
            orbButton.Location = new Point(ClientSize.Width - orbButton.Width - S(9), S(3));
            orbButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            orbButton.FlatStyle = FlatStyle.Flat;
            orbButton.FlatAppearance.BorderColor = Theme.BorderBright;
            orbButton.BackColor = Theme.VioletDark;
            orbButton.ForeColor = Theme.TextPrimary;
            orbTip.SetToolTip(orbButton, "在游戏画面内显示悬浮球");
            Controls.Add(orbButton);
            orbButton.BringToFront();
            orbButton.Click += async delegate
            {
                orbWanted = !orbWanted;
                FeedbackSound.Play(orbWanted);
                if (orbWanted)
                    orbMinimizedForSession = false;
                SetOrbButton(orbWanted ? "连接中 · 取消" : "悬浮球模式", orbWanted ? "等待游戏插件响应" : "已关闭悬浮球");
                orbTimer.Start();
                await PollOverlay();
            };
            orbTimer.Tick += async delegate
            {
                await PollOverlay();
            };
            FormClosing += delegate
            {
                orbClosing = true;
                orbTimer.Stop();
                if (orbRoot != null)
                {
                    try
                    {
                        StatusPage.Call(orbRoot, OrbRequest("OFF")).Wait(350);
                    }
                    catch (AggregateException)
                    { /* The game releases its lease on timeout. */
                    }
                }

                orbTimer.Dispose();
                orbTip.Dispose();
            };
        }

        string OrbRequest(string verb)
        {
            return string.Join("\t", "ORB", orbOwner, verb, orbAutoPause ? "1" : "0", verifiedOrbFlags.ToString(), orbAck.ToString());
        }

        void ApplyOrbSwitch(GothicSwitch control, bool enabled)
        {
            if (control.Checked != enabled) control.Checked = enabled;
            else ApplySwitch(_nativeSwitches.Find(setting => setting.Control == control), true);
        }

        void SetOrbButton(string label, string hint)
        {
            if (orbButton.Text != label)
                orbButton.Text = label;
            if (orbTip.GetToolTip(orbButton) != hint)
                orbTip.SetToolTip(orbButton, hint);
        }

        string RunningGameDirectory()
        {
            if (!_mem.TargetReady) return null;
            string path = Path.GetDirectoryName(_mem.ExePath);
            return StatusInstaller.Valid(path) ? path : null;
        }

        void RestoreDesktop(bool requestedByUser)
        {
            orbConnected = false;
            if (requestedByUser && WindowState == FormWindowState.Minimized)
                ShowWindowAsync(Handle, ShowNoActivate);
        }

        void SetOrbPreference(bool enabled)
        {
            if (orbAutoPause == enabled)
                return;
            orbAutoPause = enabled;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(OrbPreference));
                File.WriteAllText(OrbPreference, enabled ? "on" : "off");
            }
            catch (IOException ex)
            {
                SetFooter("自动暂停已切换，本次偏好未保存：" + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                SetFooter("自动暂停已切换，本次偏好未保存：" + ex.Message);
            }
        }

        async Task PollOverlay()
        {
            if (orbBusy || orbClosing)
                return;
            orbBusy = true;
            try
            {
                string path = RunningGameDirectory();
                if (path == null)
                {
                    if (orbConnected)
                    {
                        orbWanted = false;
                        RestoreDesktop(false);
                    }

                    orbRoot = null;
                    if (!orbWanted)
                        orbTimer.Stop();
                    SetOrbButton(orbWanted ? "等待游戏 · 取消" : "悬浮球模式", "启动一个游戏实例后即可使用悬浮球");
                    return;
                }

                if (orbRoot != path)
                {
                    orbRoot = path;
                    orbConnected = false;
                    orbAck = 0;
                }

                var verb = orbWanted ? (orbConnected ? "PING" : "ON") : "OFF";
                string answer = await StatusPage.Call(path, OrbRequest(verb));
                if (orbClosing || IsDisposed || path != RunningGameDirectory())
                    return;
                var parts = answer.Split('\t');
                if (parts.Length != 8 || parts[0] != Protocol.Version || parts[1] != "ORB")
                {
                    orbWanted = false;
                    RestoreDesktop(false);
                    orbTimer.Stop();
                    SetOrbButton("悬浮球模式", "当前游戏插件不支持悬浮球");
                    SetOrbButton("悬浮球需更新", "退出游戏，在「异常状态」页点击「初始化」更新插件");
                    SetFooter("悬浮球需要更新游戏插件，请退出游戏后重新初始化。");
                    return;
                }

                if (parts[2] == "BUSY")
                {
                    orbWanted = false;
                    RestoreDesktop(false);
                    orbTimer.Stop();
                    SetOrbButton("悬浮球模式", "另一个修改器正在控制悬浮球");
                    SetFooter("另一个修改器正在控制悬浮球");
                    return;
                }

                if (parts[2] == "RETURN" || !orbWanted || parts[2] == "OFF")
                {
                    if (parts[2] == "RETURN")
                    {
                        SetOrbPreference(parts[3] == "1");
                        orbWanted = false;
                        RestoreDesktop(parts[7].Length == 0);
                        if (parts[7].Length > 0)
                            SetFooter(Protocol.Dec(parts[7]));
                    }

                    if (!orbWanted && verb == "OFF")
                    {
                        orbTimer.Stop();
                        orbRoot = null;
                    }

                    if (orbConnected)
                        RestoreDesktop(false);
                    SetOrbButton(orbWanted ? "重连中 · 取消" : "悬浮球模式", "在游戏画面内显示悬浮球");
                    return;
                }

                if (parts[2] != "ON")
                    throw new InvalidDataException("悬浮球未就绪");
                SetOrbPreference(parts[3] == "1");
                int serial;
                if (parts[7].Length != 0 && int.TryParse(parts[6], out serial) && serial != orbAck)
                {
                    orbAck = serial;
                    switch (parts[7])
                    {
                        case "1+":
                            ApplyOrbSwitch(_swLockHp, true);
                            break;
                        case "1-":
                            ApplyOrbSwitch(_swLockHp, false);
                            break;
                        case "2+":
                            ApplyOrbSwitch(_swLockMp, true);
                            break;
                        case "2-":
                            ApplyOrbSwitch(_swLockMp, false);
                            break;
                        case "3+":
                            ApplyOrbSwitch(_swLockDef, true);
                            break;
                        case "3-":
                            ApplyOrbSwitch(_swLockDef, false);
                            break;
                        case "4":
                            DoPurifyDefilement(true);
                            break;
                        case "5+":
                            ApplyOrbSwitch(_swOneHitKill, true);
                            break;
                        case "5-":
                            ApplyOrbSwitch(_swOneHitKill, false);
                            break;
                    }
                }

                orbConnected = true;
                if (!orbMinimizedForSession)
                {
                    orbMinimizedForSession = true;
                    if (WindowState != FormWindowState.Minimized)
                        ShowWindowAsync(Handle, MinimizeNoActivate);
                }

                SetOrbButton("退出悬浮球", parts[5] == "1" ? "悬浮菜单已暂停游戏" : "悬浮球已在游戏中显示");
            }
            catch (Exception ex)
            {
                if (orbClosing || IsDisposed)
                    return;
                if (!orbWanted)
                {
                    orbTimer.Stop();
                    orbRoot = null;
                    RestoreDesktop(false);
                }

                SetOrbButton(orbWanted ? "等待插件 · 取消" : "悬浮球模式", "等待游戏插件；首次使用请先初始化。" + ex.GetBaseException().Message);
            }
            finally
            {
                orbBusy = false;
            }
        }
    }
}
