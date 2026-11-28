using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;

namespace RfLoader
{
    public static class Loader
    {
        public const string Version = "0.3.0";

        static readonly List<Mod> Found = new List<Mod>();
        static readonly List<Mod> Rejected = new List<Mod>();
        static List<Mod> _order = new List<Mod>();
        static readonly List<IMod> LegacyMods = new List<IMod>();
        static readonly List<BareDll> BareDlls = new List<BareDll>();
        static readonly List<string> ProbeDirs = new List<string>();
        static readonly List<string> ModDirs = new List<string>();
        static AssemblyLoadContext _alc;
        static string _root;
        static string _logPath;

        public static string Root { get { return _root; } }

        // 给模组查别人用的，和 SFS 的 Loader.GetAllMods 对应
        public static Mod[] GetAllMods() { return Found.ToArray(); }
        public static Mod[] GetLoadedMods() { return Found.Where(m => m.IsLoaded).ToArray(); }
        public static Mod GetMod(string modNameId)
        {
            return Found.FirstOrDefault(m => string.Equals(m.ModNameID, modNameId, StringComparison.OrdinalIgnoreCase));
        }

        // 游戏启动时被调用，这里绝对不能抛异常，否则游戏直接崩
        public static void Init()
        {
            try
            {
                // 游戏默认关了 JSON 反射序列化，Harmony 内部要用，这里单独打开
                AppContext.SetSwitch("System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault", true);

                string exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
                _root = Path.Combine(exeDir, "RfLoader");
                Directory.CreateDirectory(_root);
                Directory.CreateDirectory(Path.Combine(_root, "Mods"));
                Directory.CreateDirectory(Path.Combine(_root, "logs"));
                _logPath = Path.Combine(_root, "logs", "loader.log");

                Log("==================================================");
                Log("RfLoader 启动，版本 " + Version);
                Log("游戏目录: " + exeDir);
                Log("运行时: " + Environment.Version);

                ProbeDirs.Add(_root);
                ProbeDirs.Add(Path.Combine(_root, "libs"));

                // 模组必须和加载器待在同一个程序集上下文里，否则接口类型对不上
                _alc = AssemblyLoadContext.GetLoadContext(typeof(Loader).Assembly) ?? AssemblyLoadContext.Default;
                _alc.Resolving += OnResolve;

                // 正常退出时给模组一个收尾的机会（强杀进程时不会触发）
                try { AppDomain.CurrentDomain.ProcessExit += (s, e) => Shutdown(); } catch { }

                PreloadSharedLibs();
                DiscoverMods();
                ValidateAll();
                EarlyLoadAll();
                LoadAll();
                PublishAll();

                Log("加载结束：共 " + Found.Count + " 个，成功 " + GetLoadedMods().Length + " 个，版本不符 " + Rejected.Count + " 个，旧接口 " + LegacyMods.Count + " 个");
                Log("==================================================");
            }
            catch (Exception ex)
            {
                Log("初始化失败: " + ex);
            }
        }

