import os, glob, shutil
import numpy as np
import UnityPy
from PIL import Image, ImageDraw, ImageFilter

import argparse

_parser = argparse.ArgumentParser(description="Inject Mutsumi silhouette scarf textures back into Unity assets.")
_parser.add_argument("--game-dir", required=True, help="Path to 睦头大冒险_PC版 directory")
_parser.add_argument("--orig-dir", required=True, help="Directory containing exported gui_item_scarf_*.png files")
_parser.add_argument("--out-dir", default="build/scarf_new", help="Output directory for composited scarf PNGs")
_parser.add_argument("--bak-dir", default="build/scarf_asset_backup", help="Backup directory for original asset files")
_parser.add_argument("--silhouette", default="assets/mutsumi_silhouette.jpg", help="Path to Mutsumi silhouette image")
_args = _parser.parse_args()

data_dir = os.path.join(_args.game_dir, "睦头大冒险_Data")
orig_dir = _args.orig_dir
out_dir = _args.out_dir
bak_dir = _args.bak_dir
os.makedirs(out_dir, exist_ok=True)
os.makedirs(bak_dir, exist_ok=True)

sil_jpg = _args.silhouette

# Map key -> (orig_png, asset_hash_file)
orig_files = {}
asset_map = {}
for p in glob.glob(os.path.join(orig_dir, "gui_item_scarf_*.png")):
    bn = os.path.basename(p)
    parts = bn.split("_")
    key = "_".join(parts[:4])
    hash_file = parts[4]
    orig_files[key] = p
    asset_map[key] = hash_file

ref_keys = [
    "gui_item_scarf_bling",
    "gui_item_scarf_bluestreak",
    "gui_item_scarf_christmas",
    "gui_item_scarf_default",
    "gui_item_scarf_greenmonster",
    "gui_item_scarf_silver",
]
arrs = [np.array(Image.open(orig_files[k]).convert("RGBA"), dtype=np.int16) for k in ref_keys]
stack = np.stack(arrs, axis=0)

rgb_range = stack[:, :, :, :3].max(axis=0) - stack[:, :, :, :3].min(axis=0)
max_rgb_diff = rgb_range.max(axis=-1)
max_alpha_diff = stack[:, :, :, 3].max(axis=0) - stack[:, :, :, 3].min(axis=0)
min_alpha = stack[:, :, :, 3].min(axis=0)
mean_rgb = stack[:, :, :, :3].mean(axis=0)
max_brightness = mean_rgb.max(axis=-1)

yy, xx = np.mgrid[0:256, 0:256]
swatch_box = (xx < 108) & (yy > 150)
sven_mask = (min_alpha > 10) & (max_rgb_diff <= 14) & (max_alpha_diff <= 20) & (max_brightness <= 115) & (~swatch_box)
sven_dilated = np.array(Image.fromarray((sven_mask.astype(np.uint8) * 255), mode="L").filter(ImageFilter.MaxFilter(3))) > 0

ys, xs = np.where(sven_mask)
sx0, sy0, sx1, sy1 = int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())

# Clean transparent Mutsumi silhouette
sil_im = Image.open(sil_jpg).convert("RGB")
sil_np = np.array(sil_im, dtype=np.float32)
lum = sil_np.mean(axis=-1)
alpha = np.clip((242.0 - lum) / (242.0 - 175.0), 0.0, 1.0)
shade = np.clip(lum / 175.0, 0.0, 1.0)
out_r = np.clip(18.0 + shade * 28.0, 0, 255)
out_g = np.clip(20.0 + shade * 30.0, 0, 255)
out_b = np.clip(26.0 + shade * 36.0, 0, 255)
sil_rgba = np.stack([out_r, out_g, out_b, alpha * 255.0], axis=-1).astype(np.uint8)
sil_clean = Image.fromarray(sil_rgba, mode="RGBA")
sil_crop = sil_clean.crop(sil_clean.getbbox())

target_w = sx1 - sx0 + 1
target_h = sy1 - sy0 + 1
scale = min((target_w * 1.04) / sil_crop.width, (target_h * 1.06) / sil_crop.height)
nw, nh = max(1, int(round(sil_crop.width * scale))), max(1, int(round(sil_crop.height * scale)))
sil_resized = sil_crop.resize((nw, nh), Image.LANCZOS)

# Shift UP by 12px so scarf sits cleanly around neck/collar instead of face
canvas_sil = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
px = int(round((sx0 + sx1) / 2.0 - nw / 2.0)) - 1
py = int(round(sy1 - nh + 2)) - 12
px = max(0, min(256 - nw, px))
py = max(0, min(256 - nh, py))
canvas_sil.paste(sil_resized, (px, py), sil_resized)
print(f"Placed Mutsumi (shifted -12px Y) at ({px}, {py}) size ({nw}x{nh})")

# Composite & inject into each hash asset file
replaced_count = 0
for key, orig_path in sorted(orig_files.items()):
    im = Image.open(orig_path).convert("RGBA")
    arr = np.array(im, dtype=np.uint8)
    if key == "gui_item_scarf_china1":
        # For china1 (black/white stripes), keep scarf clean above y<=200, and clean dark ski-bottom fringe below y>200
        is_dark = arr[:, :, :3].max(axis=-1) < 95
        erase = sven_mask | (sven_dilated & (arr[:, :, 3] < 160)) | (sven_dilated & is_dark & (yy > 200))
    else:
        is_dark = arr[:, :, :3].max(axis=-1) < 95
        erase = sven_mask | (sven_dilated & is_dark)
    arr[erase, 3] = 0
    scarf_only = Image.fromarray(arr, mode="RGBA")
    comp = Image.alpha_composite(canvas_sil, scarf_only)
    out_png = os.path.join(out_dir, f"{key}.png")
    comp.save(out_png)

    # Write back into Unity serialized asset file
    hfile = asset_map[key]
    asset_path = os.path.join(data_dir, hfile)
    bak_path = os.path.join(bak_dir, hfile)
    if not os.path.exists(bak_path):
        shutil.copy2(asset_path, bak_path)

    env = UnityPy.load(asset_path)
    patched = False
    for obj in env.objects:
        if obj.type.name == "Texture2D":
            d = obj.read()
            if d.m_Name == key:
                d.image = comp
                d.save()
                patched = True
    if not patched:
        raise RuntimeError(f"Failed to find Texture2D {key} in {hfile}")
    with open(asset_path, "wb") as f:
        f.write(env.file.save())
    replaced_count += 1

print(f"Successfully injected {replaced_count}/13 Mutsumi scarf textures into game assets!")
