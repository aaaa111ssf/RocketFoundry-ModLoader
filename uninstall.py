#!/usr/bin/env python3
# RfLoader 卸载脚本：把游戏还原成原版
import os
import sys
import shutil

DEFAULT_GAME = r"D:\RocketFoundry-Windows-x86_64 (5)"


def main():
    game = sys.argv[1] if len(sys.argv) > 1 else DEFAULT_GAME
    data = os.path.join(game, "data_RocketFoundry_windows_x86_64")
    dll = os.path.join(data, "RocketFoundry.dll")
    deps = os.path.join(data, "RocketFoundry.deps.json")
    loader = os.path.join(data, "RfLoader.Core.dll")

    print("游戏目录:", game)

    for path in (dll, deps):
        bak = path + ".rfloader.bak"
        if os.path.exists(bak):
            shutil.copy2(bak, path)
            print("  已还原", os.path.basename(path))
        else:
            print("  没有备份，跳过", os.path.basename(path))

    if os.path.exists(loader):
        os.remove(loader)
        print("  已删除 RfLoader.Core.dll")

    print("\n游戏已还原。RfLoader 目录保留（里面是你的模组和日志），需要的话手动删。")


if __name__ == "__main__":
    main()
