#!/usr/bin/env python3
"""特质图标后处理：抠好的透明 PNG -> 正方形裁切 -> 量化 -> 64x64。

用法：
  python Tools/scripts/pack-trait-icons.py                    # 读 docs/art/raw，写 GameResources/ui/Icons/actor_traits
  python Tools/scripts/pack-trait-icons.py --size 32          # 原版尺寸
  python Tools/scripts/pack-trait-icons.py --in a.png --out b.png   # 单个文件
  python Tools/scripts/pack-trait-icons.py --filter nearest   # 源图本身就是像素画时
"""
import argparse
import os
import sys

import numpy as np
from PIL import Image

DEFAULT_IN = os.path.join("docs", "art", "raw")
DEFAULT_OUT = os.path.join("GameResources", "ui", "Icons", "actor_traits")

# 纯数字文件名（1.png..19.png）按 docs/art/trait-icons-prompts.md 的编号顺序改名。
# 加特质时在这里追加，编号与文档一致。
ORDER = [
    "iconSovereign", "iconHeir", "iconClanHead", "iconGovernor",
    "iconProdigy", "iconSaint", "iconPhoenix", "iconSunFace",
    "iconFierce", "iconSuspicious", "iconFilial", "iconThrifty",
    "iconRebel", "iconStrategist", "iconTierHumble", "iconTierNoted",
    "iconTierMinister", "iconTierRoyal", "iconFruitful",
    "iconConsort", "iconConsortQueen",  # 20 命妇 / 21 国夫人
]

# 20/21 的原图是 2048 的高密度像素画（原生格约 5px），边上带抗锯齿灰边；
# 直接 BOX 缩到 64 会把链条、羽片糊成中间调，量化后还会出十几色灰阶。
# 这两张改走「预乘 alpha 缩放 + 固定调色板」，其余 19 张仍用逐图 median-cut，
# 保证重跑时旧图逐字节不变。色值即提示词里的风格锚点（另加暗红与深褐两级）。
EXACT_PALETTE = {
    "iconConsort": [
        (33, 29, 23), (122, 31, 20), (184, 61, 46), (176, 138, 62),
        (232, 200, 122), (245, 237, 214), (94, 122, 102), (60, 48, 38),
    ],
    "iconConsortQueen": [
        (33, 29, 23), (122, 31, 20), (184, 61, 46), (176, 138, 62),
        (232, 200, 122), (245, 237, 214), (94, 122, 102), (60, 48, 38),
    ],
}


def target_name(name):
    stem, ext = os.path.splitext(name)
    if stem.isdigit():
        n = int(stem)
        if 1 <= n <= len(ORDER):
            return ORDER[n - 1] + ext.lower()
    return name


def trim(im, thr=8):
    """按 alpha 裁掉四周空白。"""
    mask = im.getchannel("A").point(lambda v: 255 if v > thr else 0)
    box = mask.getbbox()
    return im.crop(box) if box else None


