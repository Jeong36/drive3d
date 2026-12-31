"""캡처 화면에서 도트 팔레트를 뽑는다. blender -b --python make_palettes.py -- <색 수> <캡처.png...> <출력.png>"""
import sys
import numpy as np
import OpenImageIO as oiio

size, *shots, out = sys.argv[sys.argv.index("--") + 1:]
M1 = np.array([[.4122, .5363, .0514], [.2119, .6807, .1074], [.0883, .2817, .6300]])
M2 = np.array([[.2105, .7936, -.0041], [1.9780, -2.4286, .4506], [.0259, .7828, -.8087]])


def to_lab(c):
    lin = np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
    return np.cbrt(lin @ M1.T) @ M2.T


def to_rgb(lab):
    lin = np.clip((lab @ np.linalg.inv(M2).T) ** 3 @ np.linalg.inv(M1).T, 0, 1)
    return np.clip(np.where(lin <= .0031308, lin * 12.92, 1.055 * lin ** (1 / 2.4) - .055), 0, 1)


px = []
for s in shots:
    a = oiio.ImageBuf(s).get_pixels(oiio.FLOAT)[70:, :, :3]
    px.append(a[1::2, 1::2].reshape(-1, 3))
lab = to_lab(np.concatenate(px))
# 넓은 면이 색을 독차지하지 않도록 비슷한 색은 묶고 가중치를 눌러 준다.
key, idx, cnt = np.unique(np.round(lab / .02).astype(int), axis=0, return_inverse=True, return_counts=True)
pts, w = key * .02, cnt ** .45
rng = np.random.default_rng(3)
n = int(size)
c = pts[[w.argmax()]]
while len(c) < n:
    d = ((pts[:, None] - c) ** 2).sum(-1).min(1) * w
    c = np.vstack([c, pts[rng.choice(len(pts), p=d / d.sum())]])
for _ in range(40):
    near = ((pts[:, None] - c) ** 2).sum(-1).argmin(1)
    c = np.array([np.average(pts[near == i], axis=0, weights=w[near == i]) if (near == i).any() else c[i] for i in range(n)])
c = c[c[:, 0].argsort()]
c[:, 1:] *= 1.08
rgb = to_rgb(c).astype(np.float32)
spec = oiio.ImageSpec(n, 1, 3, "uint8")
w_ = oiio.ImageOutput.create(out)
w_.open(out, spec)
w_.write_image(np.ascontiguousarray(rgb.reshape(1, n, 3)))
w_.close()
print("PALETTE ok", len(pts))
