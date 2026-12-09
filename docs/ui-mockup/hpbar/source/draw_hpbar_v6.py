# 换思路对比：C（现版 v5）/ D 阴影覆盖 / E 主条 + 黑暗细线。蔫线、接近闪红的逻辑三版相同。
import math
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = 'C:/Users/admin/Desktop/落雪/turnlight/docs/ui-mockup/hpbar/'
W = 46
WILT, NEAR, PULSE = 63 / 90, 54 / 90, 0.8
HEX = dict(track='#343E4A', ring='#020306', grow='#E5B568', both='#7E7A73', warn='#E25947', mark='#B7A992')
C = {k: tuple(int(v[i:i + 2], 16) for i in (1, 3, 5)) for k, v in HEX.items()}

def glow(k, t):
    return 0.0 if k < NEAR or k >= WILT else 0.5 - 0.5 * math.cos(2 * math.pi * t / PULSE)

def mix(a, b, f): return tuple(round(x + (y - x) * f) for x, y in zip(a, b))

def halo(img, box, gl, s, A):
    if gl <= 0: return
    h = Image.new('RGBA', img.size); hd = ImageDraw.Draw(h)
    x0, y0, x1, y1 = box
    hd.rectangle([x0 - 2 * s, y0 - 2 * s, x1 + 2 * s, y1 + 2 * s], fill=C['warn'] + (round(120 * gl * A / 255),))
    img.alpha_composite(h.filter(ImageFilter.GaussianBlur(2.5 * s)))

def frame(d, box, k, gl, s, A):
    x0, y0, x1, y1 = box
    edge = C['warn'] if k >= WILT else mix(C['ring'], C['warn'], gl)
    d.rectangle([x0 - s, y0 - s, x1 + s, y1 + s], fill=edge + (A,))

