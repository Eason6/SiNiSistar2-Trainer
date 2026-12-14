using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace SiNiSistar2Trainer
{
    internal static partial class StatusInstaller
    {
        internal const string UnityVersion = "2022.3.62";
        const string DumperVersion = "2022.1.0-pre-release.21";
        const string Generator = "MelonLoader/Dependencies/Il2CppAssemblyGenerator/";

        // Use the TOML parser already in the verified loader archive. Never load
        // code from a game directory selected by the user.
        static Type parserType;
        static dynamic ReadTable(ZipArchive loader, string text, string section)
        {
            if (parserType == null)
            {
                var item = Files.Single(f => f.Path == "MelonLoader/net472/Tomlet.dll");
                using (var input = loader.GetEntry(item.Key).Open())
                using (var buffer = new MemoryStream())
                {
                    input.CopyTo(buffer);
                    buffer.Position = 0;
                    if (Digest(buffer) != item.Hash) throw new InvalidDataException("内置配置解析器校验失败");
                    parserType = Assembly.Load(buffer.ToArray()).GetType("Tomlet.TomlParser", true);
                }
            }
            dynamic parser = Activator.CreateInstance(parserType);
            dynamic doc = parser.Parse(text);
            return doc.ContainsKey(section) ? doc.GetSubTable(section) : null;
        }

        static string EnableOffline(ZipArchive loader, string text)
        {
            const string flag="force_offline_generation";
            dynamic settings=ReadTable(loader,text,"unityengine");
            if(settings!=null)
            {
                if(settings.ContainsKey("force_il2cpp_dumper_version"))
                {
                    string forced=settings.GetString("force_il2cpp_dumper_version");
                    if(forced!="" && forced!="0.0.0.0" && forced!=DumperVersion)
                        throw new InvalidDataException("指定的 Cpp2IL 版本与内置版本不符");
                }
                if(settings.ContainsKey("version_override"))
                {
                    string forced=settings.GetString("version_override");
                    if(forced!="" && !Regex.IsMatch(forced,"^"+Regex.Escape(UnityVersion)+@"(?:[abfp]\d+)?$"))
                        throw new InvalidDataException("指定的 Unity 版本与内置版本不符");
                }
                if(settings.ContainsKey(flag) && settings.GetBoolean(flag)) return text;
            }
            // Preserve comments, newlines, unrelated sections and custom settings.
            string nl=text.Contains("\r\n")?"\r\n":"\n";
            string line=flag+" = true";
            string result;
            if(text.Contains("\"\"\"") || text.Contains("'''"))
                throw new InvalidDataException("存在多行字符串，请手动在 [unityengine] 设置 "+line);
            if(settings==null)
                result=text+(text.Length>0 && !text.EndsWith("\n")?nl:"")+"[unityengine]"+nl+line+nl;
            else
            {
                var header=Regex.Match(text,@"(?m)^[ \t]*\[unityengine\][ \t]*(?:#[^\r\n]*)?\r?$");
                if(!header.Success) throw new InvalidDataException("请手动在 [unityengine] 设置 "+line);
                int pos=header.Index+header.Length;
                if(pos>0 && text[pos-1]=='\r') --pos;
                if(!settings.ContainsKey(flag)) result=text.Insert(pos,nl+line);
                else
                {
                    var match=new Regex(@"(?m)^[ \t]*force_offline_generation[ \t]*=[ \t]*(false)[ \t]*(?:#[^\r\n]*)?\r?$").Match(text,pos);
                    if(!match.Success || Regex.IsMatch(text.Substring(pos,match.Index-pos),@"(?m)^[ \t]*\["))
                        throw new InvalidDataException("请手动在 [unityengine] 设置 "+line);
                    int start=match.Groups[1].Index;
                    result=text.Remove(start,5).Insert(start,"true");
                }
            }
            if(!ReadTable(loader,result,"unityengine").GetBoolean(flag))
                throw new InvalidDataException("离线设置验证失败");
            return result;
        }

        // MelonLoader consumes (and removes) the zip. A completed generation
        // keeps its version in Config.cfg, so check the actual files before reuse.
        static void CheckUnityCache(string root, ZipArchive loader, List<FileItem> missing)
        {
            string cfg=SafePath(root,Generator+"Config.cfg");
            string folder=SafePath(root,Generator+"UnityDependencies");
            if(File.Exists(folder) || Directory.Exists(cfg)) throw new IOException("生成器文件路径冲突 "+folder);
            bool current=false;
            if(File.Exists(cfg))
            {
                dynamic table=ReadTable(loader,File.ReadAllText(cfg),"Il2CppAssemblyGenerator");
                current=table!=null && table.ContainsKey("UnityVersion") && table.GetString("UnityVersion")==UnityVersion;
            }
            if(!current)
            {
                // The upstream extractor clears this directory before extracting.
                if(Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
                    throw new IOException("已有未确认版本的 Unity 依赖，请先核对 "+folder);
                return;
            }
            using(var zip=new ZipArchive(Resource("unity.zip"),ZipArchiveMode.Read))
            {
                foreach(var entry in zip.Entries)
                {
                    var file=SafePath(root,Generator+"UnityDependencies/"+entry.FullName);
                    if(!File.Exists(file)) throw new IOException("已有 Unity 依赖不完整，缺少 "+file);
                    using(var expected=entry.Open())
                    using(var actual=File.OpenRead(file))
                        if(Digest(actual)!=Digest(expected)) throw new IOException("已有 Unity 依赖版本冲突 "+file);
                }
            }
            missing.RemoveAll(f=>f.Key=="unity.zip");
        }

        static Action PrepareOffline(string root, ZipArchive loader, List<FileItem> missing)
        {
            string player=SafePath(root,"UnityPlayer.dll");
            if(!File.Exists(player)) throw new IOException("无法确认 Unity 版本，缺少 "+player);
            var info=FileVersionInfo.GetVersionInfo(player);
            string version=info.FileMajorPart+"."+info.FileMinorPart+"."+info.FileBuildPart;
            if(version!=UnityVersion)
                throw new IOException("当前 Unity "+version+"，离线初始化仅支持 "+UnityVersion+"。未写入文件。");
            CheckUnityCache(root,loader,missing);
            string path=SafePath(root,@"UserData\Loader.cfg");
            if(Directory.Exists(path)) throw new IOException("配置文件路径冲突 "+path);
            byte[] original=File.Exists(path)?File.ReadAllBytes(path):null;
            bool bom=original!=null && original.Take(3).SequenceEqual(Encoding.UTF8.GetPreamble());
            var encoding=new UTF8Encoding(bom,true);
            string text,updated;
            try
            {
                int start=bom?3:0;
                text=original==null?"":encoding.GetString(original,start,original.Length-start);
                updated=EnableOffline(loader,text);
            }
            catch(Exception ex){throw new IOException("无法启用离线生成，请核对 "+path+"。"+ex.Message);}
            string prior=original==null?null:Digest(new MemoryStream(original));
            return delegate {
                string safe=SafePath(root,@"UserData\Loader.cfg");
                if(updated==text)
                {
                    using(var current=File.OpenRead(safe))
                        if(Digest(current)!=prior) throw new IOException("配置文件已改变 "+safe);
                    return;
                }
                byte[] bytes=encoding.GetPreamble().Concat(encoding.GetBytes(updated)).ToArray();
                using(var data=new MemoryStream(bytes)) WriteNew(safe,data,null,prior);
            };
        }
    }
}
