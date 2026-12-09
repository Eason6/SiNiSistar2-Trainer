using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// All addresses are allocated by this test. The bridge receives the Windows
// current-process pseudo-handle and never searches for a game process.
internal sealed class NativeChecks : IDisposable
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern IntPtr VirtualAlloc(IntPtr hint, UIntPtr bytes, uint flags, uint protection);
    [DllImport("kernel32.dll")]
    static extern bool VirtualFree(IntPtr address, UIntPtr bytes, uint flags);

    // The game's x64 class scanner expects pointers above 256 MiB. Allocate a
    // single zeroed, read/write-only fixture in the upper part of our own address space.
    const int Capacity = 256 * 1024;
    readonly IntPtr heap = VirtualAlloc(IntPtr.Zero,(UIntPtr)Capacity,0x103000,4);
    int used;
    IntPtr Block(int bytes = 512)
    {
        if (heap == IntPtr.Zero || used + bytes > Capacity) throw new InvalidOperationException("Fixture allocation failed");
        var result = IntPtr.Add(heap,used);
        used += (bytes + 7) & ~7;
        return result;
    }

    IntPtr TypeInfo(params object[] fields)
    {
        var type = Block();
        var data = Block(Math.Max(32, fields.Length / 2 * 32));
        Marshal.WriteIntPtr(type, 0x80, data);
        Marshal.WriteInt16(type, 0x124, (short)(fields.Length / 2));
        for (int i = 0; i < fields.Length; i += 2)
        {
            var name = Block(128);
            var bytes = Encoding.ASCII.GetBytes((string)fields[i]);
            Marshal.Copy(bytes, 0, name, bytes.Length);
            Marshal.WriteIntPtr(data, i / 2 * 32, name);
            Marshal.WriteInt32(data, i / 2 * 32 + 24, (int)fields[i + 1]);
        }
        return type;
    }

    IntPtr ObjectWithType(IntPtr type)
    {
        var obj = Block();
        Marshal.WriteIntPtr(obj, type);
        return obj;
    }

    IntPtr Table(int first)
    {
        var array = Block();
        Marshal.WriteInt32(array, 24, 1);
        Marshal.WriteInt32(array, 32, first);
        return array;
    }

    static FieldInfo Field(object obj, string name) { return obj.GetType().GetField(name, Instance); }
    static object Call(object obj, string name, params object[] args)
    { return obj.GetType().GetMethod(name, Instance).Invoke(obj, args); }
    static void Check(bool pass, string message) { if (!pass) throw new Exception(message); }

    readonly IntPtr managerType, hpType, hp, hpTable, mpTable, power, abnormal, activeList;
    readonly IntPtr rpType, roType, enhance, attacks;
    IntPtr AttachStat(IntPtr ps, int offset, int value, IntPtr type)
    {
        var stat = ObjectWithType(type);
        Marshal.WriteIntPtr(ps, offset, stat);
        for (int n = 0; n < 4; n++)
        {
            var prop = ObjectWithType(n < 2 ? rpType : roType);
            Marshal.WriteInt32(prop, 16, value);
            Marshal.WriteIntPtr(stat, 16 + n * 8, prop);
        }
        return stat;
    }

    NativeChecks()
    {
        managerType = TypeInfo("<Instance>k__BackingField",16,"m_Debugger",24,"m_PlayerStatusManager",32);
        var statics = Block();
        var manager = Block();
        Marshal.WriteIntPtr(managerType, 0xb8, statics);
        Marshal.WriteIntPtr(statics, 16, manager);
        var ps = ObjectWithType(TypeInfo("<HP>k__BackingField",16,"<MP>k__BackingField",24,
            "m_MaxHP",32,"m_MaxMp",36,"m_HpLvProp",40,"m_MpLvProp",48,
            "m_RelicsProp",56,"<RelicsProp>k__BackingField",64,"m_EnhanceParameter",72,
            "<AbnormalList>k__BackingField",80));
        Marshal.WriteIntPtr(manager, 32, ps);
        rpType = TypeInfo("value",16); roType = TypeInfo("latestValue",16);
        for (int off = 40; off <= 64; off += 8)
        {
            var prop = ObjectWithType(off == 64 ? roType : rpType);
            Marshal.WriteInt32(prop, 16, 1);
            Marshal.WriteIntPtr(ps, off, prop);
        }
        hpType = TypeInfo("m_CurrentProperty",16,"m_MaxProperty",24,
            "<CurrentProperty>k__BackingField",32,"<MaxProperty>k__BackingField",40,
            "<DontSub>k__BackingField",64);
        hp = AttachStat(ps,16,100,hpType);
        AttachStat(ps,24,60,hpType);
        enhance = ObjectWithType(TypeInfo("m_MaxHPArray",16,"m_MaxMPArray",24,"m_EnhanceAttackArray",32));
        Marshal.WriteIntPtr(ps,72,enhance);
        hpTable = Table(100); mpTable = Table(60); power = Table(20);
        Marshal.WriteIntPtr(enhance,16,hpTable); Marshal.WriteIntPtr(enhance,24,mpTable);
        attacks = Table(0);
        Marshal.WriteIntPtr(enhance,32,attacks);
        var weapon = ObjectWithType(TypeInfo("m_PowerArray",16));
        Marshal.WriteIntPtr(attacks,32,weapon); Marshal.WriteIntPtr(weapon,16,power);
        var statuses = ObjectWithType(TypeInfo("<AddedArray>k__BackingField",16));
        activeList = Block(1024);
        Marshal.WriteInt32(activeList,24,1);
        Marshal.WriteIntPtr(ps,80,statuses); Marshal.WriteIntPtr(statuses,16,activeList);
        abnormal = ObjectWithType(TypeInfo("m_AbnormalType",16,"m_ToLevel0",24,
            "<DeleteTimer>k__BackingField",28,"m_LevelRp",32,"m_Level",40));
        Marshal.WriteInt32(abnormal,16,960050227); Marshal.WriteInt32(abnormal,40,2);
        Marshal.WriteIntPtr(activeList,32,abnormal);
    }

    void Attach(object bridge)
    {
        Field(bridge,"_handle").SetValue(bridge,new IntPtr(-1));
        Field(bridge,"_managerListClassPtr").SetValue(bridge,(ulong)managerType.ToInt64());
    }

    static void CheckWriterInOtherProcess(Assembly app, int pid, bool available)
    {
        using(var child=Process.Start(new ProcessStartInfo {
            FileName=Assembly.GetExecutingAssembly().Location,
            Arguments="\"" + app.Location + "\" --claim " + pid + " " + available,
            UseShellExecute=false, CreateNoWindow=true }))
        {
            Check(child.WaitForExit(10000) && child.ExitCode==0, "cross-process game writer ownership");
        }
    }

    void Run(Assembly app)
    {
        var trainer = app.GetType("SiNiSistar2Trainer.TrainerForm", true);
        var bridgeType=app.GetType("SiNiSistar2Trainer.MemoryBridge",true);
        var select=bridgeType.GetMethod("SelectTarget",BindingFlags.Static|BindingFlags.NonPublic);
        Func<string[],string,int> choose=(paths,dir)=>(int)select.Invoke(null,new object[]{paths,dir});
        Check(choose(new[]{@"D:\game",@"E:\test"},@"e:\TEST\")==1, "use selected copy");
        Check(choose(new[]{@"D:\game",@"E:\test"},"")==-1 &&
            choose(new[]{@"E:\test",@"E:\test"},@"E:\test")==-1, "reject ambiguous game");
        Check(choose(new[]{@"D:\game"},@"E:\test")==-1 && choose(new[]{@"D:\game"},"")==0,
            "unselected copy cannot override selected directory");
        int pid;
        using (var process=Process.GetCurrentProcess()) pid=process.Id;
        using (var form=(Form)Activator.CreateInstance(trainer,Instance,null,new object[]{false},null))
        {
            var bridge = Field(form,"_mem").GetValue(form);
            var toggle = Field(form,"_swLockHp").GetValue(form);
            var footer = (Label)Field(form,"_lblFooter").GetValue(form);
            toggle.GetType().GetProperty("Checked").SetValue(toggle,true,null);
            Check(footer.Text.Contains("待开启"),"offline enable must be pending");
            Check(((string)Call(form,"OrbRequest","PING")).Split('\t')[4]=="0","overlay must not advertise an unconfirmed switch");
            toggle.GetType().GetProperty("Checked").SetValue(toggle,false,null);
            Check(footer.Text.Contains("待关闭"),"offline disable must be pending");
            Call(form,"ResetAll");
            Check(footer.Text.Contains("尚未读回"),"offline reset must not report success");

            // The test register callback doesn't touch the desktop's hotkeys.
            Call(form,"RegisterAvailableHotkeys",(Func<int,Keys,bool>)((id,key)=>key!=Keys.F2 && key!=Keys.F4));
            Check(footer.Text.Contains("F2、F4"),"hotkey conflict names");
            var registered=(List<int>)Field(form,"_registeredHotkeys").GetValue(form);
            Check(registered.Count==3,"report partial hotkey success");
            registered.Clear();

            Check((bool)Call(bridge,"ClaimWriter",pid),"first window acquires writer");
            Attach(bridge);
            Marshal.WriteInt16(hpType,0x124,4); // DontSub not yet present
            Call(bridge,"ReadState");
            Check(!(bool)Call(bridge,"SetHpDontSub",true),"unknown field must refuse write");
            Check(Marshal.ReadByte(hp,0x34)==0 && Marshal.ReadByte(hp,64)==0,"unmatched field wrote data");
            Marshal.WriteInt16(hpType,0x124,5);
            Field(bridge,"_nextFieldProbe").SetValue(bridge,DateTime.MinValue);
            bool locked=(bool)Call(bridge,"SetHpDontSub",true);
            if (!locked || Marshal.ReadByte(hp,64)!=1)
                throw new Exception("Late field retry failed in synthetic fixture. " + Call(bridge,"GetDiagnosticsText") +
                    " fixture class=" + managerType.ToString("X") + " hp class=" + hpType.ToString("X"));
            Call(form,"OnPollTick",null,EventArgs.Empty);
            Check(Marshal.ReadByte(hp,64)==0,"queued disable must be retried");
            Marshal.WriteByte(hp,64,1);
            Call(form,"OnPollTick",null,EventArgs.Empty);
            Check(((string)Call(form,"OrbRequest","PING")).Split('\t')[4]=="1","overlay mask uses actual game state");
            Call(form,"ApplyOrbSwitch",toggle,false);
            Check(Marshal.ReadByte(hp,64)==0,"overlay can clear a flag even if desktop is unchecked");

            Marshal.WriteIntPtr(activeList,32,IntPtr.Zero);
            Marshal.WriteIntPtr(activeList,32 + 64 * 8,abnormal);
            Marshal.WriteInt32(activeList,24,65);
            var crowded=Call(bridge,"ReadState");
            Check((int)Field(crowded,"DefilementLevel").GetValue(crowded)==2,"late defilement in 65-slot array");
            Check((bool)Call(bridge,"DecreaseDefilement",true),"purify known status");
            Marshal.WriteInt32(activeList,24,0);
            Marshal.WriteByte(abnormal,24,77); // removed slot now belongs to a different object
            Call(bridge,"ReadState");
            Check(Marshal.ReadByte(abnormal,24)==77,"poll touched removed status");

            Marshal.WriteInt32(activeList,24,-1);
            var unreadable=Call(bridge,"ReadState");
            Check((int)Field(unreadable,"DefilementLevel").GetValue(unreadable)<0,"unreadable list reported as clean");
            Marshal.WriteInt32(activeList,24,0);
            foreach (var pair in new[]{Tuple.Create("_stHpCur",100),Tuple.Create("_stMpCur",60)})
            {
                var input=Field(form,pair.Item1).GetValue(form);
                input.GetType().GetProperty("Value").SetValue(input,999m,null);
                ((EventHandler)Field(input,"ValueCommitted").GetValue(input))(input,EventArgs.Empty);
                Check(footer.Text.EndsWith(pair.Item2.ToString()),"footer must show the clamped current value");
            }
            Marshal.WriteIntPtr(enhance,32,IntPtr.Zero);
            Call(form,"ApplyMultiplier",3.0);
            Marshal.WriteIntPtr(enhance,32,attacks);
            Call(form,"OnPollTick",null,EventArgs.Empty);
            Check(Marshal.ReadInt32(power,32)==60,"pending multiplier must retry in the same scene");
            Marshal.WriteIntPtr(enhance,32,IntPtr.Zero);
            Call(form,"ApplyMultiplier",4.0);
            Call(form,"OnGameDirectoryChanged",@"D:\game",@"E:\test");
            Marshal.WriteIntPtr(enhance,32,attacks);
            Call(form,"OnPollTick",null,EventArgs.Empty);
            Check(Marshal.ReadInt32(power,32)==60,"changing copies must drop the pending 4x edit");
            Check((bool)Call(bridge,"SetHpMax",130,true) && (bool)Call(bridge,"SetMpMax",80,true) &&
                (bool)Call(bridge,"ApplyAttackMultiplier",2.0),"apply known tables");
            Check(Marshal.ReadInt32(hpTable,32)==130 && Marshal.ReadInt32(mpTable,32)==80 &&
                Marshal.ReadInt32(power,32)==40,"modified table values");
            CheckWriterInOtherProcess(app,pid,false);
            var end = new FormClosingEventArgs(CloseReason.ApplicationExitCall,false);
            Call(form,"OnFormClosing",end);
            Check(!end.Cancel && Marshal.ReadInt32(hpTable,32)==100 && Marshal.ReadInt32(mpTable,32)==60 &&
                Marshal.ReadInt32(power,32)==20,"normal close restores owned values");
        }
        CheckWriterInOtherProcess(app,pid,true);
        Marshal.WriteByte(hp,64,1);
        using(var form=(Form)Activator.CreateInstance(trainer,Instance,null,new object[]{false},null))
        {
            var bridge=Field(form,"_mem").GetValue(form);
            Attach(bridge);
            Call(form,"OnPollTick",null,EventArgs.Empty);
            Call(form,"OnPollTick",null,EventArgs.Empty);
            var toggle=Field(form,"_swLockHp").GetValue(form);
            Check((bool)toggle.GetType().GetProperty("Checked").GetValue(toggle,null),"reopen shows active lock");
            toggle.GetType().GetProperty("Checked").SetValue(toggle,false,null);
            Check(Marshal.ReadByte(hp,64)==0,"first toggle can disable existing lock");
            Field(bridge,"_handle").SetValue(bridge,IntPtr.Zero);
        }
        var reopened = Activator.CreateInstance(app.GetType("SiNiSistar2Trainer.MemoryBridge"),Instance,null,new object[]{false},null);
        Attach(reopened); Call(reopened,"ReadState");
        Check((bool)Call(reopened,"ApplyAttackMultiplier",2.0) && Marshal.ReadInt32(power,32)==40,
            "new window must not scale the previous window's multiplier twice");
        Check((bool)Call(reopened,"RestoreChangedTables") && Marshal.ReadInt32(power,32)==20,"new bridge restores 1x");
        Field(reopened,"_handle").SetValue(reopened,IntPtr.Zero);
    }

    public void Dispose() { VirtualFree(heap,UIntPtr.Zero,0x8000); }

    [STAThread] static int Main(string[] args)
    {
        try
        {
            var app=Assembly.LoadFrom(args[0]);
            if(args.Length==4 && args[1]=="--claim")
            {
                using(var bridge=(IDisposable)Activator.CreateInstance(app.GetType("SiNiSistar2Trainer.MemoryBridge"),
                    Instance,null,new object[]{false},null))
                    Check((bool)Call(bridge,"ClaimWriter",int.Parse(args[2]))==bool.Parse(args[3]),"unexpected writer claim");
                return 0;
            }
            using(var fixture=new NativeChecks()) fixture.Run(app);
            Console.WriteLine("PASS isolated native controls: field discovery/retry, removed status, pending toggles, HP/MP readback, 65-slot status, retry, reopening, target selection and cross-process writer ownership");
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
