using System;
using System.Reflection;
using HarmonyLib;
using RfLoader;

namespace HelloMod
{
    // 示例模组：写法和 SFS 一样，继承 Mod 重写几个东西就行
    public class HelloMod : Mod
    {
        public override string ModNameID { get { return "hello_mod"; } }
        public override string DisplayName { get { return "Hello Mod"; } }
        public override string Author { get { return "ugu"; } }
        public override string MinimumGameVersionNecessary { get { return "0.8"; } }
        public override string ModVersion { get { return "1.0.0"; } }
        public override string Description { get { return "示例模组，验证加载和 Harmony 补丁"; } }

        // 声明依赖：id → 最低版本。加载器会先加载被依赖的模组
        public override System.Collections.Generic.Dictionary<string, string> Dependencies
        {
            get
            {
                return new System.Collections.Generic.Dictionary<string, string>
                {
                    { "game_api_probe", "1.0.0" }
                };
            }
        }

        static Harmony _harmony;
        static int _hits;

        // 第一阶段：别的模组还没起来，适合打补丁
        public override void Early_Load()
        {
            Log("Early_Load 开始打补丁");
            _harmony = new Harmony("rf.hello_mod");
            var postfix = new HarmonyMethod(typeof(HelloMod).GetMethod(nameof(OnHit), BindingFlags.Static | BindingFlags.NonPublic));

            string[] targets =
            {
                "RocketFoundry.Engine.Bootstrap:get_Settings",
                "RocketFoundry.Engine.Bootstrap:get_SaveName",
            };

            int ok = 0;
            foreach (var name in targets)
            {
                try
                {
                    var m = AccessTools.Method(name);
                    if (m == null) { Log("找不到 " + name); continue; }
                    _harmony.Patch(m, postfix: postfix);
                    ok++;
                    Log("已挂 " + name);
                }
                catch (Exception ex) { Log("挂 " + name + " 失败: " + ex.Message); }
            }
            Log("补丁完成，成功 " + ok + " 处");
        }

        // 第二阶段：所有模组都就位了
        public override void Load()
        {
            Log("Load：数据目录 " + DataPath);
            var all = Loader.GetAllMods();
            Log("当前加载器里有 " + all.Length + " 个模组");
            foreach (var m in all) Log("  - " + m.ModNameID + " v" + m.ModVersion);
        }

        public override void Unload()
        {
            try { _harmony?.UnpatchAll("rf.hello_mod"); } catch { }
        }

        static void OnHit(MethodBase __originalMethod)
        {
            _hits++;
            if (_hits == 1 || _hits % 200 == 0)
                Loader.Log("[HelloMod] 命中 " + __originalMethod.Name + "，累计 " + _hits + " 次");
        }
    }
}
