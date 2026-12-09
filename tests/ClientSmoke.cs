using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal class ClientSmoke
{
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    static void Pump(Func<bool> until,int ms)
    {
        var timer=Stopwatch.StartNew();
        do{Application.DoEvents();Thread.Sleep(8);if(until())return;}while(timer.ElapsedMilliseconds<ms);
        throw new TimeoutException("WinForms state did not settle");
    }
    sealed class BackgroundWindow : Form
    {
        protected override bool ShowWithoutActivation { get { return true; } }
        public BackgroundWindow()
        {
            ShowInTaskbar=false;
            StartPosition=FormStartPosition.Manual;
            var bounds=SystemInformation.VirtualScreen;
            Location=new System.Drawing.Point(bounds.Right+100,bounds.Bottom+100);
        }
        protected override CreateParams CreateParams
        {
            get { var parameters=base.CreateParams; parameters.ExStyle|=0x08000000; return parameters; }
        }
    }
    [STAThread] static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Control.CheckForIllegalCrossThreadCalls=true;
        Exception failure=null;
        EventHandler start=null;
        start=(sender,ev)=>{
            Application.Idle-=start;
            try{Run(args);}
            catch(Exception ex){failure=ex.GetBaseException();}
            finally{Application.ExitThread();}
        };
        Application.Idle+=start;
        Application.Run();
        if(failure==null)return 0;
        Console.Error.WriteLine(failure.Message);
        Console.Error.WriteLine(failure.StackTrace);
        return 1;
    }
    static void Run(string[] args)
    {
        var app=Assembly.LoadFrom(args[0]);
        if(args.Length==3 && args[2]=="--arena-live")
        {
            var typeArena=app.GetType("SiNiSistar2Trainer.ArenaPage",true);
            using(var win=new BackgroundWindow())
            using(var view=(UserControl)Activator.CreateInstance(typeArena,Private,null,new object[]{(Func<string>)(()=>args[1])},null))
            {
                win.ClientSize=new System.Drawing.Size(890,950);win.Controls.Add(view);win.Show();
                var types=(ComboBox)typeArena.GetField("template",Private).GetValue(view);
                var arm=(Button)typeArena.GetField("place",Private).GetValue(view);
                var cancel=(Button)typeArena.GetField("cancel",Private).GetValue(view);
                Pump(()=>types.Items.Count>0 && arm.Enabled,10000);
                for(int i=0;i<types.Items.Count;i++)if(types.Items[i].ToString().Contains("EnemyEnenuth")){types.SelectedIndex=i;break;}
                arm.PerformClick();Pump(()=>cancel.Enabled,5000);
                Console.WriteLine("PASS production arena tab armed a selected live template: "+types.SelectedItem);
                var timer=(System.Windows.Forms.Timer)typeArena.GetField("poll",Private).GetValue(view);
                timer.Stop();Pump(()=>!(bool)typeArena.GetField("inFlight",Private).GetValue(view),3000);win.Close();
            }
            return;
        }
        var cues = new System.Collections.Generic.List<bool>();
        app.GetType("Sanctum.Status.FeedbackSound",true).GetField("Play",BindingFlags.NonPublic|BindingFlags.Static)
            .SetValue(null,(Action<bool>)cues.Add);
        var type=app.GetType("SiNiSistar2Trainer.StatusPage");
        var page=(UserControl)Activator.CreateInstance(type,Private,null,new object[]{new string[]{args[1]}},null);
        using(var window=new BackgroundWindow())
        {
            window.Controls.Add(page);
            var paths=(ComboBox)type.GetField("paths",Private).GetValue(page);
            var grid=(DataGridView)type.GetField("grid",Private).GetValue(page);
            var state=(Label)type.GetField("state",Private).GetValue(page);
            var outcome=(Label)type.GetField("outcome",Private).GetValue(page);
            var section=(Label)type.GetField("section",Private).GetValue(page);
            var search=(TextBox)type.GetField("search",Private).GetValue(page);
            var filter=(ComboBox)type.GetField("filter",Private).GetValue(page);
            var selected=(Label)type.GetField("selection",Private).GetValue(page);
            window.ClientSize=new System.Drawing.Size(720,760);
            var poll=(System.Windows.Forms.Timer)type.GetField("poll",Private).GetValue(page);
            paths.SelectedItem=args[1];window.Show();poll.Interval=100;
            Pump(()=>state.Text.Contains("70/70"),12000);
            Check(grid.Rows.Count==70,"Incomplete UI catalog");
            Check(section.Text=="槽位未确认" && !state.Text.Contains("FileEmpty"),"Working-save placeholder leaked into the UI");
            var caption=type.GetMethod("SlotCaption",BindingFlags.Static|BindingFlags.NonPublic);
            Check((string)caption.Invoke(null,new object[]{"FileEmpty"})=="槽位未确认","Legacy plugin placeholder");
            Check((string)caption.Invoke(null,new object[]{"File16"})=="存档 16","Manual slot caption");
            Check((string)caption.Invoke(null,new object[]{"FileAuto"})=="自动存档","Autosave caption");
            filter.SelectedIndex=2;
            Check(grid.Rows.GetRowCount(DataGridViewElementStates.Visible)==7,"Risk filter");
            search.Text="895562034";
            Check(grid.Rows.GetRowCount(DataGridViewElementStates.Visible)==1 && selected.Text.Contains(search.Text),"Search ID in filtered data");
            search.Text="no-such-status";
            Check(grid.Rows.GetRowCount(DataGridViewElementStates.Visible)==0 && grid.CurrentCell==null && selected.Text=="没有匹配的状态","Empty search result");
            search.Clear(); filter.SelectedIndex=1;
            Check(grid.Rows.GetRowCount(DataGridViewElementStates.Visible)==1 && selected.Text.Contains("825765986"),"Active filter");
            filter.SelectedIndex=0; search.Text="污秽";
            Check(grid.Rows.GetRowCount(DataGridViewElementStates.Visible)==1 && selected.Text.Contains("960050227"),"Search by name");
            search.Clear();
            Check(grid.Rows[0].Cells[1].Value.ToString()=="关闭","Unknown initial state");
            var method=type.GetMethod("Edit",Private);
            int step=0;
            foreach(int c in new[]{2,4,3,2})
            {
                var action=(Task)method.Invoke(page,new object[]{0,c});
                Pump(()=>action.IsCompleted,5000);action.GetAwaiter().GetResult();
                Check(outcome.Text.Contains("已读回"),"Missing verified response "+outcome.Text);
                var expected=new[]{"Lv1","Lv2","Lv1","关闭"}[step++];
                Check(Convert.ToString(grid.Rows[0].Cells[1].Value)==expected,"Wrong grid readback");
            }
            Check(grid.Rows[0].Cells[1].Value.ToString()=="关闭","Off did not synchronize");
            Check(cues.SequenceEqual(new[]{true,true,true,false}),"Expected one cue per state action and none from rendering");
            cues.Clear();
            Console.WriteLine("PASS WinForms 70 rows; toggle, raise, lower and remove over the live local pipe to the simulated game.");
            window.Controls.Remove(page);page.Dispose();
            var arenaType=app.GetType("SiNiSistar2Trainer.ArenaPage",true);
            var arena=(UserControl)Activator.CreateInstance(arenaType,Private,null,new object[]{(Func<string>)(()=>args[1])},null);
            window.Controls.Add(arena);
            var template=(ComboBox)arenaType.GetField("template",Private).GetValue(arena);
            var mode=(ComboBox)arenaType.GetField("mode",Private).GetValue(arena);
            var message=(Label)arenaType.GetField("message",Private).GetValue(arena);
            var place=(Button)arenaType.GetField("place",Private).GetValue(arena);
            var cancel=(Button)arenaType.GetField("cancel",Private).GetValue(arena);
            var attack=(Button)arenaType.GetField("attack",Private).GetValue(arena);
            var duel=(Button)arenaType.GetField("duel",Private).GetValue(arena);
            Pump(()=>template.Items.Count==1 && place.Enabled,6000);
            Check(!duel.Enabled && attack.Enabled,"Native compatibility should apply independently to attacker and opponent");
            place.PerformClick();Pump(()=>cancel.Enabled && message.Text=="armed",4000);
            cancel.PerformClick();Pump(()=>!cancel.Enabled && message.Text=="canceled",4000);
            mode.SelectedIndex=1;Check(duel.Enabled,"Custom duel should allow the second fighter");
            duel.PerformClick();Pump(()=>message.Text=="11/12/DUEL/C",4000);
            mode.SelectedIndex=0;attack.PerformClick();Pump(()=>message.Text=="11/12/ATTACK/N",4000);
            Check(cues.SequenceEqual(new[]{true,true,true,true}),"Expected one cue per arena button");
            cues.Clear();
            Console.WriteLine("PASS arena tab: placement/cancel, selected fighters, native attack and custom duel commands");
            ((System.Windows.Forms.Timer)arenaType.GetField("poll",Private).GetValue(arena)).Stop();
            Pump(()=>!(bool)arenaType.GetField("inFlight",Private).GetValue(arena),3000);
            window.Controls.Remove(arena);arena.Dispose();
            var travelType=app.GetType("SiNiSistar2Trainer.TravelPage",true);
            var travel=(UserControl)Activator.CreateInstance(travelType,Private,null,new object[]{(Func<string>)(()=>args[1])},null);
            window.Controls.Add(travel);
            var speed=(NumericUpDown)travelType.GetField("speed",Private).GetValue(travel);
            var height=(NumericUpDown)travelType.GetField("height",Private).GetValue(travel);
            var enabled=(CheckBox)travelType.GetField("map",Private).GetValue(travel);
            var apply=(Button)travelType.GetField("apply",Private).GetValue(travel);
            var restore=(Button)travelType.GetField("restore",Private).GetValue(travel);
            var note=(Label)travelType.GetField("note",Private).GetValue(travel);
            try { Pump(()=>apply.Enabled,5000); }
            catch (TimeoutException ex) { throw new Exception("移动页连接超时：" + ((Label)travelType.GetField("state",Private).GetValue(travel)).Text + " / " + note.Text, ex); }
            var actionSwitches=new[]{"flight","repeat","aim","attack","lead"}.Select(n=>(CheckBox)travelType.GetField(n,Private).GetValue(travel)).ToArray();
            speed.Value=2; height.Value=3; enabled.Checked=true;
            actionSwitches[0].Checked=actionSwitches[4].Checked=true;
            apply.PerformClick();
            Pump(()=>apply.Enabled && note.Text=="已应用移动设置",4000);
            Check(speed.Value==2 && height.Value==3 && enabled.Checked && actionSwitches.Select(b=>b.Checked).SequenceEqual(new[]{true,false,false,false,true}),"apply flight and lead without static aim");
            actionSwitches[0].Checked=actionSwitches[4].Checked=false;
            actionSwitches[1].Checked=actionSwitches[3].Checked=true;
            restore.PerformClick(); Pump(()=>apply.Enabled,4000);
            Check(speed.Value==1 && height.Value==1 && enabled.Checked && actionSwitches.Select(b=>b.Checked).SequenceEqual(new[]{true,false,false,false,true}),"reset only rates and keep live flags, including lead");
            Check(cues.SequenceEqual(new[]{true,true}),"Travel refresh and programmatic checkbox changes must be silent");
            cues.Clear();
            // Another controller can change flight both before a poll and after it.
            var call=type.GetMethod("Call",BindingFlags.Static|BindingFlags.NonPublic);
            string key=(string)travelType.GetField("session",Private).GetValue(travel);
            Func<string,string[]> wire=cmd=>{
                var reply=(Task<string>)call.Invoke(null,new object[]{args[1],cmd});
                Pump(()=>reply.IsCompleted,4000);
                return reply.GetAwaiter().GetResult().Split('\t');
            };
            speed.Value=2;
            Check(wire("TRAVEL\tSET3\t"+key+"\t1\t1\t1\t0")[2]=="OK","external change");
            Pump(()=>!actionSwitches[0].Checked && !actionSwitches[4].Checked,4000);
            Check(speed.Value==2,"poll preserves local rate draft");
            ((System.Windows.Forms.Timer)travelType.GetField("timer",Private).GetValue(travel)).Stop();
            Check(wire("TRAVEL\tSET2\t"+key+"\t1\t3\t1\t1")[2]=="OK","interleaved legacy client change");
            Check(wire("TRAVEL\tPATCH3\t"+key+"\t1\t1\t0\t16\t128")[2]=="OK","other controller enables lead");
            apply.PerformClick(); Pump(()=>apply.Enabled,4000);
            var merged=wire("TRAVEL\tGETPATCH3");
            Check(merged[5]=="2" && merged[6]=="3" && merged[9]=="17","applying speed preserves height, flight and lead");
            cues.Clear();
            var click=enabled.GetType().GetMethod("OnClick",Private);
            click.Invoke(enabled,new object[]{EventArgs.Empty});
            click.Invoke(enabled,new object[]{EventArgs.Empty});
            speed.UpButton();speed.DownButton();
            Check(cues.SequenceEqual(new[]{false,true,true,true}),"Checkbox direction and stepper cues");
            cues.Clear();
            var switchType=app.GetType("SiNiSistar2Trainer.GothicSwitch",true);
            using(var toggle=(Control)Activator.CreateInstance(switchType,"test",System.Drawing.Color.White,100,24))
            {
                switchType.GetProperty("Checked").SetValue(toggle,true,null);
                switchType.GetMethod("OnClick",Private).Invoke(toggle,new object[]{EventArgs.Empty});
                switchType.GetMethod("ToggleFromInput",Private).Invoke(toggle,null);
                Check(cues.SequenceEqual(new[]{false,true}),"Basic switch readback, click and hotkey");
            }
            Console.WriteLine("PASS user actions select the expected sound once; passive state updates remain silent");
            Console.WriteLine("PASS travel tab: speed, height, map toggle and restoring multipliers over the pipe");
            window.Close();
        }
    }
}
