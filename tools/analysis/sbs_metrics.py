"""Measure OGL3D pre-weave stereo dumps, one JSON record per frame.

    python sbs_metrics.py before.bmp after.bmp
    python sbs_metrics.py --flip-y --crop 320,300,1520,840 before.bmp after.bmp

DumpFrame halves both axes of each eye (3840x1080 BMP for 3840x2160 output).
Crop in ONE eye's dumped pixels, after optional flipping. The default excludes
the outer HUD bands. Compare like-for-like crops at the same scene and scale.
The disparity histogram counts sampled offsets, not semantic depth layers.
"""
import argparse
import json
from pathlib import Path

import numpy as np
from PIL import Image


def edge_stats(eye):
    """Fraction of strong luma jumps concentrated in one sample vs a ramp.

    A higher fraction means harder one-sample transitions. Also report total
    variation per sample so a blurred or blank frame cannot look like a win.
    """
    mass = hard = variation = count = 0
    for axis in (0, 1):
        grad = np.abs(np.diff(eye, axis=axis)).swapaxes(axis, 0)
        count += grad.size
        variation += int(grad.sum())
        g = grad[1:-1]
        strong = g >= 24
        mass += int(g[strong].sum())
        hard += int(g[strong & (4 * (grad[:-2] + grad[2:]) <= g)].sum())
    return dict(hard_jump_pct=round(100 * hard / mass, 2) if mass else None,
                mean_gradient=round(variation / count, 3))


def measure(left, right, crop=None, scale=2, max_px=64, block=24):
    """Signed right-minus-left disparities in full-resolution pixels."""
    h, w = left.shape
    if right.shape != left.shape or block < 4 or scale < 1 or max_px < 2 * scale:
        raise ValueError("need equal-sized eyes, block >= 4 and max-px >= 2 * scale")
    x0, y0, x1, y1 = crop or (w // 20, h // 8, w - w // 20, h - h // 8)
    if not (0 <= x0 < x1 <= w and 0 <= y0 < y1 <= h):
        raise ValueError("crop outside one eye")
    # Keep the search window valid at every disparity. Only the left patch
    # centres must be inside the requested crop, their matches can be outside.
    radius = max_px // scale
    x0, x1 = max(x0, radius), min(x1, w - radius)
    cols, rows = (x1 - x0) // block, (y1 - y0) // block
    if min(rows, cols) < 1:
        raise ValueError("crop too small for the block and search radius")
    x1, y1 = x0 + cols * block, y0 + rows * block
    L = left[y0:y1, x0:x1].astype(np.int16)
    R = right[y0:y1].astype(np.int16)
    shape = (rows, block, cols, block)
    patches = L.reshape(shape)
    # Flat areas and horizontal stripes do not constrain horizontal motion.
    texture = (patches.std(axis=(1, 3)) >= 8) & (
        np.abs(np.diff(patches, axis=3)).mean(axis=(1, 3)) >= 1.5)
    offsets = np.arange(-radius, radius + 1)
    costs = np.empty((len(offsets), rows, cols), np.float32)
    for i, d in enumerate(offsets):
        diff = np.abs(L - R[:, x0 + d:x1 + d])
        costs[i] = diff.reshape(shape).mean(axis=(1, 3), dtype=np.float32)
    best = costs.min(axis=0)
    idx = costs.argmin(axis=0)
    # Reject repeated patterns, search-limit hits and occlusion boundaries.
    # Adjacent offsets are often nearly tied after the dump's 2x2 averaging.
    costs[np.abs(offsets[:, None, None] - offsets[idx]) <= 1] = np.inf
    runner_up = costs.min(axis=0)
    good = texture & (best <= 12) & (np.abs(offsets[idx]) < radius)
    good &= runner_up > best * 1.15 + 0.5
    disp = offsets[idx[good]] * scale
    vals, counts = np.unique(disp, return_counts=True)
    bins = {int(v): int(n) for v, n in zip(vals, counts)}
    supported = [v for v, n in bins.items() if n >= max(3, 0.02 * disp.size)]
    q = np.percentile(disp, [5, 50, 95], method="nearest").tolist() if disp.size else None
    r = R[:, x0:x1]
    return dict(crop=[x0, y0, x1, y1], full_px_per_sample=scale,
                blocks=int(texture.size), textured=int(texture.sum()), matched=int(disp.size),
                p05_p50_p95_px=q, span90_px=q[2] - q[0] if q else None,
                zero_pct=round(100 * bins.get(0, 0) / disp.size, 2) if disp.size else None,
                supported_bins_px=supported, histogram_px=bins,
                # Include flat and rejected blocks to expose a missing/black eye.
                best_mae_gt40_pct=round(float((best > 40).mean() * 100), 3),
                mean_luma_lr=[round(float(a.mean()), 2) for a in (L, r)],
                edges_lr=[edge_stats(a) for a in (L, r)])


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("frames", nargs="+", type=Path)
    parser.add_argument("--crop", metavar="X0,Y0,X1,Y1", help="rectangle in one eye's dump pixels")
    parser.add_argument("--flip-y", action="store_true", help="flip upside-down WineD3D dumps before cropping")
    parser.add_argument("--scale", type=int, help="full-res pixels per sample (2 for frame, 4 for _srinput)")
    parser.add_argument("--max-px", type=int, default=64, help="search radius in full-resolution pixels")
    parser.add_argument("--block", type=int, default=24, help="patch side in dump pixels")
    args = parser.parse_args()
    try:
        crop = tuple(map(int, args.crop.split(","))) if args.crop else None
        for path in args.frames:
            scale = args.scale if args.scale is not None else (4 if path.stem.endswith("_srinput") else 2)
            with Image.open(path) as im:
                y = np.asarray(im.convert("L"))
            if args.flip_y:
                y = y[::-1]
            left, right = np.hsplit(y, 2)
            stats = measure(left, right, crop, scale, args.max_px, args.block)
            print(json.dumps({"frame": str(path), **stats}, allow_nan=False))
    except (ValueError, OSError) as e:
        parser.error(str(e))


if __name__ == "__main__":
    main()
