using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Sanctum.Status;
using Sanctum.Game;
using Il2CppSiNiSistar2.Obj;
using Il2CppSiNiSistar2.Manager;

// Test-only contracts for deterministic failures that would damage a disposable game session.
namespace MelonLoader
{
    [AttributeUsage(AttributeTargets.Assembly)] public class MelonInfoAttribute:Attribute {public MelonInfoAttribute(Type t,string n,string v,string a){}}
    [AttributeUsage(AttributeTargets.Assembly)] public class MelonGameAttribute:Attribute {public MelonGameAttribute(string a,string b){}}
    public static class MelonLogger {public static void Warning(string s){}}
    public class MelonMod
    {
        public virtual void OnGUI(){} public virtual void OnInitializeMelon(){} public virtual void OnUpdate(){} public virtual void OnFixedUpdate(){} public virtual void OnApplicationQuit(){}
        public virtual void OnSceneWasLoaded(int i,string s){} public virtual void OnSceneWasUnloaded(int i,string s){}
    }
}
namespace UnityEngine { public static class Time { public static float unscaledTime=10; public static float timeScale=1; } }
namespace UnityEngine { public static class Mathf { public static float Sqrt(float n) { return (float)Math.Sqrt(n); } } }
namespace Il2Cpp { public enum SceneID { None,TitleMenu,Monastery } public enum LocalizeID { None } }
namespace Il2CppSystem { public class Object {} }
namespace Il2CppSystem.Threading { public struct CancellationToken {} }
namespace Il2CppSiNiSistar2.Obj
{
    public class Lelia { public float m_SpeedWalk = 2, m_SpeedWalk2 = 3; public Jump Jump = new Jump(); }
    public class Jump
    {
        public class JumpParam { static int next; public IntPtr Pointer = (IntPtr)(++next); public float m_InitSpeed = 8; }
        public JumpParam Param = new JumpParam();
    }
    public enum AbnormalType {}
    public class Extension { public Type GetIl2CppType(){return GetType();} }
    public class AbnormalOne {public Il2Cpp.LocalizeID m_AbnormalNameID,m_FlavorText;}
    public class AbnormalData
    {
        public int MaxLevel=3; public Extension[] m_AbnormalExtensionArray;
        public AbnormalOne GetAbnormalOne(int i){if(i<=0)throw new ArgumentOutOfRangeException();return i>MaxLevel?null:new AbnormalOne();}
    }
    public class AbnormalOriginalWrapper {public AbnormalData OriginalData=new AbnormalData();}
    public class AbnormalList
    {
        public readonly IntPtr Pointer=(IntPtr)15;
        public Dictionary<AbnormalType,int> Levels=new Dictionary<AbnormalType,int>(); public int RejectId;
        public int GetAbnormalLevel(AbnormalType t){int n;return Levels.TryGetValue(t,out n)?n:0;}
        public void DownAbnormal(AbnormalType t){Levels[t]=Math.Max(0,GetAbnormalLevel(t)-1);}
        public void AddAbnormal(AbnormalType t,int n){if((int)t!=RejectId)Levels[t]=Math.Max(GetAbnormalLevel(t),n);}
        public void RemoveAbnormal(AbnormalType t){Levels.Remove(t);}
    }
}
namespace Il2CppSiNiSistar2.Manager
{
    public enum TimeType { InGameAll }
    public sealed class TimeSetting
    {
        readonly Dictionary<Il2CppSystem.Object,float> values=new Dictionary<Il2CppSystem.Object,float>();
        public float Scale {get{return values.Count==0?1f:values.Values.Min();}}
        public void ResitValue(Il2CppSystem.Object owner,float scale){values[owner]=scale;}
        public void ReleaseValue(Il2CppSystem.Object owner){values.Remove(owner);}
    }
    public sealed class MockTime
    {
        readonly TimeSetting group=new TimeSetting();
        public TimeSetting GetTimeRate(TimeType type){return group;}
    }
    public class MockSequence {public bool IsActiveChangeScene; public Il2Cpp.SceneID ActvieSceneID=Il2Cpp.SceneID.Monastery;}
    public class MockSave {public IntPtr Pointer=(IntPtr)20;public string LoadedFileName="Test01";}
    public class MockSaves { public MockSave Main=new MockSave(); }
    public class MockObjects {public Lelia Lelia=new Lelia();}
    public class MockPlayer {public AbnormalList AbnormalList=new AbnormalList();}
    public class MockManager {public Dictionary<AbnormalType,AbnormalOriginalWrapper> AbnormalDict=new Dictionary<AbnormalType,AbnormalOriginalWrapper>();public void LoadAbnormalData(AbnormalType t,Il2CppSystem.Threading.CancellationToken c){} }
    public class MockLanguage {public string GetLcText(Il2Cpp.LocalizeID id){return "";}}
    public static class ManagerList
    {
        public static MockTime Time=new MockTime(); public static bool HasDoneSceneSetUp=true,IsForbiddenManagerAccessState=false;
        public static MockSequence Sequence=new MockSequence(); public static MockSaves SaveData=new MockSaves();
        public static MockObjects Object=new MockObjects(); public static MockPlayer PlayerStatus=new MockPlayer();
        public static MockManager Abnormal=new MockManager(); public static MockLanguage Localize=new MockLanguage();
    }
}
namespace Sanctum.Game
{
    internal sealed class PlayerActions
    {
        internal string Issue = "";
        internal Assist Modes { get; private set; }
        internal void Set(Assist value) { Modes = value; }
        internal void Tick() {} internal void FixedTick() {} internal void Detach() {}
    }
    internal sealed class WorldMapTravel
    {
        internal bool Enabled; internal string Message = "";
        internal void SetEnabled(bool enabled) { Enabled = enabled; }
        internal void Tick() {} internal void Draw() {} internal void Cancel() {} internal void Shutdown() {}
    }
    internal sealed class ArenaFighter
    {
        internal int Id, Target;
        internal object Root = new object();
        internal float Now, TravelTime;
        internal string Last;
        internal void Stop() { Target = 0; }
        internal void Tick(ArenaFighter foe, float now, float dt) { Now = now; TravelTime += dt; }
    }

