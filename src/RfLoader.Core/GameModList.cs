using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace RfLoader
{
    // 把模组信息写进游戏自己的模组列表，让它在游戏模组管理器里能看见
    internal static class GameModList
    {
        // 游戏用户目录下的 mods 根目录，找不到就返回 null
        public static string FindModsRoot()
        {
            string[] roots =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Godot", "app_userdata"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "Roaming", "Godot", "app_userdata"),
            };

            foreach (var root in roots)
            {
                if (!Directory.Exists(root)) continue;
                // 游戏可能改过项目名，所以找带 mods 子目录的那个
                foreach (var dir in Directory.GetDirectories(root))
                {
                    if (Directory.Exists(Path.Combine(dir, "mods")))
                        return Path.Combine(dir, "mods");
                }
            }
            return null;
        }

        // 游戏 mod.json 的格式，照抄它自己的字段
        public static string BuildModJson(string id, string name, string version, string author, string description, int loadOrder)
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schemaVersion\": 4,\n");
            sb.Append("  \"id\": ").Append(Q(id)).Append(",\n");
            sb.Append("  \"name\": ").Append(Q(name)).Append(",\n");
            sb.Append("  \"version\": ").Append(Q(version)).Append(",\n");
            sb.Append("  \"author\": ").Append(Q(author)).Append(",\n");
            sb.Append("  \"description\": ").Append(Q(description)).Append(",\n");
            sb.Append("  \"loadOrder\": ").Append(loadOrder).Append("\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        // 手写转义，避免依赖游戏的 JSON 配置
        static string Q(string s)
        {
            if (s == null) s = "";
            var sb = new StringBuilder("\"");
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        // 目录名只留安全字符
        public static string SafeId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return "unknown";
            var sb = new StringBuilder();
            foreach (var c in id)
            {
                if (char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-') sb.Append(c);
                else sb.Append('_');
            }
            return sb.ToString();
        }

        // 游戏要求 id 是「作者.套件名」两段以上，缺就补上
        public static string NormalizeId(string id, string author)
        {
            id = SafeId(id ?? "mod");
            if (id.Contains(".")) return id;

            string prefix = SafeId(author ?? "");
            // 前缀只留 ASCII，中文作者名游戏不认，退回 rfloader
            var clean = new StringBuilder();
            foreach (var c in prefix)
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                    clean.Append(c);
            prefix = clean.Length > 0 ? clean.ToString().ToLowerInvariant() : "rfloader";
            return prefix + "." + id;
        }

        // 游戏只认 x.y.z，四段的 2.4.1.0 会让它判定成「没有版本目录」
        public static string NormalizeVersion(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return "1.0.0";

            // 去掉 -beta / +build 这类后缀
            int cut = v.IndexOfAny(new[] { '-', '+', ' ' });
            if (cut >= 0) v = v.Substring(0, cut);

            var nums = new List<string>();
            foreach (var p in v.Split('.'))
            {
                if (p.Length == 0) continue;
                foreach (var c in p) if (!char.IsDigit(c)) return "1.0.0";
                nums.Add(p.TrimStart('0').Length == 0 ? "0" : p.TrimStart('0'));
                if (nums.Count == 3) break;
            }
            if (nums.Count == 0) return "1.0.0";
            while (nums.Count < 3) nums.Add("0");
            return string.Join(".", nums);
        }

        // 给一个已加载的模组登记到游戏列表，已存在就不动（尊重用户改过的）
        public static bool Publish(string modsRoot, string id, string name, string version, string author, string description, int loadOrder, bool overwrite)
        {
            if (modsRoot == null) return false;
            id = NormalizeId(id, author);
            version = NormalizeVersion(version);

            string dir = Path.Combine(modsRoot, id, version);
            string file = Path.Combine(dir, "mod.json");
            if (File.Exists(file) && !overwrite) return false;

            Directory.CreateDirectory(dir);
            File.WriteAllText(file, BuildModJson(id, name, version, author, description, loadOrder), new UTF8Encoding(false));

            // active 文件告诉游戏当前用哪个版本
            string active = Path.Combine(modsRoot, id, "active");
            if (!File.Exists(active)) File.WriteAllText(active, version, new UTF8Encoding(false));
            return true;
        }

        // 没有继承 Mod 的裸 dll，从程序集特性里抠作者和版本
        public static void ReadAssemblyMeta(Assembly asm, out string name, out string version, out string author, out string description)
        {
            name = asm.GetName().Name;
            version = asm.GetName().Version != null ? asm.GetName().Version.ToString(3) : "1.0.0";
            author = "";
            description = "";

            try
            {
                foreach (var a in asm.GetCustomAttributesData())
                {
                    var t = a.AttributeType.Name;
                    string v = a.ConstructorArguments.Count > 0 ? (a.ConstructorArguments[0].Value as string) : null;
                    if (t == "AssemblyProductAttribute" && !string.IsNullOrEmpty(v)) name = v;
                    else if (t == "AssemblyCompanyAttribute") author = v;
                    else if (t == "AssemblyInformationalVersionAttribute" && !string.IsNullOrEmpty(v)) version = v;
                    else if (t == "AssemblyDescriptionAttribute") description = v;
                }
            }
            catch { }
        }
    }
}