def square(im, margin=0.06):
    """居中放进正方形画布，留一点边。"""
    w, h = im.size
    side = int(max(w, h) * (1.0 + 2.0 * margin))
    canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    canvas.paste(im, ((side - w) // 2, (side - h) // 2), im)
    return canvas


def premul_resize(im, size):
    """按 alpha 预乘后再缩：透明区的杂色（灰边、底色残影）不会混进边缘。"""
    a = np.asarray(im).astype(np.float32) / 255.0
    rgb, al = a[..., :3], a[..., 3]
    pre = rgb * al[..., None]
    pre8 = Image.fromarray(np.clip(pre * 255 + 0.5, 0, 255).astype(np.uint8))
    al8 = Image.fromarray(np.clip(al * 255 + 0.5, 0, 255).astype(np.uint8))
    sp = np.asarray(pre8.resize((size, size), Image.BOX)).astype(np.float32) / 255.0
    sa = np.asarray(al8.resize((size, size), Image.BOX)).astype(np.float32) / 255.0
    out = np.zeros((size, size, 3), np.float32)
    nz = sa > 1e-4
    out[nz] = sp[nz] / sa[nz][:, None]
    rgba = np.dstack([np.clip(out, 0, 1), sa[..., None]])
    return Image.fromarray((rgba * 255 + 0.5).astype(np.uint8), "RGBA")


def palette_map(im, palette, alpha_thr=128):
    """映射到固定调色板并压成硬边：只留 0/255 两级 alpha。"""
    alpha = im.getchannel("A").point(lambda v: 255 if v >= alpha_thr else 0)
    arr = np.asarray(im.convert("RGB")).astype(np.int32)
    pal = np.array(palette, np.int32)
    dist = ((arr[:, :, None, :] - pal[None, None, :, :]) ** 2).sum(-1)
    rgb = pal[dist.argmin(-1)].astype(np.uint8)
    out = Image.fromarray(rgb, "RGB").convert("RGBA")
    out.putalpha(alpha)
    return out


def pack(path, out_path, size=64, colors=8, flt="box", margin=0.06):
    im = Image.open(path).convert("RGBA")
    src = im.size
    im = trim(im)
    if im is None:
        return None, "整张透明，跳过"
    im = square(im, margin)

    name = os.path.splitext(os.path.basename(out_path))[0]
    if name in EXACT_PALETTE:
        # 先放大到 2 倍缩，再 NEAREST 降到目标尺寸：保住像素块，不糊链条。
        big = premul_resize(im, size * 2)
        out = palette_map(big.resize((size, size), Image.NEAREST), EXACT_PALETTE[name])
    else:
        resample = Image.NEAREST if flt == "nearest" else Image.BOX
        small = im.resize((size, size), resample)
        alpha = small.getchannel("A").point(lambda v: 255 if v >= 128 else 0)
        rgb = small.convert("RGB").quantize(colors=colors, method=Image.MEDIANCUT).convert("RGB")
        out = rgb.convert("RGBA")
        out.putalpha(alpha)
    os.makedirs(os.path.dirname(out_path) or ".", exist_ok=True)
    out.save(out_path, optimize=True)

    counted = out.convert("RGB").getcolors(maxcolors=256)
    used = len(counted) if counted else -1
    note = "%dx%d -> trim -> %dx%d, %d colors, %d bytes" % (src[0], src[1], size, size, used, os.path.getsize(out_path))
    return out_path, note


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--in", dest="src", default=DEFAULT_IN)
    ap.add_argument("--out", dest="dst", default=DEFAULT_OUT)
    ap.add_argument("--size", type=int, default=64)
    ap.add_argument("--colors", type=int, default=8)
    ap.add_argument("--filter", dest="flt", default="box", choices=["box", "nearest"])
    ap.add_argument("--margin", type=float, default=0.06)
    args = ap.parse_args()

    if os.path.isfile(args.src):
        pairs = [(args.src, args.dst)]
    else:
        if not os.path.isdir(args.src):
            sys.exit("找不到输入目录：%s" % args.src)
        names = [n for n in sorted(os.listdir(args.src)) if n.lower().endswith(".png")]
        if not names:
            sys.exit("目录里没有 PNG：%s" % args.src)
        pairs = [(os.path.join(args.src, n), os.path.join(args.dst, target_name(n))) for n in names]

    ok = 0
    for src, dst in pairs:
        try:
            p, note = pack(src, dst, args.size, args.colors, args.flt, args.margin)
        except Exception as exc:  # 单张失败不影响其余
            print("FAIL %s: %s" % (os.path.basename(src), exc))
            continue
        if p is None:
            print("SKIP %s: %s" % (os.path.basename(src), note))
            continue
        ok += 1
        print("OK   %s: %s" % (os.path.basename(p), note))

    print("done: %d/%d" % (ok, len(pairs)))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
