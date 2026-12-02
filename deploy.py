#!/usr/bin/env python3
# 一键部署：编译 -> 打补丁 -> 装进游戏
import os
import sys
import shutil
import subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_GAME = r"D:\RocketFoundry-Windows-x86_64 (5)"
NUGET_DIR = os.path.join(os.path.dirname(HERE), ".nuget")


def build_env():
    env = os.environ.copy()
    env["MSBUILDDISABLENODEREUSE"] = "1"
    env["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"
    # 别往 C 盘塞包缓存
    if os.path.isdir(os.path.dirname(NUGET_DIR)):
        env["NUGET_PACKAGES"] = NUGET_DIR
    return env


def build(proj_dir, out_dir, label):
    print("[编译] " + label)
    cmd = ["dotnet", "build", "-c", "Release", "-p:UseSharedCompilation=false", "-o", out_dir]
    r = subprocess.run(cmd, cwd=proj_dir, env=build_env())
    if r.returncode != 0:
        print("  " + label + " 编译失败，上面的报错自己看一下")
        sys.exit(1)
    print("  完成 -> " + out_dir)


def check_locked(dll):
    # 能独占打开就说明游戏没在跑
    try:
        f = open(dll, "r+b")
        f.close()
        return False
    except OSError:
        return True


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("-")]
    flags = set(a.lower() for a in sys.argv[1:] if a.startswith("-"))
    game = args[0] if args else DEFAULT_GAME

    data = os.path.join(game, "data_RocketFoundry_windows_x86_64")
    dll = os.path.join(data, "RocketFoundry.dll")

    if not os.path.isfile(dll):
        print("找不到游戏程序集: " + dll)
        print('用法: python deploy.py "游戏目录" [--sample]')
        sys.exit(1)

    if check_locked(dll):
        print("游戏还开着，先关掉再跑")
        sys.exit(1)

    print("游戏目录: " + game)
    print()

    # 1. 编译补丁器和加载器
    build(os.path.join(HERE, "src", "RfPatcher"), os.path.join(HERE, "src", "RfPatcher", "out"), "RfPatcher")
    build(os.path.join(HERE, "src", "RfLoader.Core"), os.path.join(HERE, "build"), "RfLoader.Core")
    print()

    # 2. 调用安装脚本
    print("[安装] 打补丁 + 部署")
    r = subprocess.run([sys.executable, os.path.join(HERE, "install.py"), game], env=build_env())
    if r.returncode != 0:
        print("安装失败")
        sys.exit(1)
    print()

    # 3. 示例模组
    if "--sample" in flags:
        dest = os.path.join(game, "RfLoader", "Mods", "HelloMod")
        build(os.path.join(HERE, "samples", "HelloMod"), dest, "示例模组 HelloMod")
        print()

    print("=" * 48)
    print("搞定。启动游戏，然后看:")
    print("  " + os.path.join(game, "RfLoader", "logs", "loader.log"))
    print("模组放这里:")
    print("  " + os.path.join(game, "RfLoader", "Mods"))


if __name__ == "__main__":
    main()
