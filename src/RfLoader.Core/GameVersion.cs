using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

namespace RfLoader
{
    // 游戏版本号的获取和比较，模组用它判断自己能不能跑
    public static class GameVersion
    {
        static string _cached;
        static bool _tried;

        public static string Current
        {
            get
            {
                if (_tried) return _cached;
                _tried = true;
                _cached = ReadFromGodot();
                if (string.IsNullOrWhiteSpace(_cached)) _cached = ReadFromExe();
                return _cached;
            }
        }

        // Godot 里注册的 application/config/version 才是真版本
        static string ReadFromGodot()
        {
            try
            {
                var names = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetName().Name)
                    .Where(n => n != null && n.IndexOf("Godot", StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToArray();
                Loader.Log("[版本] Godot 程序集: " + string.Join(", ", names));

                var t = Type.GetType("Godot.ProjectSettings, GodotSharp");
                Loader.Log("[版本] ProjectSettings 类型: " + (t == null ? "没找到" : "找到了"));
                if (t == null) return null;

                var methods = t.GetMethods(BindingFlags.Public | BindingFlags.Static);
                var m = methods.FirstOrDefault(x => x.Name == "GetSetting");
                if (m == null) { Loader.Log("[版本] 没找到 GetSetting"); return null; }

                var ps = m.GetParameters();
                Loader.Log("[版本] GetSetting 参数: " + string.Join(", ", ps.Select(p => p.ParameterType.FullName)));

                // 第一个参数可能是 string，也可能是 Godot 的 StringName
                object key;
                if (ps[0].ParameterType == typeof(string)) key = "application/config/version";
                else key = Activator.CreateInstance(ps[0].ParameterType, new object[] { "application/config/version" });

                var args = new object[ps.Length];
                args[0] = key;
                for (int i = 1; i < ps.Length; i++) args[i] = Type.Missing;

                var v = m.Invoke(null, args);
                Loader.Log("[版本] application/config/version = " + (v == null ? "null" : v.ToString()));
                var s = v?.ToString();
                return string.IsNullOrWhiteSpace(s) ? null : s.Trim().Trim('"');
            }
            catch (Exception ex)
            {
                Loader.Log("[版本] 反射失败: " + ex.GetType().Name + " " + ex.Message);
                return null;
            }
        }

        // 兜底：读 exe 的文件版本
        static string ReadFromExe()
        {
            try
            {
                string exe = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
                var info = FileVersionInfo.GetVersionInfo(exe);
                var s = info.ProductVersion ?? info.FileVersion;
                return string.IsNullOrWhiteSpace(s) ? null : s;
            }
            catch
            {
                return null;
            }
        }

        // 按段比较，1.2 == 1.2.0，"0.8.10" > "0.8.9"
        public static int Compare(string a, string b)
        {
            var x = Split(a);
            var y = Split(b);
            int n = Math.Max(x.Length, y.Length);
            for (int i = 0; i < n; i++)
            {
                int va = i < x.Length ? x[i] : 0;
                int vb = i < y.Length ? y[i] : 0;
                if (va != vb) return va > vb ? 1 : -1;
            }
            return 0;
        }

        static int[] Split(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return new int[0];
            int cut = v.IndexOfAny(new[] { '-', '+', ' ' });
            if (cut >= 0) v = v.Substring(0, cut);
            var parts = v.Split('.');
            var list = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                int n = 0;
                foreach (var c in parts[i])
                    if (char.IsDigit(c)) n = n * 10 + (c - '0');
                    else break;
                list[i] = n;
            }
            return list;
        }

        // 模组声明的「最低游戏版本」够不够
        public static bool Meets(string current, string required)
        {
            if (string.IsNullOrWhiteSpace(required)) return true;
            if (string.IsNullOrWhiteSpace(current)) return true; // 读不到版本就放行，别把模组全拦死
            return Compare(current, required) >= 0;
        }
    }
}
