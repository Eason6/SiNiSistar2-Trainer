using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sanctum.Status;

namespace SiNiSistar2Trainer
{
    internal sealed partial class StatusPage : UserControl
    {
        readonly ComboBox paths = new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList, Dock=DockStyle.Fill };
        readonly DataGridView grid = new DataGridView();
        readonly Label state = new Label(), outcome = new Label();
        readonly Button init = new FeedbackButton {Text="初始化"}, launch=new FeedbackButton{Text="启动游戏"}, browse=new FeedbackButton{Text="选择目录"}, retry=new FeedbackButton{Text="刷新 / 重试"};
        readonly System.Windows.Forms.Timer poll=new System.Windows.Forms.Timer{Interval=1200};
        List<Entry> rows;
        string session="", build="", root="";
        internal event Action<string,string> DirectoryChanged;
        internal string GameDirectory { get { return root; } }
        bool working, ready;
        readonly SemaphoreSlim exchangeGate = new SemaphoreSlim(1,1);
        public StatusPage() : this(StatusInstaller.Find()) { }

        internal StatusPage(IEnumerable<string> gameDirectories)
        {
            BuildLayout();
            rows=Protocol.Catalog.Select(x=>x.Copy()).ToList();
            foreach(var r in rows) grid.Rows.Add(r.Name,"—","—","—","—");
            grid.SelectionChanged+=delegate{ShowDetails();};
            grid.CellClick+=async (s,e)=>{if(e.RowIndex>=0 && e.ColumnIndex>=2) await Edit(e.RowIndex,e.ColumnIndex);};
            paths.SelectedIndexChanged+=delegate{SelectRoot();};
            browse.Click+=delegate{using(var d=new FolderBrowserDialog{Description="选择 SiNiSistar 2 游戏安装目录"}) if(d.ShowDialog(this)==DialogResult.OK){
                string problem=StatusInstaller.DirectoryProblem(d.SelectedPath);
                if(problem.Length!=0){outcome.Text=problem;return;}
                if(!paths.Items.Contains(d.SelectedPath)) paths.Items.Add(d.SelectedPath); paths.SelectedItem=d.SelectedPath;
            }};
            init.Click+=async delegate{await Initialize();};
            launch.Click+=delegate{Launch();};
            retry.Click+=async delegate{await Exchange(ready?"RETRY\t"+session:"GET");};
            poll.Tick+=async delegate{if(Visible)await Exchange("GET");};
            foreach(var p in gameDirectories) paths.Items.Add(p);
            if(paths.Items.Count==1) paths.SelectedIndex=0; else SelectRoot();
            VisibleChanged+=async delegate{if(Visible && !IsDisposed){poll.Start(); await Exchange("GET");}else poll.Stop();};
            Disposed+=delegate{poll.Dispose();};
        }
        void SelectRoot()
        {
            string previous = root;
            root=paths.SelectedItem as string ?? "";
            if (!string.Equals(root, previous, StringComparison.OrdinalIgnoreCase) && DirectoryChanged != null)
                DirectoryChanged(previous,root);
            build=GameBuild.Read(root);
            ClearLive(root.Length==0?"请选择游戏目录":"等待游戏插件连接");outcome.Text=""; SetBusy(false);
        }
        void ClearLive(string message)
        {
            session="";ready=false;
            rows=Protocol.Catalog.Select(x=>x.Copy()).ToList();
            Waiting(message); Render();
        }
        void Render()
        {
            for(int i=0;i<rows.Count;i++)
            {
                var r=rows[i]; var cells=grid.Rows[i].Cells;
                string level=r.Level<0?"—":r.Level>0?"Lv"+r.Level:"关闭";
                if (r.Error.Length>0 && r.Level<=0)
                    level=r.Error=="等待状态数据"?"加载中":"不可用";
                SetCell(cells[0],r.Name+(r.Risk.Length>0?"  ⚠":""));
                SetCell(cells[1],level);
                bool usable=ready && r.Error.Length==0 && r.Level>=0;
                SetCell(cells[2],usable && (r.Level>0 || r.Levels.Length>0)?(r.Level>0?"关闭":"开启"):NoAction);
                SetCell(cells[3],usable && r.Level>0?"−":NoAction);
                SetCell(cells[4],usable && r.Levels.Any(v=>v>r.Level)?"+":NoAction);
            }
            ApplyFilter();
        }
        static void SetCell(DataGridViewCell cell,string text)
        {
            if(!Equals(cell.Value,text))cell.Value=text;
        }
        void ShowDetails()
        {
            if(rendering || rows==null) return;
            int i=grid.CurrentCell==null?-1:grid.CurrentCell.RowIndex;
            if(i<0 || i>=rows.Count || !grid.Rows[i].Visible)
            {
                selection.Text="没有匹配的状态"; description.Clear(); return;
            }
            var r=rows[i];
            selection.Text=r.Name+"   ·   ID "+r.Id;
            var parts=new List<string>();
            if(r.Risk.Length>0)parts.Add("风险提示  "+r.Risk);
            if(r.Error.Length>0)parts.Add(r.Error);
            if(r.Levels.Length>0)parts.Add("可用等级  "+string.Join(" / ",r.Levels));
            if(r.Info.Length>0)parts.Add(r.Info);
            string text=string.Join(Environment.NewLine,parts);
            if(description.Text!=text)
            {
                description.Text=text;
                description.Select(0,0);
                description.ScrollToCaret();
            }
        }
        void SetBusy(bool busy)
        {
            working=busy; paths.Enabled=browse.Enabled=!busy; init.Enabled=launch.Enabled=retry.Enabled=!busy && root.Length>0;
        }
        async Task Edit(int index,int column)
        {
            if(working || !ready)return;
            var r=rows[index];
            if(r.Error.Length!=0 || r.Level<0 || Equals(grid.Rows[index].Cells[column].Value,"—"))return;
            int target=column==2?(r.Level>0?0:r.Levels.First()):column==3?r.Levels.Where(v=>v<r.Level).DefaultIfEmpty(0).Max():r.Levels.First(v=>v>r.Level);
            bool risk=r.Level==0 && target>0 && r.Risk.Length>0;
            var original=session; string path=root;
            if(risk && MessageBox.Show(this,r.Name+"\r\n"+r.Risk+"\r\n仍要开启？","确认状态风险",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(original!=session || path!=root || working)return;
            FeedbackSound.Play(target > 0);
            await Exchange(string.Join("\t","SET",original,r.Id,r.Level,target,risk?"1":"0"));
        }
        async Task Initialize()
        {
            if(working || root.Length==0)return;
            using(var d=new Form{Text="确认初始化",StartPosition=FormStartPosition.CenterParent,Size=new Size(690,485),MinimizeBox=false,MaximizeBox=false})
            {
                var files=new ListBox{Dock=DockStyle.Fill,HorizontalScrollbar=true};
                foreach(var f in StatusInstaller.Files) files.Items.Add(f.Path);
                string source=StatusInstaller.UnityArchive.Package=="external"
                    ?"缺少 Unity 依赖时，将从 GitHub 下载 Managed.zip 并校验 SHA-256。\r\n离线使用可预先将原包放在游戏根目录，无需解压。"
                    :"已内置 Unity 依赖。";
                var h=new Label{Dock=DockStyle.Top,Height=126,Text=root+"\r\nMelonLoader 0.7.3 · .NET 6.0.36 x64 · Sanctum Status 2.8.0\r\n内置 Cpp2IL，适用于 Unity "+StatusInstaller.UnityVersion+"。\r\n"+source+"\r\n文件 "+files.Items.Count+" 项，相同文件将复用。另在 UserData\\Loader.cfg 启用离线生成。"};
                var mods=Directory.Exists(Path.Combine(root,"Mods"))?Directory.GetFiles(Path.Combine(root,"Mods"),"*.dll"):new string[0];
                if(mods.Length>0) {h.Height+=22;h.Text+="\r\n已有插件："+string.Join("、",mods.Select(Path.GetFileName));}
                var ok=new FeedbackButton{Text="确认初始化",Dock=DockStyle.Bottom,Height=33,DialogResult=DialogResult.OK};d.Controls.Add(files);d.Controls.Add(h);d.Controls.Add(ok);
                if(d.ShowDialog(this)!=DialogResult.OK)return;
            }
            SetBusy(true);outcome.Text="";ClearLive("正在校验并准备依赖，请稍候");
            try{outcome.Text=await Task.Run(()=>StatusInstaller.Install(root));Waiting("已初始化，等待游戏启动");}
            catch(Exception ex){Waiting("初始化失败");outcome.Text=ex.GetBaseException().Message;}
            finally{if(!IsDisposed)SetBusy(false);}
        }
        async void Launch()
        {
            try
            {
                if(StatusInstaller.Running()){outcome.Text="游戏已经启动";return;}
                var steam=StatusInstaller.Find().Any(x=>string.Equals(x,root,StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(Path.Combine(root,@"..\..\appmanifest_4466620.acf")));
                if(steam)
                {
                    using(Process.Start(new ProcessStartInfo("steam://rungameid/4466620"){UseShellExecute=true})){}
                    outcome.Text="已向 Steam 请求启动游戏";
                    return;
                }
                var path=root;
                using(var process=Process.Start(new ProcessStartInfo(Path.Combine(path,"SiNiSistar2.exe")){WorkingDirectory=path,UseShellExecute=false}))
                {
                    outcome.Text="已从所选目录启动游戏";
                    await Task.Run(()=>process.WaitForExit());
                    if(!IsDisposed && path==root) outcome.Text="游戏已退出，退出码 "+process.ExitCode;
                }
            }catch(Exception ex){outcome.Text=ex.GetBaseException().Message;}
        }
        internal static async Task<string> Call(string path,string command)
        {
            using(var pipe=new NamedPipeClientStream(".",Protocol.Pipe(path),PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification))
            using(var deadline=new CancellationTokenSource(5000))
            using(deadline.Token.Register(()=>pipe.Dispose()))
            {
                await Task.Run(()=>pipe.Connect(180)).ConfigureAwait(false);
                await Protocol.Write(pipe,Protocol.Version+"\t"+command,deadline.Token).ConfigureAwait(false);
                return await Protocol.Read(pipe,524288,deadline.Token).ConfigureAwait(false);
            }
        }
        async Task Exchange(string command)
        {
            if(root.Length==0 || working || IsDisposed)return;
            var path=root;
            bool isPoll=command=="GET";
            if(isPoll) { if(!await exchangeGate.WaitAsync(0))return; }
            else { SetBusy(true); await exchangeGate.WaitAsync(); }
            if(IsDisposed || path!=root){exchangeGate.Release(); if(!IsDisposed && !isPoll)SetBusy(false); return;}
            try
            {
                string answer=await Call(path,command);
                if(IsDisposed || path!=root)return;
                var lines=answer.Split('\n');var head=lines[0].Split('\t');
                if(head.Length!=7 || head[0]!=Protocol.Version || Protocol.Dec(head[3])!=build)throw new InvalidDataException("插件协议或游戏版本不匹配");
                var message=Protocol.Dec(head[6]);
                if(head[1]=="WAIT" || head[1]=="ERROR"){ClearLive(message);if(command!="GET")outcome.Text=message;return;}
                if(lines.Length!=71 || (head[1]!="READY" && head[1]!="APPLIED" && head[1]!="REFUSED"))throw new InvalidDataException("状态清单不完整");
                var live=new List<Entry>();for(int i=1;i<lines.Length;i++)
                {
                    var f=lines[i].Split('\t');if(f.Length!=7 || f[0]!=Protocol.Catalog[i-1].Id.ToString())throw new InvalidDataException("状态 ID 不匹配");
                    live.Add(new Entry{Id=int.Parse(f[0]),Level=int.Parse(f[1]),Levels=f[2].Length==0?new int[0]:Array.ConvertAll(f[2].Split(','),int.Parse),
                        Name=Protocol.Dec(f[3]),Info=Protocol.Dec(f[4]),Risk=Protocol.Dec(f[5]),Error=Protocol.Dec(f[6])});
                }
                rows=live;session=head[2];ready=true;
                Connected(Protocol.Dec(head[4]),Protocol.Dec(head[5]));
                if(command!="GET")outcome.Text=(head[1]=="REFUSED"?"游戏拒绝：":"")+message;Render();
            }
            catch(Exception ex)
            {
                if(IsDisposed || path!=root)return;
                string message=ex is TimeoutException?(StatusInstaller.Running()?"游戏已启动，等待插件连接":"等待游戏启动"):ex.GetBaseException().Message;
                ClearLive(message);
                if(command.StartsWith("SET"))outcome.Text="操作结果未确认，请重新读取游戏状态。"+message;
            }
            finally{exchangeGate.Release(); if(!IsDisposed && !isPoll)SetBusy(false);}
        }
    }
}
