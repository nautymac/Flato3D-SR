"""Windows, MSVC, numpy, Pillow. Run from the repo after building OGL3D.

    python -B tools/analysis/pixel_smoke.py test-backups/smoke --arch x64
    python -B tools/analysis/pixel_smoke.py test-backups/smoke --arch x86 --scale 3

Copies the DLL into a fresh test directory. Never launches a game or shows a
window. Scales 1/2/3 run at 720p/1440p/4K with full-res 1px strokes.
Each enabled filter's paired raw BMP must exactly match the unfiltered run.
"""
import argparse
import filecmp
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

import numpy as np
from PIL import Image


def run(cmd, cwd, env):
    subprocess.run(cmd, cwd=cwd, env=env, check=True,
                   creationflags=subprocess.CREATE_NO_WINDOW, timeout=60)


def build(work, arch, env):
    vswhere = Path(os.environ["ProgramFiles(x86)"]) / "Microsoft Visual Studio/Installer/vswhere.exe"
    vs = subprocess.check_output([str(vswhere), "-latest", "-products", "*", "-requires",
                                  "Microsoft.VisualStudio.Component.VC.Tools.x86.x64",
                                  "-property", "installationPath"], text=True,
                                 creationflags=subprocess.CREATE_NO_WINDOW).strip()
    env["VCVARS"] = str(Path(vs) / "VC/Auxiliary/Build/vcvarsall.bat")
    env["SMOKE_SRC"] = str(Path(__file__).resolve().with_suffix(".cpp"))
    (work / "build.cmd").write_text(
        f'@call "%VCVARS%" {arch} >nul || exit /b 1\n'
        '@cl /nologo /O2 /MT /EHsc "%SMOKE_SRC%" user32.lib gdi32.lib opengl32.lib\n',
        encoding="ascii")
    run(["cmd.exe", "/d", "/c", "build.cmd"], work, env)


def capture(work, dll, env, s, enabled, strength):
    folder = work / f"art{enabled}_strength{strength}"
    folder.mkdir()
    for source in (work / "pixel_smoke.exe", dll):
        shutil.copyfile(source, folder / source.name)
    (folder / "OGL3D.ini").write_text(f"""[Stereo]
enable=1
output=sbs
convergence=1
separation=25
presets=25
[Flat]
enable=0
pixel_art={enabled}
pixel_filter={strength}
[Overlay]
cursor=0
[Display]
upscale=0
virtual_backbuffer=1
[Keys]
gamepad=0
swallow=0
auto_save=0
[Debug]
dump_frames=4
pixel_compare=1
stats_every=1
""", encoding="ascii")
    run([str(folder / "pixel_smoke.exe"), str(s)], folder, env)
    log = (folder / "OGL3D.log").read_text(encoding="utf-8", errors="replace")
    active = f"pixel art: separate eyes {1280*s}x{720*s}, strength {strength}," in log
    if active != bool(enabled and strength) or "SR lens on" in log or "output=0 " not in log:
        raise RuntimeError(f"unexpected output mode or filter state: {folder}")
    raw = folder / "OGL3D_frame00004_raw.bmp"
    require(raw.exists() == active, f"unexpected raw dump state: {folder}")
    if active:
        reference = work / "art1_strength0" / "OGL3D_frame00004.bmp"
        require(filecmp.cmp(raw, reference, shallow=False), f"raw dump differs: {folder}")
    with Image.open(folder / "OGL3D_frame00004.bmp") as im:
        if im.size != (1280*s, 360*s):
            raise RuntimeError("wrong dump size")
        return np.asarray(im.convert("RGB"), dtype=np.int16)


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def check(frame, base, s, active):
    # Removing the known disparity must match both eyes exactly. The same
    # rule catches a shifted contour being blended with its other-eye copy.
    left, right = np.hsplit(frame, 2)
    d = 4*s
    require(np.array_equal(left[:, :-2*d], right[:, 2*d:]), "eye alignment or isolation")
    if not active:
        require(np.array_equal(frame, base), "disabled path changed")
    for eye, shift in ((left, -d), (right, d)):
        require(np.all(eye[150*s:200*s, 150*s:190*s] == (37, 107, 203)), "flat patch")
        for x, value in ((80*s + shift, 127), (112*s + shift, 255)):
            require(np.all(eye[50*s:310*s, x] == value), "vertical stroke")
        require(np.all(eye[80*s, 140*s:185*s] == 127), "horizontal stroke")
    # The staircase experiences a stronger blend at each level. Squared
    # gradients must diminish as a hard transition softens over more pixels.
    corners = left[50*s:308*s, 212*s:490*s, 0].astype(np.int32)
    delta = np.abs(corners - base[50*s:308*s, 212*s:490*s, 0])
    energy = sum(int((np.diff(corners, axis=i)**2).sum()) for i in (0, 1))
    return int(delta.sum()), energy


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("out", type=Path)
    ap.add_argument("--arch", choices=["x86", "x64"], default="x64")
    ap.add_argument("--scale", choices=[1, 2, 3], type=int, default=1)
    ap.add_argument("--baseline-only", action="store_true")
    args = ap.parse_args()
    dll = Path(__file__).resolve().parents[2] / "ogl3d/bin" / args.arch / "opengl32.dll"
    args.out.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix=f"{args.arch}_{args.scale}x_", dir=args.out.resolve()))
    print(work, flush=True)
    env = dict(os.environ, TEMP=str(work), TMP=str(work), __GL_SHADER_DISK_CACHE="0")
    build(work, args.arch, env)
    levels = []
    base = None
    for enabled, strength in np.ndindex(2, 4):
        data = capture(work, dll, env, args.scale, enabled, strength)
        if base is None:
            base = data
        delta, energy = check(data, base, args.scale, enabled and strength)
        print(f"pixel_art={enabled} pixel_filter={strength} stair_abs_delta={delta} "
              f"gradient_energy={energy} raw={'identical' if enabled and strength else 'absent'}",
              flush=True)
        if enabled:
            levels.append((delta, energy))
        if args.baseline_only:
            break
    require(all(b[0] > a[0] and b[1] < a[1] for a, b in zip(levels, levels[1:])),
            "unexpected corner response")
    print("PASS")


if __name__ == "__main__":
    main()
