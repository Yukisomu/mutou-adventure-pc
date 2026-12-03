import os, io, shutil, struct, ctypes, zipfile, subprocess, hashlib
from ctypes import wintypes
from PIL import Image

import argparse

_parser = argparse.ArgumentParser(description="Package Mutou Adventure PC Port into SFX .exe and standard .zip.")
_parser.add_argument("--game-dir", required=True, help="Path to 睦头大冒险_PC版 directory")
_parser.add_argument("--out-dir", default="dist", help="Output directory for release archives")
_parser.add_argument("--apk", default="", help="Optional path to original Android APK to extract app_icon.png")
_parser.add_argument("--seven-zip", default=r"C:\Program Files\7-Zip\7z.exe", help="Path to 7z.exe")
_args = _parser.parse_args()

src_dir = os.path.abspath(_args.game_dir)
deliv_root = os.path.dirname(src_dir)
folder_name = os.path.basename(src_dir)
pack_dir = os.path.abspath(_args.out_dir)
out_sfx_dir = pack_dir
os.makedirs(pack_dir, exist_ok=True)

seven_zip = _args.seven_zip
sfx_src = os.path.join(os.path.dirname(seven_zip), "7z.sfx")
custom_sfx = os.path.join(pack_dir, "custom.sfx")
shutil.copy2(sfx_src, custom_sfx)

# 1. Embed 5-frame game icon into custom.sfx
ico_path = os.path.join(pack_dir, "app_icon.ico")
apk_path = _args.apk
if apk_path and os.path.exists(apk_path):
    with zipfile.ZipFile(apk_path, "r") as zf:
        png_bytes = zf.read("res/drawable-xxxhdpi/app_icon.png")
    img = Image.open(io.BytesIO(png_bytes)).convert("RGBA")
    img.save(ico_path, format="ICO", sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (16, 16)])

    ico_data = open(ico_path, "rb").read()
    _, ico_type, count = struct.unpack_from("<HHH", ico_data, 0)
    entries = []
    grp_entries = bytearray(struct.pack("<HHH", 0, 1, count))
    for i in range(count):
        w, h, cc, resv, pl, bc, bir, off = struct.unpack_from("<BBBBHHII", ico_data, 6 + i * 16)
        entries.append((i + 1, ico_data[off : off + bir]))
        grp_entries += struct.pack("<BBBBHHIH", w, h, cc, resv, pl, bc, bir, i + 1)

    kernel32 = ctypes.windll.kernel32
    kernel32.BeginUpdateResourceW.argtypes = [wintypes.LPCWSTR, wintypes.BOOL]
    kernel32.BeginUpdateResourceW.restype = wintypes.HANDLE
    kernel32.UpdateResourceW.argtypes = [wintypes.HANDLE, ctypes.c_void_p, ctypes.c_void_p, wintypes.WORD, ctypes.c_void_p, wintypes.DWORD]
    kernel32.UpdateResourceW.restype = wintypes.BOOL
    kernel32.EndUpdateResourceW.argtypes = [wintypes.HANDLE, wintypes.BOOL]
    kernel32.EndUpdateResourceW.restype = wintypes.BOOL

    h_upd = kernel32.BeginUpdateResourceW(custom_sfx, False)
    assert h_upd, "BeginUpdateResourceW failed"
    # Remove default icons (1, 2) and write new frames
    for rid in (1, 2):
        kernel32.UpdateResourceW(h_upd, ctypes.c_void_p(3), ctypes.c_void_p(rid), 1033, None, 0)
    for rid, frame in entries:
        buf = ctypes.create_string_buffer(frame)
        assert kernel32.UpdateResourceW(h_upd, ctypes.c_void_p(3), ctypes.c_void_p(rid), 1033, buf, len(frame))
    gbuf = ctypes.create_string_buffer(bytes(grp_entries))
    assert kernel32.UpdateResourceW(h_upd, ctypes.c_void_p(14), ctypes.c_void_p(1), 1033, gbuf, len(grp_entries))
    assert kernel32.EndUpdateResourceW(h_upd, False)
    print(f"Embedded {count}-frame game icon into custom.sfx")

# 2. Compress payload.7z (LZMA2 mx=9)
payload_7z = os.path.join(pack_dir, "payload.7z")
if os.path.exists(payload_7z):
    os.remove(payload_7z)
subprocess.run([seven_zip, "a", "-t7z", "-mx=9", "-mmt=on", payload_7z, folder_name], cwd=deliv_root, check=True)

# 3. Assemble SFX exe -> deliverables/睦头大冒险/睦头大冒险.exe
final_sfx = os.path.join(out_sfx_dir, "睦头大冒险.exe")
with open(final_sfx, "wb") as fout:
    with open(custom_sfx, "rb") as fs:
        fout.write(fs.read())
    with open(payload_7z, "rb") as fp:
        shutil.copyfileobj(fp, fout, 4 * 1024 * 1024)

# 4. Compress standard .zip -> temp/mutou_release/睦头大冒险_PC版.zip
final_zip = os.path.join(pack_dir, "睦头大冒险_PC版.zip")
if os.path.exists(final_zip):
    os.remove(final_zip)
subprocess.run([seven_zip, "a", "-tzip", "-mx=9", "-mmt=on", final_zip, folder_name], cwd=deliv_root, check=True)

# 5. Verify both archives
subprocess.run([seven_zip, "t", final_sfx], check=True)
subprocess.run([seven_zip, "t", final_zip], check=True)

def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().upper()

for label, p in [("SFX", final_sfx), ("ZIP", final_zip)]:
    print(f"[{label}] {p} | {os.path.getsize(p)/1024/1024:.2f} MB | SHA256={sha256_file(p)}")
