using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Text;
using Il2Cpp;
using Il2CppSiNiSistar2.Manager;
using Il2CppSiNiSistar2.Obj;
using MelonLoader;
using Sanctum.Status;
using UnityEngine;
using System.Diagnostics;

[assembly: MelonInfo(typeof(Sanctum.Game.StatusMod), "Sanctum Status", "2.7.0", "Sanctum Trainer Contributors")]
[assembly: MelonGame("Uu", "SiNiSistar2")]
[assembly: System.Reflection.AssemblyVersion("2.7.0.0")]

namespace Sanctum.Game
{
    public sealed class StatusMod : MelonMod
    {
        sealed class Request
        {
            public string Text;
            public CancellationToken Token;
            public readonly TaskCompletionSource<string> Answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        Request pending;
        GameOverlay overlay;
        readonly Arena arena = new Arena();
        internal readonly PlayerTravel Travel = new PlayerTravel();
        internal Arena Arena { get { return arena; } }
        SaveLoadObserver loadObserver;
        string loadedSlot = "";
        string session, build, root, scene, file;
        IntPtr listHandle, saveHandle;
        readonly Dictionary<int,float> lastProbe = new Dictionary<int,float>();
        readonly Dictionary<int,int> attempts = new Dictionary<int,int>();
        readonly Dictionary<int,Entry> details = new Dictionary<int,Entry>();
        int cursor;

        public override void OnInitializeMelon()
        {
            root = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
            build = File.ReadAllText(Path.Combine(root,"build_info.txt")).Trim();
            Reset();
            loadObserver = new SaveLoadObserver(ObserveLoadedSlot);
            overlay = new GameOverlay(this);
            Task.Run((Func<Task>)Listen);
        }
        internal void ObserveLoadedSlot(string name)
        {
            Travel.ResetPlayer();
            Travel.Map.Cancel();
            arena.Reset();
            if (overlay != null) overlay.Collapse();
            loadedSlot = Protocol.SlotName(name);
            Reset();
        }
        public override void OnSceneWasLoaded(int index, string name)
        {
            if (arena.SourceLoaded(name)) return;
            if (string.Equals(name, "TitleMenu", StringComparison.OrdinalIgnoreCase)) { loadedSlot = ""; Travel.Map.Cancel(); }
            Reset();
        }
        public override void OnSceneWasUnloaded(int index, string name) { if (arena.SourceUnloaded(name)) return; Travel.ResetPlayer(); arena.Reset(); if (overlay != null) overlay.Collapse(); Reset(); }
        public override void OnApplicationQuit() { stop.Cancel(); Travel.Map.Shutdown(); Travel.ResetPlayer(); arena.Shutdown(); if (overlay != null) overlay.Shutdown(); if (loadObserver != null) loadObserver.Dispose(); }
        void Reset()
        {
            session = Guid.NewGuid().ToString("N");
            listHandle = saveHandle = IntPtr.Zero;
            file = scene = "";
            cursor = 0; details.Clear(); attempts.Clear(); lastProbe.Clear();
        }
        async Task Listen()
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    using (var pipe = new NamedPipeServerStream(Protocol.Pipe(root), PipeDirection.InOut, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly))
                    {
                        await pipe.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
                        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
                        {
                            deadline.CancelAfter(3500);
                            using (deadline.Token.Register(() => pipe.Dispose()))
                            {
                                var req = new Request { Text = await Protocol.Read(pipe, 256, deadline.Token).ConfigureAwait(false), Token = deadline.Token };
                                Interlocked.Exchange(ref pending,req);
                                using (deadline.Token.Register(() => req.Answer.TrySetCanceled()))
                                    await Protocol.Write(pipe, await req.Answer.Task.ConfigureAwait(false), deadline.Token).ConfigureAwait(false);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (stop.IsCancellationRequested) return;
                    if (!(ex is IOException || ex is OperationCanceledException || ex is ObjectDisposedException))
                        MelonLogger.Warning("状态连接中断: " + ex.Message);
                    await Task.Delay(100).ConfigureAwait(false);
                }
            }
        }
        public override void OnGUI() { if (overlay!=null) overlay.Draw(); arena.DrawPlacement(); Travel.Map.Draw(); }
        public override void OnFixedUpdate() { Travel.Actions.FixedTick(); }

