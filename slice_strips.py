# -*- coding: utf-8 -*-
"""把横向条带 PNG 等分成 N 帧，写成独立 PNG。

为什么需要：Unity 6 移除了 TextureImporter.spritesheet 的运行时切片能力，
Ninja Adventure 的投射物素材是 64x16 的 4 帧条带，导入后只能当"一整张图"用，
直接放到 SpriteRenderer 上会显示成 4 个球排成一行。
所以切片这一步放在素材侧做（和 08_FX/Slash 的处理方式一致）。

只依赖标准库：zlib + struct。支持 8 位 RGB/RGBA、全部 5 种行过滤器。
"""
import os
import struct
import sys
import zlib


def read_png(path):
    data = open(path, "rb").read()
    assert data[:8] == b"\x89PNG\r\n\x1a\n", "不是 PNG: " + path
    pos, idat = 8, b""
    w = h = bit = ctype = None
    while pos < len(data):
        ln, typ = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + ln]
        if typ == b"IHDR":
            w, h, bit, ctype, comp, filt, inter = struct.unpack(">IIBBBBB", body)
            assert bit == 8, "只支持 8 位: %s" % path
            assert inter == 0, "不支持隔行: %s" % path
        elif typ == b"IDAT":
            idat += body
        elif typ == b"IEND":
            break
        pos += 12 + ln

    ch = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}[ctype]
    raw = zlib.decompress(idat)
    stride = w * ch
    out = bytearray(w * h * ch)
    prev = bytearray(stride)

    for y in range(h):
        base = y * (stride + 1)
        f = raw[base]
        line = bytearray(raw[base + 1:base + 1 + stride])
        if f == 1:      # Sub
            for i in range(ch, stride):
                line[i] = (line[i] + line[i - ch]) & 0xFF
        elif f == 2:    # Up
            for i in range(stride):
                line[i] = (line[i] + prev[i]) & 0xFF
        elif f == 3:    # Average
            for i in range(stride):
                a = line[i - ch] if i >= ch else 0
                line[i] = (line[i] + ((a + prev[i]) >> 1)) & 0xFF
        elif f == 4:    # Paeth
            for i in range(stride):
                a = line[i - ch] if i >= ch else 0
                b = prev[i]
                c = prev[i - ch] if i >= ch else 0
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                pr = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                line[i] = (line[i] + pr) & 0xFF
        out[y * stride:(y + 1) * stride] = line
        prev = line

    return w, h, ch, out


def write_png(path, w, h, ch, pixels):
    ctype = {1: 0, 2: 4, 3: 2, 4: 6}[ch]
    stride = w * ch
    raw = bytearray()
    for y in range(h):
        raw.append(0)                       # 过滤器类型 0（None），最简单也最稳
        raw += pixels[y * stride:(y + 1) * stride]

    def chunk(typ, body):
        return (struct.pack(">I", len(body)) + typ + body
                + struct.pack(">I", zlib.crc32(typ + body) & 0xFFFFFFFF))

    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, ctype, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(bytes(raw), 9))
    png += chunk(b"IEND", b"")
    open(path, "wb").write(png)


def slice_strip(src, frames, prefix=None):
    w, h, ch, px = read_png(src)
    assert w % frames == 0, "%s 宽度 %d 不能被 %d 整除" % (src, w, frames)
    fw = w // frames
    d = os.path.dirname(src)
    base = prefix or os.path.splitext(os.path.basename(src))[0]
    made = []
    for i in range(frames):
        tile = bytearray(fw * h * ch)
        for y in range(h):
            s = (y * w + i * fw) * ch
            tile[y * fw * ch:(y + 1) * fw * ch] = px[s:s + fw * ch]
        out = os.path.join(d, "%s_f%d.png" % (base, i))
        write_png(out, fw, h, ch, tile)
        made.append(out)
    print("%s -> %d 帧 (%dx%d each)" % (os.path.basename(src), frames, fw, h))
    return made


if __name__ == "__main__":
    root = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                        "Assets", "_Project", "Art", "08_FX", "Projectile")
    for name in ("Fireball", "EnergyBall"):
        slice_strip(os.path.join(root, name + ".png"), 4)
