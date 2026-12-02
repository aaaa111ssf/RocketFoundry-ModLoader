#!/usr/bin/env python3
# RfLoader 安装脚本：给 RF 打补丁、放加载器、改依赖清单
import os
import sys
import json
import shutil
import subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
BUILD = os.path.join(HERE, "build")
PATCHER = os.path.join(HERE, "src", "RfPatcher", "out", "RfPatcher.exe")
LOADER_DLL = os.path.join(BUILD, "RfLoader.Core.dll")
HARMONY_DLL = os.path.join(HERE, "third_party", "lib", "0Harmony.dll")
LOADER_VERSION = "0.1.0"

DEFAULT_GAME = r"D:\RocketFoundry-Windows-x86_64 (5)"


def find_game_dir():
    if len(sys.argv) > 1:
        return sys.argv[1]
    if os.path.isdir(os.path.join(DEFAULT_GAME, "data_RocketFoundry_windows_x86_64")):
        return DEFAULT_GAME
    print("请把游戏目录作为参数传入，例如：")
    print(r'  python install.py "D:\RocketFoundry-Windows-x86_64 (5)"')
    sys.exit(1)


def backup(path):
    bak = path + ".rfloader.bak"
    if not os.path.exists(bak):
        shutil.copy2(path, bak)
        print("  备份 ->", os.path.basename(bak))
    return bak


def install_deps_json(deps_path):
    with open(deps_path, encoding="utf-8") as f:
        d = json.load(f)
    key = None
    for k in d.get("targets", {}):
        if k.startswith(".NETCoreApp") and len(d["targets"][k]) > 0:
            key = k
            break
    if key is None:
        print("  !! 依赖清单结构不认识，跳过")
        return False
    d["targets"][key]["RfLoader.Core/" + LOADER_VERSION] = {"runtime": {"RfLoader.Core.dll": {}}}
    d["libraries"]["RfLoader.Core/" + LOADER_VERSION] = {"type": "project", "serviceable": False, "sha512": ""}
    with open(deps_path, "w", encoding="utf-8") as f:
        json.dump(d, f, ensure_ascii=False, indent=2)
    print("  依赖清单已登记 RfLoader.Core")
    return True


def main():
    game = find_game_dir()
    data = os.path.join(game, "data_RocketFoundry_windows_x86_64")
    dll = os.path.join(data, "RocketFoundry.dll")
    deps = os.path.join(data, "RocketFoundry.deps.json")
    root = os.path.join(game, "RfLoader")

    if not os.path.isfile(dll):
        print("找不到游戏程序集:", dll)
        sys.exit(1)

    print("游戏目录:", game)

    # 1. 打补丁
    report = os.path.join(BUILD, "_patch_report.txt")
    patched = os.path.join(BUILD, "RocketFoundry.patched.dll")
    print("[1/4] 生成补丁副本...")
    # 先清掉上次留下的，不然会被误判成这次生成的
    if os.path.exists(patched):
        os.remove(patched)
    r = subprocess.run([PATCHER, "patch", dll, report, patched], capture_output=True, text=True)
    if os.path.exists(patched):
        # 2. 备份并替换
        print("[2/4] 替换游戏程序集...")
        backup(dll)
        shutil.copy2(patched, dll)
        os.remove(patched)
    else:
        # 没产出补丁文件，多半是已经打过了
        c = subprocess.run([PATCHER, "check", dll], capture_output=True, text=True)
        if c.returncode == 0:
            print("[2/4] 游戏程序集已经打过补丁，跳过")
        else:
            print("  补丁失败:", r.stdout, r.stderr)
            sys.exit(1)

    # 3. 放加载器和依赖
    print("[3/4] 部署加载器...")
    shutil.copy2(LOADER_DLL, data)
    os.makedirs(os.path.join(root, "libs"), exist_ok=True)
    os.makedirs(os.path.join(root, "Mods"), exist_ok=True)
    os.makedirs(os.path.join(root, "logs"), exist_ok=True)
    if os.path.exists(HARMONY_DLL):
        shutil.copy2(HARMONY_DLL, os.path.join(root, "libs", "0Harmony.dll"))
        print("  Harmony 已放入 libs")

    # 4. 依赖清单
    print("[4/4] 登记依赖...")
    backup(deps)
    install_deps_json(deps)

    print("\n安装完成。模组放这里:", os.path.join(root, "Mods"))
    print("日志在这里:", os.path.join(root, "logs", "loader.log"))


if __name__ == "__main__":
    main()
