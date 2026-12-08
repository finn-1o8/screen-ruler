"""Draws ScreenRuler.ico. Each size is drawn separately so small ones stay clear."""
import os, sys
from PIL import Image, ImageDraw, ImageFilter
HERE = os.path.dirname(os.path.abspath(__file__))

def draw(n):
    S = 1024; small = n <= 24; mid = n <= 48
    # background: rounded square, navy gradient
    grad = Image.new('RGB', (1, S))
    for y in range(S):
        t = y / S; grad.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip((52, 78, 128), (20, 30, 58))))
    mask = Image.new('L', (S, S), 0); ImageDraw.Draw(mask).rounded_rectangle((24, 24, S - 24, S - 24), 220, fill=255)
    img = Image.new('RGBA', (S, S)); img.paste(grad.resize((S, S)), (0, 0), mask)
    # ruler, drawn flat then turned 45 degrees
    W, H = (960, 400) if small else (940, 340)
    x0, y0 = (S - W) // 2, (S - H) // 2
    r = Image.new('RGBA', (S, S)); d = ImageDraw.Draw(r)
    d.rounded_rectangle((x0, y0, x0 + W, y0 + H), 44, fill=(255, 211, 77, 255))
    if not mid: d.rounded_rectangle((x0, y0 + H - 46, x0 + W, y0 + H), 40, fill=(240, 181, 40, 255))
    count, w = (4, 64) if small else (7, 40) if mid else (11, 24)
    step = W / (count + 1)
    for i in range(1, count + 1):
        big = i % 2 == (0 if not small else 1); x = x0 + i * step
        L = H * (0.55 if big else 0.32)
        hot = not small and i == (count + 1) // 2 + (1 if mid else 2)
        if hot: d.rectangle((x - w * .7, y0, x + w * .7, y0 + H), fill=(226, 45, 45, 255))
        else: d.rectangle((x - w / 2, y0, x + w / 2, y0 + L), fill=(38, 34, 26, 255))
    r = r.rotate(45, Image.BICUBIC)
    if not small:
        a = r.getchannel('A').filter(ImageFilter.GaussianBlur(22)).point(lambda v: v * 45 // 100)
        sh = Image.new('RGBA', (S, S)); sh.paste((0, 0, 0, 255), (0, 22), a); sh.putalpha(Image.composite(sh.getchannel('A'), Image.new('L', (S, S)), mask))
        img = Image.alpha_composite(img, sh)
    return Image.alpha_composite(img, r).resize((n, n), Image.LANCZOS)

sizes = [256, 128, 64, 48, 40, 32, 24, 20, 16]
ims = [draw(n) for n in sizes]
ims[0].save(os.path.join(HERE, 'ScreenRuler.ico'), sizes=[(n, n) for n in sizes], append_images=ims[1:], bitmap_format='bmp')
if len(sys.argv) > 1:
    sheet = Image.new('RGB', (760, 300), (235, 235, 235)); x = 10
    for im in ims: sheet.paste(im, (x, 20), im); x += im.width + 10
    sheet.save(sys.argv[1])