def triangle(d, tx, ty, k, s, A):
    col = C['warn'] if k >= NEAR else C['mark']
    d.polygon([(tx, ty - s), (tx - 4 * s, ty + 3 * s + s // 2), (tx + 4 * s, ty + 3 * s + s // 2)], fill=C['ring'] + (A,))
    d.polygon([(tx, ty), (tx - 3 * s, ty + 3 * s), (tx + 3 * s, ty + 3 * s)], fill=col + (A,))

def seed_dot(d, x, y, h, s, A):
    d.rectangle([x - 7 * s, y, x - 2 * s, y + h - 1], fill=C['ring'] + (A,))
    d.rectangle([x - 6 * s, y + s, x - 3 * s, y + h - 1 - s], fill=C['mark'] + (A,))

def bar_C(img, x, y, g, k, m, alpha=1, s=1, t=0):
    """现版 v5：单条，右侧纯黑，重叠灰。"""
    A = round(255 * alpha); w, h = W * s, 6 * s; gl = glow(k, t); box = (x, y, x + w - 1, y + h - 1)
    halo(img, box, gl, s, A); d = ImageDraw.Draw(img); frame(d, box, k, gl, s, A)
    d.rectangle(box, fill=C['track'] + (round(A * .9),))
    gx, kx = round(w * g), round(w * (1 - k))
    for px in range(w):
        a, b = px < gx, px >= kx
        if a or b: d.line([x + px, y, x + px, y + h - 1], fill=(C['both'] if a and b else C['grow'] if a else (0, 0, 0)) + (A,))
    triangle(d, x + round(w * (1 - WILT)), y + h + s, k, s, A)
    if m: seed_dot(d, x, y, h, s, A)

def bar_D(img, x, y, g, k, m, alpha=1, s=1, t=0):
    """D 阴影覆盖：只有一条生长条；黑暗是从右边压过来的一层半透明黑，压到的生长变暗，不另起颜色。"""
    A = round(255 * alpha); w, h = W * s, 6 * s; gl = glow(k, t); box = (x, y, x + w - 1, y + h - 1)
    halo(img, box, gl, s, A); d = ImageDraw.Draw(img); frame(d, box, 0, 0, s, A)   # D/E：边框不变色，警示放在黑暗本身
    gx, kx = round(w * g), round(w * (1 - k))
    shade = C['warn'] if k >= WILT else mix((0, 0, 0), C['warn'], gl * .8)
    for px in range(w):
        base = C['grow'] if px < gx else C['track']
        if px >= kx: base = mix(mix(base, (0, 0, 0), .55), shade, .35 if k >= WILT else .35 * gl)   # 阴影：55% 黑，危险时泛红
        d.line([x + px, y, x + px, y + h - 1], fill=base + (A,))
    if 0 < kx < w:                                               # 阴影前沿：一道 1px 暗线，让边界清楚
        d.line([x + kx, y, x + kx, y + h - 1], fill=(0, 0, 0) + (A,), width=s)
    triangle(d, x + round(w * (1 - WILT)), y + h + s, k, s, A)
    if m: seed_dot(d, x, y, h, s, A)

def bar_E(img, x, y, g, k, m, alpha=1, s=1, t=0):
    """E 主条 + 黑暗细线：上面 4px 生长条；下面 2px 黑暗线，从左往右涨（像压力条），蔫线三角在细线下方。"""
    A = round(255 * alpha); w = W * s; gl = glow(k, t)
    gh, dh, gap = 4 * s, 2 * s, s
    box = (x, y, x + w - 1, y + gh + gap + dh - 1)
    halo(img, box, gl, s, A); d = ImageDraw.Draw(img); frame(d, box, 0, 0, s, A)
    d.rectangle([x, y, x + w - 1, y + gh - 1], fill=C['track'] + (A,))
    if g > 0: d.rectangle([x, y, x + round(w * g) - 1, y + gh - 1], fill=C['grow'] + (A,))
    yy = y + gh + gap
    d.rectangle([x, yy, x + w - 1, yy + dh - 1], fill=mix(C['track'], (255, 255, 255), .32) + (A,))  # 黑暗线的空槽略亮，黑色才显
    kc = C['warn'] if k >= WILT else mix((0, 0, 0), C['warn'], gl)
    if k > 0: d.rectangle([x, yy, x + round(w * k) - 1, yy + dh - 1], fill=kc + (A,))
    triangle(d, x + round(w * WILT), yy + dh + s, k, s, A)
    if m: seed_dot(d, x, y, gh, s, A)

VARIANTS = [('C 现版：单条，重叠灰', bar_C), ('D 阴影覆盖', bar_D), ('E 主条 + 黑暗细线', bar_E)]
rows = [('健康，正在长', .60, .00, 0), ('生长 50%，黑暗 20%', .50, .20, 0), ('生长 80%，黑暗 40%', .80, .40, 0),
        ('黑暗 62%：接近蔫线，闪红', .40, 56 / 90, 0), ('蔫（80%）', .45, .80, 0), ('快死（95%）', .25, .95, 0),
        ('母体，算结籽', .90, .30, 1)]
F = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 24); S = 6
def sheet(t):
    cw = W * S + 100
    im = Image.new('RGBA', (380 + cw * 3, 120 + 100 * len(rows)), (14, 22, 29, 255)); d = ImageDraw.Draw(im)
    for j, (name, _) in enumerate(VARIANTS):
        d.text((380 + j * cw, 30), name, font=F, fill=(239, 230, 210))
    for i, (txt, g, k, m) in enumerate(rows):
        y = 110 + i * 100
        ImageDraw.Draw(im).text((30, y), txt, font=F, fill=(239, 230, 210))
        for j, (_, fn) in enumerate(VARIANTS): fn(im, 400 + j * cw, y, g, k, m, 1, S, t)
    return im.convert('RGB')
sheet(PULSE / 2).save(ROOT + 'out/hpbar_v6_compare_states.png')
fs = [sheet(i / 15) for i in range(12)]
fs[0].save(ROOT + 'out/hpbar_v6_compare_states.gif', save_all=True, append_images=fs[1:], duration=67, loop=0)

plants = {'A1': (432, 127, .60, .00, 0, 1), 'B1': (537, 112, .30, .05, 1, 1), 'C2': (640, 164, .80, .40, 0, 0),
          'D2': (757, 214, .20, .55, 0, 0), 'C3': (640, 226, .50, .20, 0, 0), 'B3': (507, 262, .45, .80, 0, 0),
          'E3': (903, 282, .40, .66, 0, 0), 'D4': (792, 277, .90, .30, 1, 0), 'A4': (340, 377, .70, .10, 0, 0),
          'B5': (465, 411, .10, .50, 0, 0), 'E5': (992, 461, .25, .95, 0, 0)}
base = Image.open(ROOT + 'source/base_scene.png').convert('RGBA')
tiles = []
for name, fn in VARIANTS:
    img = base.copy()
    for cell, (x, y, g, k, m, lit) in plants.items(): fn(img, x - W // 2, y - 19, g, k, m, 1.0 if lit else .82, 1, PULSE / 2)
    z = img.crop((330, 90, 1010, 480)).resize((1020, 585), Image.NEAREST).convert('RGB')
    ImageDraw.Draw(z).text((14, 548), name, font=F, fill=(239, 230, 210)); tiles.append(z)
out = Image.new('RGB', (1020, 585 * 3 + 8), (0, 0, 0))
for i, z in enumerate(tiles): out.paste(z, (0, i * 589))
out.save(ROOT + 'out/hpbar_v6_compare_field.png')
print('ok')
