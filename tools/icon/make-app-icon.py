# かさねのアイコン（kasane/Resources/app.ico と about.png）を作る（2026-12-16。絵を、重なった 2 つのキーに「か」のものに替えた）。
# 元の絵は app-icon-source.png（1024x1024、背景は白で不透明）。外側の白を透明にして（縁はなめらかに抜く）、各サイズに縮める。
# 使い方: python tools/icon/make-app-icon.py（リポジトリのルートで実行。Pillow が要る）。
# 次のファイルを書く: kasane/Resources/app.ico、kasane/Resources/about.png、docs/manual/assets/about.png。
# 確認用に tools/icon/out/new-sheet.png（256・16 の 8 倍・32 の 4 倍）も作る。
# アイコンを替えたら、tools/icon/make-installer-banner.py で MSI のバナーも作り直す。
from collections import deque
import os
from PIL import Image, ImageFilter

here = os.path.dirname(os.path.abspath(__file__))
out = os.path.join(here, 'out')
os.makedirs(out, exist_ok=True)

src = Image.open(os.path.join(here, 'app-icon-source.png')).convert('RGB')
W, H = src.size
px = src.load()

# 1. 外側の背景: 縁から塗りつぶして、白に近い画素がつながる範囲（キーの中の白い「か」は外とつながらないので残る）。
NEAR_WHITE = 235
bg = bytearray(W * H)
q = deque()
for x in range(W):
    q.append((x, 0)); q.append((x, H - 1))
for y in range(H):
    q.append((0, y)); q.append((W - 1, y))
while q:
    x, y = q.popleft()
    i = y * W + x
    if bg[i]:
        continue
    if min(px[x, y]) < NEAR_WHITE:
        continue
    bg[i] = 1
    if x > 0: q.append((x - 1, y))
    if x < W - 1: q.append((x + 1, y))
    if y > 0: q.append((x, y - 1))
    if y < H - 1: q.append((x, y + 1))

# 2. 背景のすぐ外側（数画素）は、白と混ざった縁なので、白を差し引いて半透明にする（色も白の分を戻す）。
mask = Image.frombytes('L', (W, H), bytes(b * 255 for b in bg))
edge = mask.filter(ImageFilter.MaxFilter(7))  # 背景から 3 画素まで
em = edge.load()
rgba = Image.new('RGBA', (W, H))
op = rgba.load()
for y in range(H):
    row = y * W
    for x in range(W):
        r, g, b = px[x, y]
        if bg[row + x]:
            op[x, y] = (0, 0, 0, 0)
        elif em[x, y]:
            # 白（255）との合成とみなして、アルファと元の色を求める
            a = max(255 - r, 255 - g, 255 - b) / 255
            a = min(1.0, a * 1.15)  # 縁が薄くなりすぎないよう、少し濃くする
            if a <= 0.02:
                op[x, y] = (0, 0, 0, 0)
            else:
                def un(c):
                    return max(0, min(255, round((c - 255 * (1 - a)) / a)))
                op[x, y] = (un(r), un(g), un(b), round(a * 255))
        else:
            op[x, y] = (r, g, b, 255)

def shrink(size):
    img = rgba.resize((size, size), Image.LANCZOS, reducing_gap=3.0)
    if size <= 32:
        # 小さいサイズは「か」がぼやけるので、色だけ輪郭を締める（アルファは触らない）
        rgb = img.convert('RGB').filter(ImageFilter.UnsharpMask(radius=1, percent=80, threshold=2))
        rgb.putalpha(img.getchannel('A'))
        img = rgb
    return img

sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
imgs = {s: shrink(s) for s in sizes}

root = os.path.dirname(os.path.dirname(here))
imgs[256].save(os.path.join(root, 'kasane', 'Resources', 'about.png'))
imgs[256].save(os.path.join(root, 'docs', 'manual', 'assets', 'about.png'))
imgs[256].save(os.path.join(root, 'kasane', 'Resources', 'app.ico'), format='ICO',
               sizes=[(s, s) for s in sizes], append_images=[imgs[s] for s in sizes if s != 256])

sheet = Image.new('RGBA', (256 + 20 + 16 * 8 + 20 + 32 * 4 + 20, 256), (255, 255, 255, 255))
sheet.paste(imgs[256], (0, 0), imgs[256])
for s, z, xo in [(16, 8, 276), (32, 4, 276 + 128 + 20)]:
    t = imgs[s].resize((s * z, s * z), Image.NEAREST)
    sheet.paste(t, (xo, 0), t)
sheet.save(os.path.join(out, 'new-sheet.png'))
dark = Image.new('RGBA', sheet.size, (32, 32, 32, 255))
dark.alpha_composite(Image.new('RGBA', sheet.size, (0, 0, 0, 0)))
for s, xo in [(256, 0)]:
    dark.paste(imgs[s], (xo, 0), imgs[s])
for s, z, xo in [(16, 8, 276), (32, 4, 276 + 128 + 20)]:
    t = imgs[s].resize((s * z, s * z), Image.NEAREST)
    dark.paste(t, (xo, 0), t)
dark.save(os.path.join(out, 'new-sheet-dark.png'))
print('ok')
