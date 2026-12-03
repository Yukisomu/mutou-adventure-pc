import os, glob
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

import argparse

_parser = argparse.ArgumentParser(description="Composite Mutsumi silhouette onto original scarf icons.")
_parser.add_argument("--orig-dir", required=True, help="Directory containing exported gui_item_scarf_*.png files")
_parser.add_argument("--out-dir", default="build/scarf_new", help="Output directory for composited scarf PNGs")
_parser.add_argument("--silhouette", default="assets/mutsumi_silhouette.jpg", help="Path to Mutsumi silhouette image")
_args = _parser.parse_args()

orig_dir = _args.orig_dir
out_dir = _args.out_dir
os.makedirs(out_dir, exist_ok=True)

sil_jpg = _args.silhouette

# 1. Load all 13 original scarf PNGs
orig_files = {}
for p in glob.glob(os.path.join(orig_dir, "gui_item_scarf_*.png")):
    bn = os.path.basename(p)
    # name before first _<32hex>
    parts = bn.split("_")
    # gui_item_scarf_<key>_<hash>_<pid>.png
    key = "_".join(parts[:4])
    orig_files[key] = p

print(f"Loaded {len(orig_files)} original scarf textures")

# 2. Compute exact Sven silhouette mask from 6 colorful scarf variants
ref_keys = [
    "gui_item_scarf_bling",
    "gui_item_scarf_bluestreak",
    "gui_item_scarf_christmas",
    "gui_item_scarf_default",
    "gui_item_scarf_greenmonster",
    "gui_item_scarf_silver",
]
arrs = [np.array(Image.open(orig_files[k]).convert("RGBA"), dtype=np.int16) for k in ref_keys]
stack = np.stack(arrs, axis=0)  # (6, 256, 256, 4)

# Pixel is part of Sven silhouette if:
# - opaque/semi-opaque across all 6 refs (min alpha > 15)
# - almost identical across all 6 refs (max RGB diff <= 12 and max alpha diff <= 15)
# - dark charcoal color (max RGB <= 105)
# - NOT inside bottom-left swatch box (x < 105 and y > 150)
rgb_range = stack[:, :, :, :3].max(axis=0) - stack[:, :, :, :3].min(axis=0)
max_rgb_diff = rgb_range.max(axis=-1)
max_alpha_diff = stack[:, :, :, 3].max(axis=0) - stack[:, :, :, 3].min(axis=0)
min_alpha = stack[:, :, :, 3].min(axis=0)
mean_rgb = stack[:, :, :, :3].mean(axis=0)
max_brightness = mean_rgb.max(axis=-1)

yy, xx = np.mgrid[0:256, 0:256]
swatch_box = (xx < 108) & (yy > 150)
sven_mask = (min_alpha > 10) & (max_rgb_diff <= 14) & (max_alpha_diff <= 20) & (max_brightness <= 115) & (~swatch_box)

# Dilate sven_mask by 1px to clean any dark anti-aliased fringe, BUT do not eat bright/colorful scarf pixels
sven_mask_img = Image.fromarray((sven_mask.astype(np.uint8) * 255), mode="L")
sven_dilated = np.array(sven_mask_img.filter(ImageFilter.MaxFilter(3))) > 0

ys, xs = np.where(sven_mask)
print(f"Sven mask pixels: {sven_mask.sum()}, bbox: x=[{xs.min()}..{xs.max()}], y=[{ys.min()}..{ys.max()}]")

# Save debug mask & extracted scarf layer for default
Image.fromarray((sven_mask.astype(np.uint8) * 255)).save(os.path.join(out_dir, "_debug_sven_mask.png"))

