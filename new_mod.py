#!/usr/bin/env python3
# 一键生成模组项目骨架，生成完直接 dotnet build 就能用
import os
import re
import sys
import shutil

HERE = os.path.dirname(os.path.abspath(__file__))
TEMPLATE = os.path.join(HERE, "template")
DEFAULT_GAME = r"D:\RocketFoundry-Windows-x86_64 (5)"


def find_game():
    env = os.environ.get("RF_GAME_DIR")
    if env and os.path.isdir(os.path.join(env, "data_RocketFoundry_windows_x86_64")):
        return env
    if os.path.isdir(os.path.join(DEFAULT_GAME, "data_RocketFoundry_windows_x86_64")):
        return DEFAULT_GAME
    return None


def ascii_only(s, fallback):
    s = re.sub(r"[^A-Za-z0-9_]", "", s or "")
    return s or fallback


def main():
    if len(sys.argv) < 2:
        print("用法: python new_mod.py <模组名> [作者] [输出目录]")
        print('例如: python new_mod.py BetterCamera ugu')
        sys.exit(1)

    name = sys.argv[1]
    author = sys.argv[2] if len(sys.argv) > 2 else "ugu"
    out_root = sys.argv[3] if len(sys.argv) > 3 else os.getcwd()

    game = find_game()
    if not game:
        print("找不到游戏目录，请设置环境变量 RF_GAME_DIR 指向 RocketFoundry 所在文件夹")
        sys.exit(1)

    data_dir = os.path.join(game, "data_RocketFoundry_windows_x86_64")
    harmony = os.path.join(game, "RfLoader", "libs", "0Harmony.dll")
    core = os.path.join(data_dir, "RfLoader.Core.dll")
    for p in (core, harmony):
        if not os.path.isfile(p):
            print("缺少文件:", p)
            print("先跑一遍 install.py 装好加载器")
            sys.exit(1)

    # 类名保持原名，命名空间和 id 做安全处理
    class_name = re.sub(r"[^A-Za-z0-9_]", "", name) or "MyMod"
    ns = class_name
    author_key = ascii_only(author, "rfloader").lower()
    mod_id = author_key + "." + re.sub(r"[^A-Za-z0-9_\-]", "", name).lower()

    dest = os.path.join(out_root, class_name)
    if os.path.isdir(dest):
        print("目录已存在:", dest)
        sys.exit(1)
    os.makedirs(dest)

    # 最低游戏版本先写 0.8，实际游戏是 0.8.9，够用
    game_ver = "0.8"

    subs = {
        "{{NAMESPACE}}": ns,
        "{{CLASS}}": class_name,
        "{{ASSEMBLY}}": class_name,
        "{{MODID}}": mod_id,
        "{{DISPLAY}}": name,
        "{{AUTHOR}}": author,
        "{{HARMONYID}}": "rf." + mod_id,
        "{{GAMEVER}}": game_ver,
        "{{GAMEDATA}}": data_dir,
        "{{HARMONY}}": harmony,
    }

    def render(src, dst):
        text = open(src, encoding="utf-8").read()
        for k, v in subs.items():
            text = text.replace(k, v)
        open(dst, "w", encoding="utf-8", newline="\n").write(text)

    render(os.path.join(TEMPLATE, "ModTemplate.csproj"), os.path.join(dest, class_name + ".csproj"))
    render(os.path.join(TEMPLATE, "Mod.cs.tpl"), os.path.join(dest, "Mod.cs"))

    print("已生成模组项目:", dest)
    print("  模组 id :", mod_id)
    print("  类名    :", class_name)
    print()
    print("下一步:")
    print('  1. 改 "%s"' % os.path.join(dest, "Mod.cs"))
    print("  2. 编译并装进游戏:")
    print('     cd "%s" && dotnet build -c Release -o "%s"'
          % (dest, os.path.join(game, "RfLoader", "Mods", class_name)))
    print("  3. 启动游戏，看 RfLoader\\logs\\loader.log")


if __name__ == "__main__":
    main()
