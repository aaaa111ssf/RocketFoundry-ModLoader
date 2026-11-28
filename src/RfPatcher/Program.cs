using System;
using System.IO;
using System.Linq;
using System.Text;
using dnlib.DotNet;
using dnlib.DotNet.Emit;

namespace RfPatcher
{
    internal static class Program
    {
        const string Marker = "RfLoaderInjected";

        static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("用法:");
                Console.WriteLine("  RfPatcher dump  <dll> <类型关键字> <输出文件>");
                Console.WriteLine("  RfPatcher patch <dll> <报告文件>");
                Console.WriteLine("  RfPatcher check <dll> <报告文件>");
                return 1;
            }

            string mode = args[0];
            string path = args[1];
            var mod = ModuleDefMD.Load(path);

            if (mode == "dump")
            {
                var sb = new StringBuilder();
                string kw = args.Length > 2 ? args[2] : "";
                string outFile = args.Length > 3 ? args[3] : Path.Combine(Path.GetTempPath(), "rf_dump.txt");
                sb.AppendLine("程序集: " + mod.Assembly.FullName);
                foreach (var t in mod.GetTypes())
                {
                    if (t.FullName.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    sb.AppendLine("TYPE " + t.FullName);
                    foreach (var m in t.Methods)
                        sb.AppendLine("   M " + m.Name + " | " + m.MethodSig + (m.HasBody ? "  [" + m.Body.Instructions.Count + " IL]" : "  [无方法体]"));
                }
                File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
                Console.WriteLine("已写出 " + outFile);
                return 0;
            }

            if (mode == "check")
            {
                string rep = args.Length > 2 ? args[2] : null;
                bool found = mod.GetTypes().Any(t => t.Name == Marker);
                string txt = found ? "已注入: 是" : "已注入: 否";
                if (rep != null) File.WriteAllText(rep, txt, Encoding.UTF8);
                Console.WriteLine(txt);
                return found ? 0 : 2;
            }

            if (mode == "patch")
            {
                string rep = args.Length > 2 ? args[2] : null;
                var log = new StringBuilder();

                // 已经打过就跳过，避免重复插桩
                if (mod.GetTypes().Any(t => t.Name == Marker))
                {
                    log.AppendLine("已注入过，跳过");
                    if (rep != null) File.WriteAllText(rep, log.ToString(), Encoding.UTF8);
                    Console.WriteLine(log.ToString());
                    return 0;
                }

                var bootstrap = mod.Find("RocketFoundry.Engine.Bootstrap", false);
                if (bootstrap == null) { Console.WriteLine("找不到 Bootstrap 类型"); return 2; }
                var ready = bootstrap.FindMethod("_Ready");
                if (ready == null || !ready.HasBody) { Console.WriteLine("找不到 _Ready"); return 2; }

                // 指向外部的加载器程序集
                var asmRef = new AssemblyRefUser(new AssemblyNameInfo("RfLoader.Core, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null"));
                var typeRef = new TypeRefUser(mod, "RfLoader", "Loader", asmRef);
                var methodRef = new MemberRefUser(mod, "Init", MethodSig.CreateStatic(mod.CorLibTypes.Void), typeRef);

                ready.Body.Instructions.Insert(0, Instruction.Create(OpCodes.Call, methodRef));
                ready.Body.UpdateInstructionOffsets();
                ready.Body.OptimizeMacros();

                // 放个标记类型，方便之后判断是否已打过补丁
                var marker = new TypeDefUser("RfLoader", Marker, mod.CorLibTypes.Object.TypeDefOrRef);
                marker.Attributes = TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit;
                mod.Types.Add(marker);

                log.AppendLine("注入点: " + ready.FullName);
                log.AppendLine("插入指令: call RfLoader.Loader::Init()");
                log.AppendLine("标记类型: RfLoader.RfLoaderInjected");

                // 不直接改原文件，先写到指定输出，确认没问题再手动替换
                string outPath = args.Length > 3 ? args[3] : path + ".patched";
                mod.Write(outPath);
                mod.Dispose();
                log.AppendLine("已输出: " + outPath);

                if (rep != null) File.WriteAllText(rep, log.ToString(), Encoding.UTF8);
                Console.WriteLine(log.ToString());
                return 0;
            }

            Console.WriteLine("未知模式 " + mode);
            return 1;
        }
    }
}
