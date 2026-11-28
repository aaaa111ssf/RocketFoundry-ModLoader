using System;
using System.Collections.Generic;
using System.IO;

namespace RfLoader
{
    // 模组基类，写法和 SFS 一样：继承它，重写几个属性和方法
    public abstract class Mod
    {
        // 加载器填进来的模组目录，模组自己不用管
        public string ModFolder { get; internal set; }

        // 下面几个每个模组都必须写
        public abstract string ModNameID { get; }
        public abstract string DisplayName { get; }
        public abstract string Author { get; }
        public abstract string MinimumGameVersionNecessary { get; }
        public abstract string ModVersion { get; }
        public abstract string Description { get; }

        // 下面几个可选
        public virtual string IconLink { get { return ""; } }
        public virtual Dictionary<string, string> Dependencies { get { return new Dictionary<string, string>(); } }

        public bool IsLoaded { get; internal set; }

        // 加载器填进来的来源程序集，读 DLL 元数据时用
        internal System.Reflection.Assembly SourceAssembly { get; set; }

        // 早加载：别的模组还没起来，这里只适合打补丁、读配置
        public virtual void Early_Load() { }
        // 正式加载：所有模组都就位了，这里可以建对象、挂 UI
        public virtual void Load() { }
        // 卸载：退出前会调
        public virtual void Unload() { }

        // 模组自己的数据目录，存在模组文件夹下的 data 里
        public string DataPath { get { return Path.Combine(ModFolder ?? "", "data"); } }

        // 写日志的快捷方式，会带上模组名
        public void Log(string msg) { Loader.Log("[" + ModNameID + "] " + msg); }
    }

    // 上一版接口，保留兼容，新模组建议继承 Mod
    public interface IMod
    {
        string Name { get; }
        string Version { get; }
        void OnLoad(ModContext ctx);
        void OnUnload();
    }

    // 传给 IMod 模组的上下文
    public class ModContext
    {
        public string ModDirectory { get; set; }
        public string GameDirectory { get; set; }
        public string LoaderVersion { get; set; }
    }
}