# 3. Extract clean transparent Mutsumi silhouette from white-bg JPG
sil_im = Image.open(sil_jpg).convert("RGB")
sil_np = np.array(sil_im, dtype=np.float32)
# Compute alpha from whiteness: pure white (255) -> alpha 0, dark (<180) -> alpha 255, smooth transition
lum = sil_np.mean(axis=-1)
# Soft alpha ramp between 190 and 245
alpha = np.clip((242.0 - lum) / (242.0 - 175.0), 0.0, 1.0)
# Recolor silhouette to uniform sleek dark charcoal matching original game silhouette (#1C1F26 with subtle shading)
# Keep subtle internal shading from lum (0..175)
shade = np.clip(lum / 175.0, 0.0, 1.0)
out_r = np.clip(18.0 + shade * 28.0, 0, 255)
out_g = np.clip(20.0 + shade * 30.0, 0, 255)
out_b = np.clip(26.0 + shade * 36.0, 0, 255)
sil_rgba = np.stack([out_r, out_g, out_b, alpha * 255.0], axis=-1).astype(np.uint8)
sil_clean = Image.fromarray(sil_rgba, mode="RGBA")

# Crop tight bounding box of Mutsumi silhouette
bbox = sil_clean.getbbox()
print("Mutsumi raw bbox:", bbox, "size:", sil_clean.size)
sil_crop = sil_clean.crop(bbox)

# Fit Mutsumi silhouette neatly into Sven's bbox (with slight upward headroom for hair/ahoge)
sx0, sy0, sx1, sy1 = int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())
target_w = sx1 - sx0 + 1
target_h = sy1 - sy0 + 1
# Slightly scale to match visual weight (1.05x) anchored at bottom-right/center of Sven
scale = min((target_w * 1.06) / sil_crop.width, (target_h * 1.08) / sil_crop.height)
nw, nh = max(1, int(round(sil_crop.width * scale))), max(1, int(round(sil_crop.height * scale)))
sil_resized = sil_crop.resize((nw, nh), Image.LANCZOS)

# Place on 256x256 canvas aligned to Sven's center-bottom
canvas_sil = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
px = int(round((sx0 + sx1) / 2.0 - nw / 2.0))
py = int(round(sy1 - nh + 2))
px = max(0, min(256 - nw, px))
py = max(0, min(256 - nh, py))
canvas_sil.paste(sil_resized, (px, py), sil_resized)
canvas_sil.save(os.path.join(out_dir, "_debug_mutsumi_placed.png"))
print(f"Placed Mutsumi at ({px}, {py}) size ({nw}x{nh})")

# 4. Composite all 13 scarfs: Mutsumi silhouette (bottom) + original scarf & swatch (top)
new_files = {}
for key, path in sorted(orig_files.items()):
    im = Image.open(path).convert("RGBA")
    arr = np.array(im, dtype=np.uint8)
    # Remove Sven silhouette pixels; also remove dark fringe on dilated ring
    is_dark = arr[:, :, :3].max(axis=-1) < 95
    erase = sven_mask | (sven_dilated & is_dark)
    arr[erase, 3] = 0
    scarf_only = Image.fromarray(arr, mode="RGBA")

    comp = Image.alpha_composite(canvas_sil, scarf_only)
    out_path = os.path.join(out_dir, f"{key}.png")
    comp.save(out_path)
    new_files[key] = out_path

# 5. Build preview contact sheet
names = sorted(new_files.keys())
cols = 4
rows = (len(names) + cols - 1) // cols
cw, ch = 220, 220
sheet = Image.new("RGBA", (cols * cw, rows * ch), (55, 65, 80, 255))
draw = ImageDraw.Draw(sheet)
for idx, n in enumerate(names):
    r, c = divmod(idx, cols)
    x0, y0 = c * cw, r * ch
    im = Image.open(new_files[n]).convert("RGBA")
    im_r = im.resize((184, 184), Image.LANCZOS)
    sheet.paste(im_r, (x0 + 18, y0 + 28), im_r)
    draw.rectangle([x0, y0, x0 + cw - 1, y0 + ch - 1], outline=(120, 130, 145, 255))
    draw.text((x0 + 6, y0 + 5), n.replace("gui_item_scarf_", ""), fill=(255, 255, 0, 255))
sheet_path = os.path.join(out_dir, "scarf_new_sheet.png")
sheet.save(sheet_path)
print("Saved new scarf sheet:", sheet_path)