        static void PreloadSharedLibs()
        {
            foreach (var dir in new[] { _root, Path.Combine(_root, "libs") })
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var dll in Directory.GetFiles(dir, "*.dll"))
                {
                    try
                    {
                        var name = AssemblyName.GetAssemblyName(dll);
                        if (AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == name.Name)) continue;
                        _alc.LoadFromAssemblyPath(Path.GetFullPath(dll));
                        Log("预加载公共库: " + Path.GetFileName(dll));
                    }
                    catch (Exception ex) { Log("预加载失败 " + Path.GetFileName(dll) + ": " + ex.Message); }
                }
            }
        }

        // 模组的依赖找不到时，去模组目录和 libs 目录翻
        static Assembly OnResolve(AssemblyLoadContext ctx, AssemblyName name)
        {
            foreach (var dir in ProbeDirs.Concat(ModDirs))
            {
                var candidate = Path.Combine(dir, name.Name + ".dll");
                if (File.Exists(candidate))
                {
                    Log("依赖解析: " + name.Name + " -> " + candidate);
                    return ctx.LoadFromAssemblyPath(candidate);
                }
            }
            return null;
        }

        // 跟 SFS 一样：散装丢进来的 dll，自动建同名文件夹收进去
        static void NormalizeLooseDlls(string modsDir)
        {
            string[] loose;
            try { loose = Directory.GetFiles(modsDir, "*.dll", SearchOption.TopDirectoryOnly); }
            catch { return; }
            if (loose.Length == 0) return;

            Log("发现散装 dll " + loose.Length + " 个，开始归档");
            foreach (var dll in loose)
            {
                string baseName = Path.GetFileNameWithoutExtension(dll);
                string targetDir = Path.Combine(modsDir, baseName);
                try
                {
                    Directory.CreateDirectory(targetDir);
                    File.Move(dll, Path.Combine(targetDir, Path.GetFileName(dll)), true);
                    Log("  " + Path.GetFileName(dll) + " -> " + baseName + "\\");

                    // 顺手把同名的配置和符号文件也搬过去
                    foreach (var ext in new[] { ".json", ".txt", ".pdb", ".xml" })
                    {
                        string side = Path.Combine(modsDir, baseName + ext);
                        if (File.Exists(side))
                        {
                            File.Move(side, Path.Combine(targetDir, Path.GetFileName(side)), true);
                            Log("  " + baseName + ext + " 一起搬走");
                        }
                    }
                }
                catch (Exception ex) { Log("  归档 " + Path.GetFileName(dll) + " 失败: " + ex.Message); }
            }
        }

        static void DiscoverMods()
        {
            string modsDir = Path.Combine(_root, "Mods");
            NormalizeLooseDlls(modsDir);

            var dirs = Directory.GetDirectories(modsDir);
            Log("发现模组目录 " + dirs.Length + " 个");

            foreach (var dir in dirs)
            {
                string dirName = Path.GetFileName(dir);
                ModDirs.Add(dir);

                // 想临时关掉一个模组，就在它文件夹里放个 disabled.txt
                if (File.Exists(Path.Combine(dir, "disabled.txt")) || File.Exists(Path.Combine(dir, ".disabled")))
                {
                    Log("[" + dirName + "] 已禁用，跳过");
                    continue;
                }

                try
                {
                    var dlls = Directory.GetFiles(dir, "*.dll", SearchOption.AllDirectories);
                    if (dlls.Length == 0) { Log("[" + dirName + "] 没有 dll，跳过"); continue; }
                    foreach (var dll in dlls)
                    {
                        try { Instantiate(dll, dir); }
                        catch (Exception ex) { Log("[" + dirName + "] 加载 " + Path.GetFileName(dll) + " 失败: " + ex.GetType().Name + " " + ex.Message); }
                    }
                }
                catch (Exception ex) { Log("[" + dirName + "] 扫描失败: " + ex.Message); }
            }
        }

        // 把 dll 里的 Mod 子类或 IMod 实现都实例化出来，先不调生命周期
        static void Instantiate(string dllPath, string modDir)
        {
            string fileName = Path.GetFileName(dllPath);
            var asm = _alc.LoadFromAssemblyPath(Path.GetFullPath(dllPath));

            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(t => t != null).ToArray();
                foreach (var le in ex.LoaderExceptions.Take(3)) Log("[" + fileName + "] 类型加载异常: " + le?.Message);
            }

            int discovered = 0;
            foreach (var t in types)
            {
                if (t.IsAbstract || t.IsInterface) continue;

                if (typeof(Mod).IsAssignableFrom(t))
                {
                    try
                    {
                        var mod = (Mod)Activator.CreateInstance(t);
                        mod.ModFolder = modDir;
                        mod.SourceAssembly = asm;
                        Found.Add(mod);
                        discovered++;
                        Log("[" + fileName + "] 发现模组 " + mod.ModNameID + " (" + mod.DisplayName + ") v" + mod.ModVersion + " by " + mod.Author);
                    }
                    catch (Exception ex) { Log("[" + fileName + "] 实例化 " + t.FullName + " 失败: " + ex.Message); }
                }
                else if (typeof(IMod).IsAssignableFrom(t))
                {
                    try
                    {
                        var mod = (IMod)Activator.CreateInstance(t);
                        LegacyMods.Add(mod);
                        discovered++;
                        Log("[" + fileName + "] 发现旧接口模组 " + mod.Name);
                    }
                    catch (Exception ex) { Log("[" + fileName + "] 实例化 " + t.FullName + " 失败: " + ex.Message); }
                }
            }

            // 一个模组类都没有，就当成别人的裸 dll，读程序集信息登记一下
            if (discovered == 0)
            {
                string name, version, author, description;
                GameModList.ReadAssemblyMeta(asm, out name, out version, out author, out description);
                string id = Path.GetFileNameWithoutExtension(dllPath);
                BareDlls.Add(new BareDll { Id = id, Name = name, Version = version, Author = author, Description = description });
                Log("[" + fileName + "] 没有模组类，按裸 dll 记录: " + name + " v" + version + " by " + author);
            }
        }

        // 校验：游戏版本够不够，依赖齐不齐（照 SFS 的 VerifyVersion / LoadDependencies）
        static void ValidateAll()
        {
            string gameVer = GameVersion.Current;
            Log("游戏版本: " + (string.IsNullOrWhiteSpace(gameVer) ? "读不到，跳过版本校验" : gameVer));

            foreach (var mod in Found)
            {
                if (!GameVersion.Meets(gameVer, mod.MinimumGameVersionNecessary))
                {
                    Rejected.Add(mod);
                    Log("[" + mod.ModNameID + "] 需要游戏 " + mod.MinimumGameVersionNecessary + "，当前 " + gameVer + "，不加载");
                }
            }

            // 依赖检查
            var byId = new Dictionary<string, Mod>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in Found) byId[m.ModNameID] = m;

            foreach (var mod in Found.ToArray())
            {
                if (Rejected.Contains(mod)) continue;
                Dictionary<string, string> deps;
                try { deps = mod.Dependencies; }
                catch { continue; }
                if (deps == null || deps.Count == 0) continue;

                foreach (var kv in deps)
                {
                    Mod dep;
                    if (!byId.TryGetValue(kv.Key, out dep))
                    {
                        Log("[" + mod.ModNameID + "] 缺少依赖 " + kv.Key + "，不加载");
                        Rejected.Add(mod);
                        break;
                    }
                    if (!string.IsNullOrWhiteSpace(kv.Value) && !GameVersion.Meets(dep.ModVersion, kv.Value))
                    {
                        Log("[" + mod.ModNameID + "] 依赖 " + kv.Key + " 需要 " + kv.Value + " 以上，实际 " + dep.ModVersion + "，不加载");
                        Rejected.Add(mod);
                        break;
                    }
                }
            }

            _order = SortByDependencies(Found.Where(m => !Rejected.Contains(m)).ToList(), byId);
            Log("加载顺序: " + string.Join(" -> ", _order.Select(m => m.ModNameID)));
        }

        // 依赖的先加载，有环就按原顺序兜底
        static List<Mod> SortByDependencies(List<Mod> mods, Dictionary<string, Mod> byId)
        {
            var result = new List<Mod>();
            var state = new Dictionary<Mod, int>(); // 1=正在走 2=已排好

            foreach (var mod in mods) Visit(mod);

            void Visit(Mod mod)
            {
                int s;
                if (state.TryGetValue(mod, out s))
                {
                    if (s == 1) Log("[" + mod.ModNameID + "] 出现循环依赖，按当前顺序处理");
                    return;
                }
                state[mod] = 1;

                Dictionary<string, string> deps = null;
                try { deps = mod.Dependencies; } catch { }
                if (deps != null)
                {
                    foreach (var key in deps.Keys)
                    {
                        Mod dep;
                        if (byId.TryGetValue(key, out dep) && dep != mod && !Rejected.Contains(dep)) Visit(dep);
                    }
                }

                state[mod] = 2;
                if (!result.Contains(mod)) result.Add(mod);
            }

            // 排在后面的模组如果没被依赖链带上，补到末尾
            foreach (var mod in mods) if (!result.Contains(mod)) result.Add(mod);
            return result;
        }

        // 第一阶段：所有模组先打补丁、读配置
        static void EarlyLoadAll()
        {
            foreach (var mod in _order)
            {
                try { mod.Early_Load(); }
                catch (Exception ex) { Log("[" + mod.ModNameID + "] Early_Load 出错: " + ex.Message); }
            }
        }

        // 第二阶段：正式加载
        static void LoadAll()
        {
            foreach (var mod in _order)
            {
                try
                {
                    mod.Load();
                    mod.IsLoaded = true;
                    Log("[" + mod.ModNameID + "] 已加载");
                }
                catch (Exception ex) { Log("[" + mod.ModNameID + "] Load 出错: " + ex); }
            }

            foreach (var mod in LegacyMods)
            {
                try
                {
                    mod.OnLoad(new ModContext
                    {
                        ModDirectory = _root,
                        GameDirectory = Path.GetDirectoryName(Environment.ProcessPath),
                        LoaderVersion = Version
                    });
                    Log("[旧接口] " + mod.Name + " 已加载");
                }
                catch (Exception ex) { Log("[旧接口] " + mod.Name + " 出错: " + ex); }
            }
        }

        // 把模组的名字/作者/版本写进游戏自己的模组列表，让游戏模组管理器能看见
        static void PublishAll()
        {
            string modsRoot = GameModList.FindModsRoot();
            if (modsRoot == null) { Log("找不到游戏模组目录，跳过登记到游戏列表"); return; }

            int added = 0;
            foreach (var mod in Found)
            {
                try
                {
                    // 模组没写作者时，从 dll 的程序集信息里捞一个
                    string author = mod.Author;
                    if (string.IsNullOrWhiteSpace(author) && mod.SourceAssembly != null)
                    {
                        string an, av, aa, ad;
                        GameModList.ReadAssemblyMeta(mod.SourceAssembly, out an, out av, out aa, out ad);
                        author = aa;
                    }

                    if (GameModList.Publish(modsRoot, mod.ModNameID, mod.DisplayName, mod.ModVersion,
                                            author, mod.Description, 200, false))
                    {
                        added++;
                        Log("[" + mod.ModNameID + "] 已登记到游戏模组列表");
                    }
                }
                catch (Exception ex) { Log("[" + mod.ModNameID + "] 登记失败: " + ex.Message); }
            }

            // 没有实现接口的裸 dll 也登记一条，标成未适配，方便玩家看到
            foreach (var bare in BareDlls)
            {
                try
                {
                    if (GameModList.Publish(modsRoot, bare.Id, "[DLL] " + bare.Name, bare.Version, bare.Author,
                                            string.IsNullOrEmpty(bare.Description) ? "RfLoader 未适配的 DLL 模组" : bare.Description,
                                            210, false))
                    {
                        added++;
                        Log("[" + bare.Id + "] 已登记到游戏模组列表（未适配）");
                    }
                }
                catch (Exception ex) { Log("[" + bare.Id + "] 登记失败: " + ex.Message); }
            }

            if (added > 0) Log("本次新增 " + added + " 条，游戏下次启动就能在模组管理器里看到");
            Log("游戏模组目录: " + modsRoot);
        }

        // 游戏退出时调，给模组收尾的机会
        public static void Shutdown()
        {
            foreach (var mod in Found.Where(m => m.IsLoaded))
            {
                try { mod.Unload(); mod.IsLoaded = false; }
                catch (Exception ex) { Log("[" + mod.ModNameID + "] Unload 出错: " + ex.Message); }
            }
            foreach (var mod in LegacyMods)
            {
                try { mod.OnUnload(); } catch { }
            }
        }

        // 写日志，出问题也不该影响游戏
        public static void Log(string msg)
        {
            try
            {
                if (_logPath == null) return;
                File.AppendAllText(_logPath, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + msg + "\r\n", Encoding.UTF8);
            }
            catch { }
        }
    }

    // 没有继承 Mod 的 dll，只用来记录信息
    internal class BareDll
    {
        public string Id;
        public string Name;
        public string Version;
        public string Author;
        public string Description;
    }
}