        public override void OnUpdate()
        {
            arena.Tick();
            if (overlay != null) overlay.Tick();
            if (loadObserver != null) loadObserver.Check();
            Travel.Tick();
            var r = Interlocked.Exchange(ref pending,null);
            if (r == null || r.Token.IsCancellationRequested) return;
            try { r.Answer.TrySetResult(Handle(r)); }
            catch (Exception ex) { r.Answer.TrySetResult(Header("ERROR",ex.GetBaseException().Message)); }
        }
        string Header(string code,string msg)
        {
            return string.Join("\t",Protocol.Version,code,session,Protocol.Enc(build),Protocol.Enc(file),Protocol.Enc(scene),Protocol.Enc(msg));
        }
        AbnormalList Current()
        {
            if (!ManagerList.HasDoneSceneSetUp || ManagerList.IsForbiddenManagerAccessState || ManagerList.Sequence == null ||
                ManagerList.Sequence.IsActiveChangeScene || ManagerList.SaveData == null || ManagerList.Object == null ||
                ManagerList.Object.Lelia == null || ManagerList.PlayerStatus == null) return null;
            var save = ManagerList.SaveData.Main;
            var list = ManagerList.PlayerStatus.AbnormalList;
            var activeScene = ManagerList.Sequence.ActvieSceneID;
            var name = activeScene.ToString();
            if (list == null || save == null || activeScene == SceneID.None || activeScene == SceneID.TitleMenu ||
                name.StartsWith("Gallery",StringComparison.Ordinal) || name == "Character_Setting") return null;
            if (loadedSlot.Length == 0 && string.IsNullOrWhiteSpace(save.LoadedFileName)) return null;
            var slot = loadedSlot.Length > 0 ? loadedSlot : Protocol.SlotName(save.LoadedFileName);
            if (save.Pointer != saveHandle || list.Pointer != listHandle || slot != file || name != scene)
            {
                Reset(); saveHandle = save.Pointer; listHandle = list.Pointer; file = slot; scene = name;
            }
            return list;
        }
        string Handle(Request request)
        {
            var p = request.Text.Split('\t');
            if (p.Length < 2 || p[0] != Protocol.Version) return Header("ERROR","协议版本不兼容");
            if (p[1] == "ARENA") return arena.Handle(p);
            if (p[1] == "ORB" && overlay != null) return overlay.Pulse(p);
            var list = Current();
            if (list == null)
            {
                if (listHandle != IntPtr.Zero) Reset();
                return Header("WAIT","等待进入存档或切图完成");
            }
            if (p[1] == "TRAVEL") return Travel.Handle(p, session, scene);
            if (p[1] == "GET" && p.Length == 2)
                return Snapshot(list,"READY","");
            if (p[1] == "RETRY" && p.Length == 3 && p[2] == session)
            {
                attempts.Clear(); lastProbe.Clear();
                return Snapshot(list,"READY","已重新请求缺失数据");
            }
            if (p[1] != "SET" || p.Length != 7 || p[2] != session) return Header("ERROR","会话已改变，请刷新后重新操作");
            int id,expected,target;
            if (!int.TryParse(p[3],out id) || !int.TryParse(p[4],out expected) || !int.TryParse(p[5],out target))
                return Header("ERROR","状态参数无效");
            var row = Protocol.Catalog.Find(x=>x.Id==id);
            if (row == null) return Header("ERROR","未知状态 ID");
            try
            {
                request.Token.ThrowIfCancellationRequested();
                var msg = Apply(list,row,expected,target,p[6] == "1");
                return Snapshot(list,"APPLIED",msg);
            }
            catch (Exception ex) { return Snapshot(list,"REFUSED",ex.GetBaseException().Message); }
        }
        static AbnormalData Data(AbnormalType type)
        {
            var mgr = ManagerList.Abnormal;
            if (mgr == null || mgr.AbnormalDict == null) return null;
            AbnormalOriginalWrapper wrapper;
            return mgr.AbnormalDict.TryGetValue(type,out wrapper) && wrapper != null ? wrapper.OriginalData : null;
        }
        static string Localize(LocalizeID id)
        {
            return (int)id == 0 || ManagerList.Localize == null ? "" : ManagerList.Localize.GetLcText(id) ?? "";
        }
        Entry Metadata(Entry source, AbnormalData data, int level)
        {
            Entry row;
            if (details.TryGetValue(source.Id,out row) && row.Level == level) return row;
            row = source.Copy();
            var choices = new List<int>();
            int max = data.MaxLevel;
            if (max < 1 || max > 1024) throw new InvalidDataException("游戏返回无效等级上限 " + max);
            for (int i=1; i<=max; i++) if (data.GetAbnormalOne(i) != null) choices.Add(i);
            row.Levels = choices.ToArray();
            int displayLevel = level > 0 ? level : choices.FirstOrDefault();
            var one = displayLevel > 0 ? data.GetAbnormalOne(displayLevel) : null;
            if (choices.Count==0) row.Error="游戏未提供可设置的等级";
            if (one != null)
            {
                var name = Localize(one.m_AbnormalNameID);
                if (!string.IsNullOrWhiteSpace(name) && !name.Contains("[[")) row.Name = name;
                row.Info = Localize(one.m_FlavorText);
            }
            var extensions = data.m_AbnormalExtensionArray;
            if (extensions != null && row.Risk.Length == 0)
                foreach (var ext in extensions)
                {
                    if (ext == null) continue;
                    var name = ext.GetIl2CppType().Name;
                    if (name.Contains("SlipDamage") || name.Contains("AutoDead") || name.Contains("GameEnd"))
                    { row.Risk = "此效果写入存档后可能导致读档卡住"; break; }
                }
            row.Level = level;
            details[source.Id] = row;
            return row;
        }
        void Probe()
        {
            var mgr = ManagerList.Abnormal;
            if (mgr == null) return;
            for (int i=0; i<Protocol.Catalog.Count; i++)
            {
                cursor = (cursor+1)%Protocol.Catalog.Count;
                var id = Protocol.Catalog[cursor].Id;
                float last; int count;
                if (details.ContainsKey(id) || (attempts.TryGetValue(id,out count) && count>=8) ||
                    (lastProbe.TryGetValue(id,out last) && Time.unscaledTime-last<8f) || Data((AbnormalType)id)!=null) continue;
                lastProbe[id] = Time.unscaledTime; attempts[id] = count+1;
                mgr.LoadAbnormalData((AbnormalType)id,new Il2CppSystem.Threading.CancellationToken());
                break;
            }
        }
        string Snapshot(AbnormalList list, string code,string msg)
        {
            var sb = new StringBuilder(Header(code,msg));
            foreach (var row in ReadRows(list))
            {
                sb.Append('\n').Append(string.Join("\t",row.Id.ToString(),row.Level.ToString(),string.Join(",",row.Levels),
                    Protocol.Enc(row.Name),Protocol.Enc(row.Info),Protocol.Enc(row.Risk),Protocol.Enc(row.Error)));
            }
            return sb.ToString();
        }
        IEnumerable<Entry> ReadRows(AbnormalList list)
        {
            Probe();
            foreach (var item in Protocol.Catalog)
            {
                var row = item.Copy();
                try
                {
                    var type = (AbnormalType)item.Id;
                    int level = list.GetAbnormalLevel(type);
                    var data = Data(type);
                    if (data != null) row = Metadata(item,data,level).Copy();
                    else { int n; row.Error = attempts.TryGetValue(item.Id,out n) && n>=8 ? "数据缺失，可重试" : "等待状态数据"; }
                    row.Level = level;
                }
                catch (Exception ex) { row.Error = ex.GetBaseException().Message; }
                yield return row;
            }
        }
        internal Entry[] OverlayRows(out string key)
        {
            var list=Current();
            key=session;
            return list==null?null:ReadRows(list).ToArray();
        }
        internal bool CanConfigure() { return Current()!=null; }
        internal string OverlaySet(string key,Entry row,int target,bool confirmed)
        {
            var list=Current();
            if(list==null || key!=session) throw new InvalidOperationException("存档已切换，请重新选择");
            var source=Protocol.Catalog.Find(x=>x.Id==row.Id);
            return Apply(list,source,row.Level,target,confirmed);
        }
        static void Change(AbnormalList list, AbnormalType type, int target)
        {
            int current = list.GetAbnormalLevel(type);
            if (current == target) return;
            if (target == 0) list.RemoveAbnormal(type);
            else if (target > current) list.AddAbnormal(type,target);
            else for (int n=current;n>target;n--)
            {
                list.DownAbnormal(type);
                if (list.GetAbnormalLevel(type)!=n-1) break;
            }
            int actual = list.GetAbnormalLevel(type);
            if (actual != target) throw new InvalidOperationException("游戏返回 Lv" + actual + "，请求 Lv" + target);
        }
        string Apply(AbnormalList list, Entry item, int expected,int target,bool confirmed)
        {
            var type = (AbnormalType)item.Id;
            int current = list.GetAbnormalLevel(type);
            if (current!=expected) throw new InvalidOperationException("当前等级已改变，请重新选择");
            var data = Data(type);
            if (data == null) throw new InvalidOperationException("状态数据尚未载入");
            var row = Metadata(item,data,current);
            if (target < 0 || (target>0 && Array.IndexOf(row.Levels,target)<0)) throw new InvalidOperationException("游戏没有此等级");
            if (target>0 && current==0 && row.Risk.Length!=0 && !confirmed) throw new InvalidOperationException(row.Risk + "，需要确认");
            var other = item.Id==Protocol.Barren ? Protocol.Loss : item.Id==Protocol.Loss ? Protocol.Barren : 0;
            int before = other==0 ? 0 : list.GetAbnormalLevel((AbnormalType)other);
            if (other!=0 && target==0 && before==0) throw new InvalidOperationException("须保留一种加护，请点击另一项进行切换");
            if (current>0 && target==0 && Protocol.Catalog.Count(x => list.GetAbnormalLevel((AbnormalType)x.Id)>0)<=1)
                throw new InvalidOperationException("须保留最后一个异常状态");
            try
            {
                if (target>0 && before>0) Change(list,(AbnormalType)other,0);
                Change(list,type,target);
                if (other!=0 && list.GetAbnormalLevel((AbnormalType)other)!=(target>0?0:before))
                    throw new InvalidOperationException("另一项加护读回不符");
            }
            catch (Exception ex)
            {
                try
                {
                    Change(list,type,current);
                    if (other!=0) Change(list,(AbnormalType)other,before);
                }
                catch (Exception restore) {throw new InvalidOperationException(ex.Message + "。恢复失败：" + restore.Message);}
                throw new InvalidOperationException(ex.Message + "。已读回操作前等级");
            }
            return row.Name + " 已读回 Lv" + target + (other==0?"":"，另一项加护 Lv"+list.GetAbnormalLevel((AbnormalType)other)) + "。存档写入尚未验证";
        }
    }
}