    internal sealed partial class Arena
    {
        internal void Reset(){} internal void Shutdown(){} internal void Tick(){} internal void DrawPlacement(){}
        internal bool SourceLoaded(string name) => false;
        internal bool SourceUnloaded(string name) => false;
        void TickPlayer(ArenaFighter unit, float now, float dt) { unit.Tick(null, now, dt); }
        bool armed;
        string result="";
        internal string Handle(string[] parts)
        {
            if(parts[2]=="ARM" && parts.Length==5 && parts[3]=="arena-fixture" && parts[4]=="5"){armed=true;result="armed";}
            else if(parts[2]=="ARM" && parts.Length==6 && parts[3]=="arena-fixture" && parts[4]=="5" && int.TryParse(parts[5],out int count) && Sanctum.Status.ArenaRules.Fits(2,count)){armed=true;result="batch "+count;}
            else if(parts[2]=="CANCEL" && parts.Length==4 && parts[3]=="arena-fixture"){armed=false;result="canceled";}
            else if(parts[2]=="ORDER" && parts.Length==8)result=string.Join("/",parts.Skip(4));
            else if(parts[2]!="GET")throw new InvalidOperationException("Invalid test command");
            return string.Join("\t","SST1","ARENA","OK","arena-fixture",Protocol.Enc("test scene"),Protocol.Enc(result),armed?"1":"0")
                +"\nP\t5\t"+Protocol.Enc("test enemy")+"\t当前场景\t"
                +"\nU\t11\t"+Protocol.Enc("first")+"\t12\t12\t0\tN\t0\t\t"+Protocol.Enc("跳击")+"\t1"
                +"\nU\t12\t"+Protocol.Enc("second")+"\t20\t20\t0\tC\t0\t\t"+Protocol.Enc("未适配")+"\t0";
        }
    }
    internal sealed class GameOverlay
    {
        internal GameOverlay(StatusMod mod){}
        internal void Collapse(){} internal void Tick(){} internal void Draw(){} internal void Shutdown(){}
        internal string Pulse(string[] parts){throw new NotSupportedException();}
    }
    internal sealed class SaveLoadObserver : IDisposable
    {
        internal SaveLoadObserver(Action<string> observed) {}
        internal void Check() {}
        public void Dispose() {}
    }
}
internal class RulesSimulation
{
    static readonly StatusMod Mod=new StatusMod();
    static readonly Type Request=typeof(StatusMod).GetNestedType("Request",BindingFlags.NonPublic);
    static readonly MethodInfo Handle=typeof(StatusMod).GetMethod("Handle",BindingFlags.Instance|BindingFlags.NonPublic);
    static string session;
    static int checks;
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
    static string[] Call(string text)
    {
        var req=Activator.CreateInstance(Request,true);
        Request.GetField("Text").SetValue(req,"SST1\t"+text);
        Request.GetField("Token").SetValue(req,CancellationToken.None);
        return ((string)Handle.Invoke(Mod,new[]{req})).Split('\n');
    }
    static string Set(int id,int old,int target,bool confirm=false){return Call(string.Join("\t","SET",session,id,old,target,confirm?"1":"0"))[0].Split('\t')[1];}
    static void CheckOverlay()
    {
        var pause=new OverlayPause();
        var owner=Guid.NewGuid().ToString("N");
        var other=Guid.NewGuid().ToString("N");
        var lease=new OverlaySession(pause.Release);
        Func<string,string,string[]> cmd=(who,verb)=>new[]{"SST1","ORB",who,verb,"1","0","0"};
        lease.Pulse(cmd(owner,"ON"),false,false);
        Check(lease.Enabled && lease.AutoPause,"overlay default");
        UnityEngine.Time.timeScale=.5f;
        pause.Acquire();pause.Acquire();
        Check(pause.Held && UnityEngine.Time.timeScale==0,"overlay holds Unity clock");
        var group=ManagerList.Time.GetTimeRate(TimeType.InGameAll);
        Check(group.Scale==0,"game clock paused");
        Check(lease.Pulse(cmd(other,"OFF"),true,true).Contains("BUSY") && pause.Held,"other client cannot release pause");
        var outside=new Il2CppSystem.Object();group.ResitValue(outside,0);
        lease.Pulse(cmd(owner,"OFF"),true,true);
        Check(!pause.Held && UnityEngine.Time.timeScale==.5f && group.Scale==0,"restore speed and preserve independent pause");
        group.ReleaseValue(outside);
        UnityEngine.Time.timeScale=0;pause.Acquire();pause.Release();
        Check(UnityEngine.Time.timeScale==0 && group.Scale==1,"do not resume already paused clock");
        UnityEngine.Time.timeScale=1;
        lease.Pulse(cmd(owner,"ON"),false,false);lease.Queue("1+");
        var reply=lease.Pulse(cmd(owner,"PING"),false,false).Split('	');
        Check(reply[7]=="1+","action pending");
        var ack=cmd(owner,"PING");ack[6]=reply[6];lease.Pulse(ack,false,false);
        Check(!lease.WaitingForAction,"action acknowledged");
        pause.Acquire();Thread.Sleep(OverlaySession.LeaseMs+50);lease.Tick();
        Check(!lease.Enabled && !pause.Held && UnityEngine.Time.timeScale==1,"lost client restores game");
    }
    static int Main(string[] args)
    {
        var list=ManagerList.PlayerStatus.AbnormalList;
        foreach(var r in Protocol.Catalog)ManagerList.Abnormal.AbnormalDict[(AbnormalType)r.Id]=new AbnormalOriginalWrapper();
        list.AddAbnormal((AbnormalType)Protocol.Barren,1);
        if(args.Length==2 && args[0]=="--serve")
        {
            const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
            ManagerList.SaveData.Main.LoadedFileName="FileEmpty";
            typeof(StatusMod).GetField("root",flags).SetValue(Mod,args[1]);
            typeof(StatusMod).GetField("build",flags).SetValue(Mod,GameBuild.Read(args[1]));
            typeof(StatusMod).GetMethod("Reset",flags).Invoke(Mod,null);
            typeof(StatusMod).GetMethod("Listen",flags).Invoke(Mod,null);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            while(clock.ElapsedMilliseconds<20000){Mod.OnUpdate();Thread.Sleep(8);}
            Mod.OnApplicationQuit();
            return 0;
        }
        var snap=Call("GET");session=snap[0].Split('\t')[2];Check(snap.Length==71,"70 rows");
        var movement = Mod.Travel;
        var tracking = new MagicArrowLead();
        var enemyId = (IntPtr)1;
        var zero = System.Numerics.Vector3.Zero;
        var offset = new System.Numerics.Vector3(2, 0, 0);
        System.Numerics.Vector3 dir;
        tracking.Observe(enemyId, zero, 0);
        Check(!tracking.Ready && !tracking.CanRelease(.02f) && tracking.CanRelease(.13f), "bounded warmup on new target");
        tracking.Observe(enemyId, new System.Numerics.Vector3(0, .1f, 0), .1f);
        Check(tracking.TryDirection(offset, 5, 0, 1, .02f, out dir) && Math.Abs(dir.Y-.2f)<.004f, "arrow leads a rising enemy");
        Check(tracking.TryDirection(offset, 5, 0, .5f, .02f, out dir) && Math.Abs(dir.Y-.4f)<.004f, "arrow clock independent of scene clock");
        tracking.Observe(enemyId, zero, .2f);
        Check(tracking.TryDirection(offset, 5, 0, 1, .02f, out dir) && dir.Y<-.19f, "turnaround discards old direction");
        tracking.Observe(enemyId, zero, .3f);
        Check(tracking.TryDirection(offset, 5, 0, 1, .02f, out dir) && dir.Y==0, "stopped enemy has no stale lead");
        tracking.Observe(enemyId, offset, .35f);
        Check(!tracking.Ready, "teleport resets history");
        tracking.Observe((IntPtr)2, zero, .4f);
        Check(!tracking.Ready, "different enemy does not inherit velocity");
        tracking.Observe((IntPtr)2, new System.Numerics.Vector3(1,0,0), .5f);
        Check(!tracking.TryDirection(offset, 5, 0, 1, .02f, out dir), "unreachable prediction falls back");
        Check(Call("TRAVEL\tSET3\t"+session+"\t1\t1\t0\t24")[0].Split('\t')[9]=="24","autoattack with lead only");
        Check(Call("TRAVEL\tSET2\t"+session+"\t1\t1\t0\t4")[0].Split('\t')[9]=="4" &&
            Call("TRAVEL\tGET3")[0].Split('\t')[9]=="20","legacy controls preserve lead");
        Check(Call("TRAVEL\tSET3\t"+session+"\t1\t1\t0\t0")[0].Split('\t')[9]=="0","all five switches clear");
        foreach (int flags in new[]{1,2,4,8,15,0})
        {
            var reply=Call("TRAVEL\tSET2\t"+session+"\t1\t1\t0\t"+flags)[0].Split('\t');
            Check(reply.Length==10 && reply[2]=="OK" && reply[9]==flags.ToString(),"independent action switches");
        }
        Check(Call("TRAVEL\tSET2\t"+session+"\t4\t4\t0\t16")[0].Split('\t')[2]=="REFUSED" && movement.Speed==1,"reject unknown flags before changing movement");
        Check(Call("TRAVEL\tSET2\told\t1\t1\t0\t15")[0].Split('\t')[2]=="REFUSED" && movement.Actions.Modes==Assist.None,"stale action switches");
        Check(Call("TRAVEL\tGETPATCH")[0].Split('\t').Length==10,"field-level travel edits supported");
        Check(Call("TRAVEL\tPATCH2\t"+session+"\t4\t3\t1\t15\t128")[0].Split('\t')[2]=="REFUSED" &&
            movement.Speed==1 && movement.Actions.Modes==Assist.None,"invalid travel mask leaves values untouched");
        Check(Call("TRAVEL\tPATCH2\told\t4\t3\t1\t15\t127")[0].Split('\t')[2]=="REFUSED" &&
            movement.Speed==1,"stale field-level edit rejected");
        Check(Call("TRAVEL\tGETPATCH3")[0].Split('\t').Length==10,"five-switch patch capability");
        var leadOnly=Call("TRAVEL\tPATCH3\t"+session+"\t4\t3\t1\t16\t128")[0].Split('\t');
        Check(leadOnly[2]=="OK" && leadOnly[5]=="1" && leadOnly[6]=="1" && leadOnly[7]=="0" && leadOnly[9]=="16",
            "lead edit cannot change speed, height or map");
        var oldPatch=Call("TRAVEL\tPATCH2\t"+session+"\t2\t4\t1\t0\t16")[0].Split('\t');
        Check(oldPatch[2]=="OK" && oldPatch[5]=="2" && oldPatch[9]=="0" &&
            Call("TRAVEL\tGETPATCH3")[0].Split('\t')[9]=="16","PATCH2 edits speed and preserves hidden lead");
        var oldFull=Call("TRAVEL\tSET2\t"+session+"\t2\t3\t1\t15")[0].Split('\t');
        Check(oldFull[2]=="OK" && oldFull[9]=="15" && Call("TRAVEL\tGET3")[0].Split('\t')[9]=="31",
            "four-switch clients preserve the fifth switch");
        Check(Call("TRAVEL\tPATCH3\t"+session+"\t4\t3\t1\t0\t256")[0].Split('\t')[2]=="REFUSED" &&
            Call("TRAVEL\tPATCH3\told\t4\t3\t1\t0\t255")[0].Split('\t')[2]=="REFUSED" &&
            movement.Speed==2 && movement.Actions.Modes==Assist.All,"invalid or stale five-switch writes are atomic");
        var reset=Call("TRAVEL\tRESET3\t"+session)[0].Split('\t');
        Check(reset[5]=="1" && reset[6]=="1" && reset[7]=="1" && reset[9]=="31","reset preserves all five switches");
        var disableLead=Call("TRAVEL\tPATCH3\t"+session+"\t5\t5\t0\t0\t128")[0].Split('\t');
        Check(disableLead[2]=="OK" && disableLead[5]=="1" && disableLead[7]=="1" && disableLead[9]=="15",
            "disabling lead preserves the other four switches");
        Call("TRAVEL\tSET3\t"+session+"\t1\t1\t0\t0");
        var player = ManagerList.Object.Lelia;
        movement.Configure(2, 4, true);
        for (int n=0; n<10; n++) movement.Tick();
        Check(player.m_SpeedWalk == 4 && player.m_SpeedWalk2 == 6 && player.Jump.Param.m_InitSpeed == 16, "movement and jump don't accumulate");
        Check(Call("TRAVEL\tSET\tstale\t1\t1\t0")[0].Split('\t')[2] == "REFUSED", "stale travel command");
        Check(Call("TRAVEL\tSET\t"+session+"\tNaN\t1\t0")[0].Split('\t')[2] == "REFUSED" && movement.Map.Enabled, "reject invalid multiplier atomically");
        ManagerList.Object.Lelia = new Lelia();
        movement.Tick();
        Check(player.m_SpeedWalk == 2 && player.Jump.Param.m_InitSpeed == 8 && ManagerList.Object.Lelia.m_SpeedWalk2 == 6, "rebind and restore player on replacement");
        movement.Configure(1, 1, false);
        Check(ManagerList.Object.Lelia.m_SpeedWalk2 == 3 && ManagerList.Object.Lelia.Jump.Param.m_InitSpeed == 8, "restore original parameters");
        foreach(var row in Protocol.Catalog)
        {
            if(row.Id==Protocol.Barren || row.Id==Protocol.Loss)continue;
            if(row.Risk.Length>0)Check(Set(row.Id,0,1)=="REFUSED","risk");
            Check(Set(row.Id,0,1,true)=="APPLIED","enable "+row.Id);
            Check(Set(row.Id,1,4)=="REFUSED","upper bound");
            Check(Set(row.Id,1,3)=="APPLIED","raise");
            Check(Set(row.Id,3,1)=="APPLIED","lower");
            Check(Set(row.Id,1,-1)=="REFUSED","lower bound");
            Check(Set(row.Id,1,0)=="APPLIED","off");
        }
        Check(Set(Protocol.Barren,1,0)=="REFUSED","keep one protection");
        Check(Set(Protocol.Loss,0,1)=="APPLIED" && list.GetAbnormalLevel((AbnormalType)Protocol.Barren)==0,"loss");
        list.RejectId=Protocol.Barren;
        Check(Set(Protocol.Barren,0,1)=="REFUSED" && list.GetAbnormalLevel((AbnormalType)Protocol.Loss)==1,"restore protection");
        list.RejectId=0;
        Check(Set(Protocol.Barren,0,1)=="APPLIED" && list.GetAbnormalLevel((AbnormalType)Protocol.Loss)==0,"reverse");
        int id=Protocol.Catalog[0].Id;
        list.Levels.Clear();list.AddAbnormal((AbnormalType)id,1);
        Check(Set(id,1,0)=="REFUSED","last");
        Check(Set(id,0,3)=="REFUSED","stale expected");
        ManagerList.Sequence.IsActiveChangeScene=true; Check(Call("GET")[0].Split('\t')[1]=="WAIT","loading");
        ManagerList.Sequence.IsActiveChangeScene=false; Check(Set(id,1,2)=="ERROR","stale session");
        ManagerList.SaveData.Main.LoadedFileName="Test02"; var newSession=Call("GET")[0].Split('\t')[2];Check(session!=newSession,"new save");
        ManagerList.Abnormal.AbnormalDict.Remove((AbnormalType)id);session=newSession; Check(Set(id,1,3)=="REFUSED","missing data");
        ManagerList.SaveData.Main.LoadedFileName="FileEmpty";
        Check(Protocol.Dec(Call("GET")[0].Split('\t')[4])=="","unidentified working copy");
        Mod.ObserveLoadedSlot("File01");
        var readSlot=Call("GET")[0].Split('\t');
        Check(Protocol.Dec(readSlot[4])=="File01","manual load source");
        Mod.OnSceneWasLoaded(2,"Town");
        Check(Protocol.Dec(Call("GET")[0].Split('\t')[4])=="File01","keep slot across maps");
        Mod.ObserveLoadedSlot("FileAuto");
        var next=Call("GET")[0].Split('\t');
        Check(Protocol.Dec(next[4])=="FileAuto" && next[2]!=readSlot[2],"autosave and new session");
        Mod.ObserveLoadedSlot("FileAuto");
        Check(Call("GET")[0].Split('\t')[2]!=next[2],"reload same slot invalidates session");
        Mod.OnSceneWasLoaded(0,"TitleMenu");
        Check(Protocol.Dec(Call("GET")[0].Split('\t')[4])=="","title clears last slot");
        var search = new StatusSearch();
        var sample = Protocol.Catalog.Select(r => r.Copy()).ToArray();
        var originalName = sample[0].Name;
        sample[0].Name = "Localized";
        Check(search.Select(sample, 0, originalName).Contains(sample[0]), "overlay fallback name");
        var selected = search.Select(sample, 0, "locali");
        Check(selected.Length == 1 && selected[0] == sample[0] &&
            ReferenceEquals(selected, search.Select(sample, 0, "locali")), "unchanged overlay filter reuses results");
        Check(search.Select(sample, 1, "locali").Length == 0, "filter invalidation");
        var fresh = sample.Select(r => r.Copy()).ToArray();
        fresh[0].Level = 1;
        Check(search.Select(fresh, 1, "locali").Single() == fresh[0], "snapshot invalidation");
        Check(search.Select(fresh, 0, fresh[0].Id.ToString()).Single() == fresh[0], "search by ID");

        foreach (int fps in new[] { 10, 30, 60 })
        {
            var arena = new Arena();
            var fighter = new ArenaFighter { Id = 1, Target = 2 };
            arena.Units.Add(fighter);
            arena.Units.Add(new ArenaFighter { Id = 2 });
            for (int frame = 0; frame < fps; frame++) arena.AdvanceFighters(1f / fps);
            arena.AdvanceFighters(0);
            Check(Math.Abs(fighter.Now - 1) < .00001 && Math.Abs(fighter.TravelTime - 1) < .00001,
                "arena cooldown and pursuit receive one game second at " + fps + " FPS");
        }
        Check(ArenaRules.Fits(0,16) && ArenaRules.Fits(15,1) && !ArenaRules.Fits(15,2) && !ArenaRules.Fits(0,0) && !ArenaRules.Fits(0,17),"arena capacity");
        for(int n=1; n<=ArenaRules.Capacity; n++)
        {
            Check(Math.Abs(ArenaRules.Offset(0,n)+ArenaRules.Offset(n-1,n)) < .00001,"symmetric batch "+n);
            for(int i=1;i<n;i++) Check(ArenaRules.Offset(i,n)>ArenaRules.Offset(i-1,n),"distinct batch positions");
        }
        CheckOverlay();
        Console.WriteLine("PASS "+checks+" simulated assertions, 70 community IDs");
        return 0;
    }
}
