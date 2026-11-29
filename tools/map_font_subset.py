"""第 08-77 章：重做地圖襯線字（Noto Serif CJK TC Bold）的子集：保留現有子集的字，再加上程式裡會寫在地圖上的固定用字。

用法：python3 tools/map_font_subset.py /path/to/NotoSerifCJK-Bold.ttc
（TTC 第 3 個字型是 TC；OFL 授權，見 godot/assets/fonts/OFL.txt。）
"""
from __future__ import annotations

import subprocess
import sys
from pathlib import Path

from fontTools.ttLib import TTFont

FONT = Path("godot/assets/fonts/map_serif_bold.otf")

# 地圖上固定會寫的字（勢力等級、家系、教派、地下城、戰鬥、聖地…）。
EXTRA = "家系教派巢穴洞窟迷宮之戰野圍城鎮村營都王國聖地爭奪信仰祖靈怪物級獸潮將至第週年攻守方勝敗不分負兵力死傷行軍中還要座已陷佔領議和白和平征服叛亂遠征討伐0123456789·（）：、＋－%"


def main(argv: list[str]) -> int:
    if len(argv) != 2:
        print(__doc__)
        return 2
    keep = {chr(c) for c in TTFont(FONT).getBestCmap()} | set(EXTRA)
    text = "".join(sorted(keep))
    out = FONT.with_suffix(".new.otf")
    subprocess.run(["pyftsubset", argv[1], "--font-number=3", f"--text={text}", f"--output-file={out}",
                    "--no-hinting"], check=True)
    out.replace(FONT)
    print(f"子集 {len(keep)} 字 → {FONT}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
