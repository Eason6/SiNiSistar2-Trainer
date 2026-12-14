using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Sanctum.Status
{
    internal static class GameBuild
    {
        // Both ends of the pipe must use the same label, including on an
        // installation where optional version files are missing or locked.
        internal static string Read(string root)
        {
            if (string.IsNullOrEmpty(root)) return "";
            string build = ReadLabel(Path.Combine(root,"build_info.txt"), false);
            if (build.Length != 0) return build;
            build = ReadLabel(Path.Combine(root,"readme.txt"), true);
            return build.Length == 0 ? "未知版本" : build;
        }

        static string ReadLabel(string path, bool readme)
        {
            try
            {
                if (!File.Exists(path)) return "";
                using (var input = new StreamReader(path, Encoding.UTF8, true))
                {
                    var buffer = new char[8192];
                    string text = new string(buffer, 0, input.ReadBlock(buffer, 0, buffer.Length));
                    if (!readme) return text.Trim();
                    using (var lines = new StringReader(text))
                        for (int i=0; i<10; ++i)
                        {
                            string line = lines.ReadLine();
                            if (line == null) break;
                            var match = Regex.Match(line, @"\d+\.\d+\.\d+");
                            if (match.Success) return "v" + match.Value;
                        }
                }
            }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
            return "";
        }
    }

    [Flags]
    internal enum Assist { None = 0, Flight = 1, Repeat = 2, Aim = 4, Attack = 8, Lead = 16, All = 31 }

    [Flags]
    internal enum TravelFields
    {
        None = 0, Flight = 1, Repeat = 2, Aim = 4, Attack = 8,
        Speed = 16, Height = 32, Map = 64, Lead = 128,
        Legacy = Flight | Repeat | Aim | Attack | Speed | Height | Map,
        All = Legacy | Lead
    }

    internal static class TravelFieldExtensions
    {
        // PATCH2 assigned bit 16 to speed before assist bit 16 was used for lead.
        internal static Assist ToAssists(this TravelFields fields)
        {
            const Assist original = Assist.Flight | Assist.Repeat | Assist.Aim | Assist.Attack;
            var modes = (Assist)((int)fields & (int)original);
            if ((fields & TravelFields.Lead) != 0) modes |= Assist.Lead;
            return modes;
        }
    }

    internal sealed class Entry
    {
        public int Id, Level = -1;
        public string Name, Risk, Info = "", Error = "";
        public int[] Levels = new int[0];
        public Entry Copy() { return (Entry)MemberwiseClone(); }
    }

    internal sealed class StatusSearch
    {
        readonly Dictionary<int,string> names = new Dictionary<int,string>();
        Entry[] source, result;
        string keyword;
        int filter;

        internal StatusSearch()
        {
            foreach (var row in Protocol.Catalog) names.Add(row.Id, row.Name);
        }

        internal Entry[] Select(Entry[] rows, int mode, string query)
        {
            if (rows == source && mode == filter && query == keyword) return result;
            source = rows;
            filter = mode;
            keyword = query;
            if (mode == 0 && query.Length == 0) return result = rows;
            var matches = new List<Entry>();
            foreach (var row in rows)
            {
                if ((mode == 1 && row.Level <= 0) || (mode == 2 && row.Risk.Length == 0)) continue;
                if (query.Length == 0 || row.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    row.Id.ToString().Contains(query) || names[row.Id].IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    matches.Add(row);
            }
            return result = matches.ToArray();
        }
    }

    internal static class Protocol
    {
        internal const string Version = "SST1";
        internal const int Barren = 825765986, Loss = 912668723;
        internal static readonly List<Entry> Catalog = Load();
        static List<Entry> Load()
        {
            var items = new List<Entry>();
            var seen = new HashSet<int>();
            using (var r = new StreamReader(typeof(Protocol).Assembly.GetManifestResourceStream("statuses.tsv"), Encoding.UTF8))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    var p = line.Split('\t');
                    int id = int.Parse(p[0]);
                    if (p.Length != 3 || !seen.Add(id)) throw new InvalidDataException("状态表格式错误");
                    items.Add(new Entry { Id = id, Name = p[1], Risk = p[2] });
                }
            }
            if (items.Count != 70) throw new InvalidDataException("状态清单不完整");
            return items;
        }
        internal static string Pipe(string root)
        {
            using (var sha = SHA256.Create())
                return "Sanctum.Status." + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(
                    Path.GetFullPath(root).TrimEnd('\\','/').ToUpperInvariant()))).Replace("-","").Substring(0,24);
        }
        internal static string SlotName(string raw)
        {
            string name = (raw ?? "").Trim();
            return string.Equals(name, "FileEmpty", StringComparison.OrdinalIgnoreCase) ? "" : name;
        }
        internal static string Enc(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? "")); }
        internal static string Dec(string s) { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
        internal static async Task Write(Stream pipe, string message, CancellationToken token)
        {
            byte[] data = Encoding.UTF8.GetBytes(message);
            if (data.Length > 524288) throw new InvalidDataException("消息过大");
            byte[] len = BitConverter.GetBytes(data.Length);
            await pipe.WriteAsync(len, 0, 4, token).ConfigureAwait(false);
            await pipe.WriteAsync(data, 0, data.Length, token).ConfigureAwait(false);
        }
        static async Task ReadAll(Stream s, byte[] buffer, CancellationToken token)
        {
            for (int pos = 0; pos < buffer.Length; )
            {
                int n = await s.ReadAsync(buffer, pos, buffer.Length-pos, token).ConfigureAwait(false);
                if (n == 0) throw new EndOfStreamException();
                pos += n;
            }
        }
        internal static async Task<string> Read(Stream pipe, int limit, CancellationToken token)
        {
            byte[] len = new byte[4];
            await ReadAll(pipe, len, token).ConfigureAwait(false);
            int size = BitConverter.ToInt32(len, 0);
            if (size < 1 || size > limit) throw new InvalidDataException("消息长度无效");
            byte[] data = new byte[size];
            await ReadAll(pipe, data, token).ConfigureAwait(false);
            return Encoding.UTF8.GetString(data);
        }
    }
}

namespace Sanctum.Status
{
    internal static class ArenaRules
    {
        internal const int PlayerId = -1;
        internal const int Capacity = 16;
        internal static bool Fits(int occupied, int count) => count > 0 && count <= Capacity - occupied;
        internal static float Offset(int index, int count) => (index - (count - 1) / 2f) * .82f;
    }
}
