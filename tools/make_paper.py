"""Makes the landing page's paper and board textures from noise and drawn fibres, so no stock scans are needed.

  python tools/make_paper.py     -> site/img/{chalk,blush,manila,sage,putty,board,wear}.webp (each tile repeats without a seam)
"""
import os
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

N = 640; OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "site", "img")


def blur(a, r):  # Gaussian blur through the Fourier transform wraps round the edges, which is what makes the tile seamless.
    f = np.fft.fftfreq(N)[:, None] ** 2 + np.fft.fftfreq(N)[None, :] ** 2
    return np.real(np.fft.ifft2(np.fft.fft2(a) * np.exp(-2 * (np.pi * r) ** 2 * f)))


def noise(rng, r):
    a = blur(rng.standard_normal((N, N)), r) if r else rng.standard_normal((N, N)); return (a - a.mean()) / a.std()


def fibres(rng, count, length, width=1):
    im = Image.new("L", (N * 2, N * 2)); d = ImageDraw.Draw(im)
    for _ in range(count):
        x, y = rng.uniform(0, N, 2); t = rng.uniform(0, 2 * np.pi); pts = [(x, y)]; bend = rng.normal(0, .16)
        for _ in range(int(rng.uniform(.3, 1) * length / 4)): t += bend + rng.normal(0, .07); x += 4 * np.cos(t); y += 4 * np.sin(t); pts.append((x, y))
        v = int(rng.uniform(70, 255))
        for dx in (-N, 0, N, 2 * N):
            for dy in (-N, 0, N, 2 * N): d.line([(a + dx, b + dy) for a, b in pts], fill=v, width=width)
    return np.asarray(im.filter(ImageFilter.GaussianBlur(.55)).crop((N // 2, N // 2, N // 2 + N, N // 2 + N)), float) / 255


def stock(name, base, seed, cloud, grain, tooth, dark, light, length=60, quality=72):
    rng = np.random.default_rng(seed); g = cloud * noise(rng, 46) + grain * noise(rng, 0) + tooth * (lambda t: t - np.roll(t, (1, 1), (0, 1)))(noise(rng, 1.5))
    g = g - dark[1] * fibres(rng, dark[0], length) + light[1] * fibres(rng, light[0], length)
    tint = np.stack([noise(rng, 30) * .5 for _ in range(3)], -1)
    Image.fromarray(np.clip(np.array(base) + g[..., None] + tint, 0, 255).astype("uint8")).save(os.path.join(OUT, name + ".webp"), quality=quality, method=6)


PALETTES = {
    # board, then five papers named for what they imitate
    "tobacco": dict(board=(88, 58, 41), chalk=(238, 233, 224), blush=(219, 184, 165), manila=(217, 181, 118), sage=(170, 174, 146), putty=(205, 190, 166)),
    "olive": dict(board=(77, 77, 49), chalk=(236, 233, 222), blush=(216, 178, 156), manila=(224, 193, 130), sage=(178, 189, 168), putty=(203, 189, 180)),
    "plum": dict(board=(69, 50, 58), chalk=(238, 233, 228), blush=(210, 163, 152), manila=(222, 200, 148), sage=(163, 179, 166), putty=(202, 188, 182)),
}
name = sys.argv[1] if len(sys.argv) > 1 else "olive"; c = PALETTES[name]; OUT = sys.argv[2] if len(sys.argv) > 2 else OUT; os.makedirs(OUT, exist_ok=True)
stock("chalk", c["chalk"], 3, 1.1, 2.2, 3.4, (60, 16), (240, 9))
stock("blush", c["blush"], 5, 2.0, 3.6, 4.4, (300, 18), (300, 14), 26)
stock("manila", c["manila"], 7, 2.2, 3.4, 4.2, (420, 26), (160, 12), 22)
stock("sage", c["sage"], 13, 2.0, 3.8, 4.6, (240, 18), (380, 18), 30)
stock("putty", c["putty"], 19, 2.2, 4.2, 4.6, (420, 22), (260, 12), 24)
stock("board", c["board"], 11, 2.6, 4.6, 6.0, (300, 16), (420, 18), 30)
# Worn ink: a mask for the lettering, with small holes where the paper shows through the print.
rng = np.random.default_rng(17); m = noise(rng, .7) + .75 * noise(rng, 7) + .5 * noise(rng, 40); a = np.clip((m - 2.95) * 1.6, 0, 1) * 215
rgba = np.zeros((N, N, 4), "uint8"); rgba[..., 3] = 255 - np.clip(a, 0, 255); Image.fromarray(rgba).save(os.path.join(OUT, "wear.webp"), quality=30, alpha_quality=40, method=6)
print({f: f"{os.path.getsize(os.path.join(OUT, f)) // 1024} KB" for f in sorted(os.listdir(OUT))})
