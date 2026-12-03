# -*- coding: utf-8 -*-
"""生成两套图标：
   icon.ico             —— 背景版（深蓝底 + 圆角），用作软件图标(exe/托盘)
   icon_transparent.ico —— 透明版，用于界面里需要异形的地方
"""
from PIL import Image, ImageDraw
import numpy as np
import os

WORK = r"F:\AgentSpace\DeepSeek\tasks\PetitPlanetWallpaper"
src = os.path.join(WORK, "logo_source.jpg")

# ---------- 透明版 ----------
img = Image.open(src).convert("RGBA")
if max(img.size) > 1024:
    s = 1024.0 / max(img.size)
    img = img.resize((max(1, int(img.width * s)), max(1, int(img.height * s))), Image.LANCZOS)
arr = np.asarray(img).astype(np.float32)
h, w = arr.shape[0], arr.shape[1]

corners = [arr[1, 1, :3], arr[1, w - 2, :3], arr[h - 2, 1, :3], arr[h - 2, w - 2, :3]]
bg = np.mean(corners, axis=0)
dist = np.sqrt(((arr[:, :, :3] - bg[None, None, :]) ** 2).sum(axis=2))
lo, hi = 26.0, 58.0
ramp = np.clip((dist - lo) / (hi - lo), 0.0, 1.0)
arr[:, :, 3] = arr[:, :, 3] * ramp
trans = Image.fromarray(arr.astype(np.uint8), "RGBA")

bbox = trans.getbbox()
if bbox:
    trans = trans.crop(bbox)
pad = int(max(trans.size) * 0.10)
side = max(trans.size) + pad * 2
canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
canvas.paste(trans, ((side - trans.width) // 2, (side - trans.height) // 2), trans)
canvas.resize((256, 256), Image.LANCZOS).save(os.path.join(WORK, "icon_preview_transparent.png"))
canvas.resize((256, 256), Image.LANCZOS).save(os.path.join(WORK, "icon_transparent.png"))

# ---------- 背景版（软件图标）----------
base = Image.open(src).convert("RGBA").resize((1024, 1024), Image.LANCZOS)
mask = Image.new("L", (1024, 1024), 0)
md = ImageDraw.Draw(mask)
md.rounded_rectangle([0, 0, 1023, 1023], radius=230, fill=255)
base.putalpha(mask)
bgcanvas = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
bgcanvas.paste(base, (0, 0), base)
bgcanvas.resize((256, 256), Image.LANCZOS).save(os.path.join(WORK, "icon_preview_bg.png"))
bgcanvas.resize((256, 256), Image.LANCZOS).save(os.path.join(WORK, "icon.png"))
bgcanvas.save(os.path.join(WORK, "icon.ico"), format="ICO",
              sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])

print("OK")
