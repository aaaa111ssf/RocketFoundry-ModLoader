using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RfLoader;

namespace {{NAMESPACE}}
{
    public class {{CLASS}} : Mod
    {
        public override string ModNameID { get { return "{{MODID}}"; } }
        public override string DisplayName { get { return "{{DISPLAY}}"; } }
        public override string Author { get { return "{{AUTHOR}}"; } }
        public override string MinimumGameVersionNecessary { get { return "{{GAMEVER}}"; } }
        public override string ModVersion { get { return "1.0.0"; } }
        public override string Description { get { return "在这里写一句话简介"; } }

        // 要依赖别的模组就取消注释，加载器会先加载它
        //public override Dictionary<string, string> Dependencies
        //{
        //    get { return new Dictionary<string, string> { { "别人的模组id", "1.0.0" } }; }
        //}

        static Harmony _harmony;

        // 第一阶段：别的模组还没起来，这里只适合打补丁、读配置
        public override void Early_Load()
        {
            _harmony = new Harmony("{{HARMONYID}}");

            // 例子：游戏每次读设置都会走到 AfterSettings
            //var m = AccessTools.Method("RocketFoundry.Engine.Bootstrap:get_Settings");
            //if (m != null)
            //{
            //    _harmony.Patch(m, postfix: new HarmonyMethod(
            //        typeof({{CLASS}}).GetMethod(nameof(AfterSettings), BindingFlags.Static | BindingFlags.NonPublic)));
            //    Log("补丁已挂");
            //}
            //else Log("没找到目标方法");

            Log("Early_Load 完成");
        }

        // 第二阶段：所有模组都就位了
        public override void Load()
        {
            Log("Load 完成，数据目录 " + DataPath);
            foreach (var other in Loader.GetLoadedMods())
                Log("同伴有: " + other.ModNameID);
        }

        public override void Unload()
        {
            try { _harmony?.UnpatchAll("{{HARMONYID}}"); } catch { }
        }

        //static void AfterSettings()
        //{
        //    Log("游戏读了设置");
        //}
    }
}
