using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class OverlayFocus
{
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr devmode, int flags, uint access, IntPtr security);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Startup
    {
        public int size; public string reserved,desktop,title;
        public int x,y,width,height,charsX,charsY,fill,flags; public short show,cbReserved;
        public IntPtr reserved2,stdin,stdout,stderr;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Child { public IntPtr process,thread; public int pid,tid; }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcess(string exe,System.Text.StringBuilder command,IntPtr procSecurity,IntPtr threadSecurity,
        bool inherit,uint flags,IntPtr environment,string directory,ref Startup startup,out Child process);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle,uint ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process,out uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint tid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool GetUserObjectInformation(IntPtr h,int index,System.Text.StringBuilder name,int size,out int required);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();

    static void Pump(Func<bool> predicate)
    {
        var clock=Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(10); if(predicate())return; }
        while(clock.ElapsedMilliseconds<3000);
        throw new Exception("Timed out waiting for the overlay window state");
    }

    static void CheckOfflinePages(Form trainer, Assembly app)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var tabs = (TabControl)System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<TabControl>(trainer.Controls));
        tabs.SelectedIndex = 1;
        Application.DoEvents();
        var page = tabs.SelectedTab.Controls[0];
        var faq = (Button)page.GetType().GetField("faq",fields).GetValue(page);
        var retry = (Button)page.GetType().GetField("retry",fields).GetValue(page);
        if (retry.Enabled || !faq.Enabled || retry.Parent != faq.Parent || retry.Right > faq.Left)
            throw new Exception("Offline FAQ must be immediately to the right of refresh");
        app.GetType("Sanctum.Status.FeedbackSound",true).GetField("Play",BindingFlags.NonPublic|BindingFlags.Static)
            .SetValue(null,(Action<bool>)(_=>{}));
        var grid = (DataGridView)page.GetType().GetField("grid",fields).GetValue(page);
        grid.CurrentCell = grid.Rows[1].Cells[0];
        faq.PerformClick();
        var help = (Form)page.GetType().GetField("faqWindow",fields).GetValue(page);
        if (help == null || !help.Visible || help.Owner != trainer) throw new Exception("FAQ did not open");
        var helpTabs = (TabControl)help.Controls[0];
        var answers = (RichTextBox)helpTabs.TabPages[0].Controls[0];
        if (!answers.Text.Contains("103") || !answers.Text.Contains("CG")) throw new Exception("Missing status FAQ");
        helpTabs.SelectedIndex = 1;
        var results = (ListBox)help.GetType().GetField("results",fields).GetValue(help);
        var query = (TextBox)help.GetType().GetField("search",fields).GetValue(help);
        var detail = (RichTextBox)help.GetType().GetField("detail",fields).GetValue(help);
        if (results.Items.Count != 70 || !detail.Text.Contains("1681275188")) throw new Exception("Wrong initial FAQ selection");
        query.Text = "926180454";
        if (results.Items.Count != 1 || !detail.Text.Contains("Lv3") || !detail.Text.Contains("Lv4"))
            throw new Exception("Stone level lookup failed");
        query.Text = "no-result";
        if (results.Items.Count != 0 || !detail.Text.Contains("没有匹配")) throw new Exception("Stale FAQ result");
        faq.PerformClick();
        if (trainer.OwnedForms.Length != 1) throw new Exception("Multiple FAQ windows");
        help.Close();
        Application.DoEvents();
        if (page.GetType().GetField("faqWindow",fields).GetValue(page) != null) throw new Exception("FAQ not released");

        tabs.SelectedIndex = 3;
        Application.DoEvents();
        var travel = tabs.SelectedTab.Controls[0];
        foreach (string name in new[]{"map","flight","repeat","aim","attack","lead","apply","restore","speed","height"})
        {
            var control = (Control)travel.GetType().GetField(name,fields).GetValue(travel);
            if (control.Enabled || !control.Visible || control.Width <= 0 || control.Right > control.Parent.ClientSize.Width)
                throw new Exception("Offline travel layout failed for "+name);
        }
    }

    static void Check(string exe)
    {
        const BindingFlags instance=BindingFlags.NonPublic|BindingFlags.Instance;
        var type=Assembly.LoadFrom(exe).GetType("SiNiSistar2Trainer.TrainerForm",true);
        var restore=type.GetMethod("RestoreDesktop",instance);
        var show=type.GetMethod("ShowWindowAsync",BindingFlags.Static|BindingFlags.NonPublic);
        var minimize=type.GetField("MinimizeNoActivate",BindingFlags.Static|BindingFlags.NonPublic).GetRawConstantValue();
        using(var trainer=(Form)Activator.CreateInstance(type,instance,null,new object[]{false},null))
        using(var peer=new Form())
        {
            trainer.ShowInTaskbar=peer.ShowInTaskbar=false;
            type.GetField("_hotkeysEnabled",instance).SetValue(trainer,false);
            trainer.Show();peer.Show();peer.Activate();
            Pump(()=>GetActiveWindow()==peer.Handle);
            show.Invoke(null,new object[]{trainer.Handle,minimize});
            Pump(()=>IsIconic(trainer.Handle));
            restore.Invoke(trainer,new object[]{false});
            Application.DoEvents();
            if(!IsIconic(trainer.Handle)||GetActiveWindow()!=peer.Handle)
                throw new Exception("A background transition raised the trainer");
            restore.Invoke(trainer,new object[]{true});
            Pump(()=>!IsIconic(trainer.Handle));
            if(GetActiveWindow()!=peer.Handle)throw new Exception("Returning to the trainer took focus from another application");
            CheckOfflinePages(trainer, type.Assembly);
            trainer.Close();peer.Close();
        }
    }

    [STAThread] static int Main(string[] args)
    {
        if(args.Length==3)
        {
            // Refuse to show any windows unless the OS placed us on the requested private desktop.
            var actual=new System.Text.StringBuilder(256);int used;
            if(!GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()),2,actual,actual.Capacity*2,out used)
                || actual.ToString()!=args[1] || !args[1].StartsWith("SanctumFocusTest-"))return 2;
            try{Check(args[0]);return 0;}
            catch(Exception ex){System.IO.File.WriteAllText(args[2],ex.GetBaseException().Message);return 1;}
        }
        string name="SanctumFocusTest-"+Guid.NewGuid().ToString("N");
        IntPtr desktop=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0x01ff,IntPtr.Zero);
        if(desktop==IntPtr.Zero){Console.Error.WriteLine(new Win32Exception().Message);return 1;}
        try
        {
            string exe=Assembly.GetExecutingAssembly().Location;
            string report=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exe),name+".txt");
            var startup=new Startup {size=Marshal.SizeOf(typeof(Startup)),desktop=name};
            var command=new System.Text.StringBuilder(string.Format("\"{0}\" \"{1}\" \"{2}\" \"{3}\"",exe,args[0],name,report));
            Child child;
            if(!CreateProcess(exe,command,IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,null,ref startup,out child))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                if(WaitForSingleObject(child.process,20000)!=0)
                {
                    using(var process=Process.GetProcessById(child.pid))process.Kill();
                    throw new TimeoutException("Private test desktop timed out");
                }
                uint code;
                if(!GetExitCodeProcess(child.process,out code) || code!=0)
                    throw new Exception(System.IO.File.Exists(report)?System.IO.File.ReadAllText(report):"Private test desktop verification failed");
            }
            finally{CloseHandle(child.thread);CloseHandle(child.process);}
            Console.WriteLine("PASS private desktop: minimize, disconnect and explicit restore preserve another application's focus; offline FAQ navigation and travel layout verified");
            return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
        finally{CloseDesktop(desktop);}
    }
}
