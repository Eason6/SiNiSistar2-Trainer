using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using Sanctum.Status;

namespace SiNiSistar2Trainer
{
    internal static partial class StatusInstaller
    {
        internal const string Receipt = @"SanctumTrainer\install-v2.1.tsv";
        internal static string DirectoryProblem(string root)
        {
            if (string.IsNullOrEmpty(root)) return "请选择游戏目录";
            var missing = new List<string>();
            foreach (var name in new[]{"SiNiSistar2.exe","GameAssembly.dll"})
                if (!File.Exists(Path.Combine(root,name))) missing.Add(name);
            if (!Directory.Exists(Path.Combine(root,"SiNiSistar2_Data"))) missing.Add("SiNiSistar2_Data 文件夹");
            return missing.Count == 0 ? "" : "游戏目录缺少 " + string.Join("、",missing);
        }
        internal static bool Valid(string root) { return DirectoryProblem(root).Length == 0; }
        internal static List<string> Find()
        {
            var found = new List<string>();
            Action<string> add = path => { if (Valid(path) && !found.Contains(path,StringComparer.OrdinalIgnoreCase)) found.Add(path); };
            add(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'));
            add(Environment.CurrentDirectory.TrimEnd(Path.DirectorySeparatorChar));
            foreach (var proc in Process.GetProcessesByName("SiNiSistar2"))
                using (proc) { try { add(Path.GetDirectoryName(proc.MainModule.FileName)); } catch (System.ComponentModel.Win32Exception) {} }
            var steam = (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) ??
                Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath",null)) as string;
            if (!string.IsNullOrEmpty(steam))
            {
                var libraries = new List<string>{steam};
                var vdf = Path.Combine(steam,"steamapps","libraryfolders.vdf");
                if (File.Exists(vdf))
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf),"\"path\"\\s+\"([^\"]+)\""))
                        libraries.Add(m.Groups[1].Value.Replace(@"\\",@"\"));
                foreach (var lib in libraries)
                {
                    var manifest=Path.Combine(lib,"steamapps","appmanifest_4466620.acf");
                    if (!File.Exists(manifest)) continue;
                    var m=Regex.Match(File.ReadAllText(manifest),"\"installdir\"\\s+\"([^\"/\\\\]+)\"");
                    if (m.Success) add(Path.GetFullPath(Path.Combine(lib,"steamapps","common",m.Groups[1].Value)));
                }
            }
            return found;
        }
        internal static bool Running()
        {
            var games=Process.GetProcessesByName("SiNiSistar2");
            foreach (var p in games) p.Dispose();
            return games.Length!=0;
        }
        internal sealed class FileItem
        {
            internal string Package, Key, Path, Hash;
        }
        internal static readonly List<FileItem> Files = GetFiles();
        internal static readonly FileItem UnityArchive = Files.Single(f=>f.Key=="unity.zip");
        static List<FileItem> GetFiles()
        {
            using (var reader = new StreamReader(Resource("payload.tsv"),Encoding.UTF8))
                return reader.ReadToEnd().Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(line=>{
                    var f=line.Split('\t');
                    return new FileItem{Package=f[0],Key=f[1],Path=f[2],Hash=f[3]};
                }).ToList();
        }
        static Stream Resource(string name)
        {
            return typeof(StatusInstaller).Assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException(name);
        }
        static string Digest(Stream stream)
        {
            using (var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
        }
        static string SafePath(string root,string rel)
        {
            if (Path.IsPathRooted(rel)) throw new IOException("无效的文件路径 " + rel);
            string path=Path.GetFullPath(Path.Combine(root,rel));
            if (!path.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase)) throw new IOException("文件超出游戏目录 " + rel);
            for (string part=path; part!=null; part=Path.GetDirectoryName(part))
            {
                if ((File.Exists(part)||Directory.Exists(part)) && (File.GetAttributes(part)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("请使用实际目录，路径中有重解析点 " + part);
                if (string.Equals(root,part,StringComparison.OrdinalIgnoreCase)) break;
            }
            return path;
        }
        static Stream Open(FileItem f, ZipArchive loader,ZipArchive runtime)
        {
            if (f.Package=="embedded") return Resource(f.Key);
            var e=(f.Package=="loader" ? loader : runtime).GetEntry(f.Key);
            if(e==null) throw new InvalidDataException("缺少内置文件 " + f.Key);
            return e.Open();
        }
        internal static string Install(string directory) { return InstallChecked(directory, Running); }

        private static string InstallChecked(string directory, Func<bool> gameRunning)
        {
            var root=Path.GetFullPath(directory).TrimEnd('\\','/');
            string problem=DirectoryProblem(root);
            if (problem.Length!=0) throw new DirectoryNotFoundException(problem);
            using (var guard=new Mutex(false,"Local\\"+Protocol.Pipe(root)+".Install"))
            {
                bool locked;
                try { locked=guard.WaitOne(0); } catch (AbandonedMutexException) { locked=true; }
                if (!locked) throw new IOException("另一个修改器正在初始化");
                try { return Deploy(root, gameRunning); } finally {guard.ReleaseMutex();}
            }
        }
        static string Deploy(string root, Func<bool> gameRunning)
        {
            if (gameRunning()) throw new IOException("游戏仍在运行，请保存并退出后初始化");
            var receipt=SafePath(root,Receipt);
            foreach (var proxy in new[]{"winhttp.dll","dobby.dll","doorstop_config.ini"})
                if (File.Exists(Path.Combine(root,proxy))) throw new IOException("发现其他加载器文件，请先核对 " + Path.Combine(root,proxy));
            string[] previous = File.Exists(receipt) ? File.ReadAllLines(receipt) : null;
            // Only accept the verified component hashes from previous trainer releases.
            var knownPrevious = new Dictionary<string,string[]> {
                {"Mods/Sanctum.Status.dll",new[]{"9C6301BE856DCFEF47F532D67B526D380A32A90C89655A1B919BBA3D733CB055","2860C6E9EC49507727041E69632955A20C618AB0B6E229EE653662B9A0EA12C9","8EB9F112F12B3383BD34BD3581257F833C11B3790697F3BD098D480E3D65C7BB","7026F0637D04F207AE8145D69293A98D83D8BE734026832E7EA13856A4C11411","914CB3EBA3FFF07FC6CAF2AF7DB2D4E39ED8E86A4B880252A717640949BA9BA1","0B059444FBE0F129D019A6872DCC4B0BB5720C3C635F08D63D2BE8207BCF8E0C","1D2E5188465751710F563AC7AB2212B8EA04AC74D56A7A187D865032D50EFC19","0ACF9C2CFB397E4AF514D009A4C87E1DA4FA8946EB47FBA8086785F3D50E9DB1","3A6C9308C8679F518949AE5F6D130F417882EC5F86516CFA493CFCA73801BD2A","B1202717192279CB1DED8B4A42AB4907A8AD432C61A525854A9CA878FAB4E7E2",
                    // 2.6.2 with system feedback or embedded feedback.
                    "943CD80F2EB3675590D8EB9B043E2DA714A14B4B30F27098A6E1E09DD38EE07D","F7ED4F53330C564D3322E54B9C0B6BC1B785E6BB7F083CF438DF43D16FA3F250",
                    // 2.7.0 / 2.7.1 public and local builds.
                    "8DA9EA96A7F14737F9732A77A321DC613E6AC80BB547CC40CE6C829B2793FB78","15D79FA96281A3A3CE99B4EF7AA302D0F26D89E1C3B40FB47D46DA438957AFD7"}},
                {"SanctumTrainer/components.txt",new[]{"A155397AC3EE608DD3D767FA64F958EDEF1B18F93033962974C2EE2A41264BA4","53601ECA4E935832D8A10141057FAB0B7206F78CE79C6C620949120EA99455D3","A93921A7B0354A1F12118F0F65B7F2F568FFD21D3CF2E977FF7D3EE9043C6903","AC336B7B33EE1BBCDE921D87A02662E07EA39F22C8A81C0E0F376494B90B93DB","9EAC426028DA6EE85B8C95DE67723EF9DE726CC0718497EF8C2952B802DFF4F4","09187CDED47B1AC872E56A52E510A71C99550957559C2E526B10A3DB200C31F4","C7B282F458213554F4967644D36E4E2AB3E70FCD1D4C155B640EA13C71CE69EB","5E09F1280BD53747EFD754315306DF6EEEED923D2C3C43DEEC19AF356CE54BC2","EF37915C44C595375F81CFE8921FAF6BCD93E85B5374AFF835C5532D423692CF","ABA45469E6416FDA86DA7CE591D940637AAD4D59097004E5E86695D9CEC9878B",
                    "219D59176A0C778AB1C3EC13817E3EFF584C7FF014667FE54A749C31FA260F18",
                    "A3D5978967D2CD254ECCDEF20DD43EA186F8103AEBC3C95EE583B1CB1D0421CA",
                    // Original 2.8.0 offline package.
                    "44218F76472E6842B9E79953BA7F16787182F44CF0DD298A6180254C55B88272"}}
            };
            const int legacyCount=396;
            bool legacy=previous!=null && previous.Length==legacyCount;
            if (previous != null && !legacy && previous.Length != Files.Count)
                throw new IOException("安装记录与组件数量不匹配 "+receipt);
            var missing = new List<FileItem>();
            var upgrades = new Dictionary<FileItem,string>();
            var journal = new List<string>();
            using(var loader=new ZipArchive(Resource("loader.zip"),ZipArchiveMode.Read))
            using(var runtime=new ZipArchive(Resource("runtime.zip"),ZipArchiveMode.Read))
            {
                for(int i=0;i<Files.Count;i++)
                {
                    var f=Files[i]; var dst=SafePath(root,f.Path);
                    string oldHash=null, origin=null; string[] supportedHash;
                    if(previous!=null && i<previous.Length)
                    {
                        var old=previous[i].Split('\t');
                        if(old.Length!=3 || old[2]!=f.Path || (old[0]!="added" && old[0]!="reused") ||
                            (legacy && knownPrevious.ContainsKey(f.Path) && old[1]==f.Hash) ||
                            (old[1]!=f.Hash && (!knownPrevious.TryGetValue(f.Path,out supportedHash) || !supportedHash.Contains(old[1]))))
                            throw new IOException("安装记录与组件版本不匹配 "+dst);
                        oldHash=old[1]; origin=old[0];
                    }
                    if(f.Package!="external")
                        using(var data=Open(f,loader,runtime))
                            if(Digest(data)!=f.Hash) throw new InvalidDataException("内置文件校验失败 "+f.Path);
                    if(Directory.Exists(dst)) throw new IOException("目录与文件同名 "+dst);
                    if(!File.Exists(dst)) missing.Add(f);
                    else using(var data=File.OpenRead(dst))
                    {
                        var actual=Digest(data);
                        if(actual!=f.Hash)
                        {
                            if(actual!=oldHash)throw new IOException("已有文件版本冲突 "+dst);
                            upgrades.Add(f,actual);
                        }
                    }
                    journal.Add((origin ?? (missing.Contains(f)?"added":"reused"))+"\t"+f.Hash+"\t"+f.Path);
                }
                Action enableOffline=PrepareOffline(root,loader,missing);
                byte[] unity=null;
                if(UnityArchive.Package=="external" && missing.Contains(UnityArchive))
                    unity=AcquireUnity(root);
                if(gameRunning()) throw new IOException("游戏已启动，请退出后重新初始化");
                var manifest=Encoding.UTF8.GetBytes(string.Join("\n",journal));
                if(previous==null) using(var data=new MemoryStream(manifest)) WriteNew(receipt,data,null);
                bool configured=false;
                foreach(var f in missing.Concat(upgrades.Keys).OrderBy(f=>f.Path.Equals("version.dll",StringComparison.OrdinalIgnoreCase)?1:0))
                {
                    if(gameRunning()) throw new IOException("游戏已启动，请退出后重新初始化");
                    if(f.Path.Equals("version.dll",StringComparison.OrdinalIgnoreCase)){enableOffline();configured=true;}
                    string expected;
                    upgrades.TryGetValue(f,out expected);
                    using(var data=f.Package=="external" ? new MemoryStream(unity,false) : Open(f,loader,runtime))
                        WriteNew(SafePath(root,f.Path),data,f.Hash,expected);
                }
                if(!configured)
                {
                    if(gameRunning()) throw new IOException("游戏已启动，请退出后重新初始化");
                    enableOffline();
                }
                if(previous!=null && !previous.SequenceEqual(journal))
                {
                    if(!File.ReadAllLines(receipt).SequenceEqual(previous))throw new IOException("安装记录在更新期间已改变");
                    string receiptHash; using(var data=File.OpenRead(receipt))receiptHash=Digest(data);
                    using(var data=new MemoryStream(manifest))WriteNew(receipt,data,null,receiptHash);
                }
            }
            return "初始化完成，新增 "+missing.Count+" 个文件，复用 "+(Files.Count-missing.Count-upgrades.Count)+" 个。"+
                (upgrades.Count==0?"":"已更新 "+upgrades.Count+" 个组件。");
        }
        static void WriteNew(string path,Stream data,string hash,string expected=null)
        {
            var parent=Path.GetDirectoryName(path);
            Directory.CreateDirectory(parent);
            var tmp=Path.Combine(parent,".sanctum-"+Guid.NewGuid().ToString("N")+".tmp");
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {data.CopyTo(output); output.Flush(true);}
            try
            {
                if(hash!=null) using(var input=File.OpenRead(tmp)) if(Digest(input)!=hash) throw new IOException("写入校验失败 "+path);
                if(expected==null) File.Move(tmp,path);
                else
                {
                    using(var input=File.OpenRead(path)) if(Digest(input)!=expected) throw new IOException("文件在更新期间已改变 "+path);
                    File.Replace(tmp,path,null);
                }
            }
            finally {if(File.Exists(tmp)) File.Delete(tmp);}
        }
    }
}
