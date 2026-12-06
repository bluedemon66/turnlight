# 方案 C 第 4 版：逻辑同第 3 版，配色按 OKLab 感知明度重排（底槽 < 黑暗 < 重叠 < 警示 < 生长）。
import math
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = 'C:/Users/admin/Desktop/落雪/turnlight/docs/ui-mockup/hpbar/'
W, H = 46, 6
WILT = 63 / 90            # 蔫线 63
NEAR = 54 / 90            # 【新参数，待确认】黑暗 ≥ 54 开始闪：常规阶段背光约 2.4 秒后蔫
PULSE = 0.8               # 【新参数，待确认】闪一次 0.8 秒
HEX = dict(track='#0B0E15', ring='#535864', grow='#E5B568', both='#7E7A73', dark='#364868',
           warn='#E25947', mark='#B7A992')   # OKLab L: 底槽 .16 / 描边 .46 / 生长 .80 / 重叠 .58 / 黑暗 .40 / 警示 .64 / 标记 .74
C = {k: tuple(int(v[i:i + 2], 16) for i in (1, 3, 5)) for k, v in HEX.items()}

def glow_strength(k, t):
    """0~1：接近蔫线时随时间起伏，越线后不闪（边框常亮警示色）。"""
    if k < NEAR or k >= WILT: return 0.0
    return 0.5 - 0.5 * math.cos(2 * math.pi * t / PULSE)

def bar(img, x, y, g, k, mother=False, alpha=1.0, s=1, t=0.0):
    w, h = W * s, H * s
    A = round(255 * alpha)
    gl = glow_strength(k, t)
    if gl > 0:                                         # 红光：条外一圈柔光，很淡
        halo = Image.new('RGBA', img.size); hd = ImageDraw.Draw(halo)
        hd.rectangle([x - 2 * s, y - 2 * s, x + w + 1 + 2 * s, y + h + 1 + 2 * s], fill=C['warn'] + (round(120 * gl * alpha),))
        img.alpha_composite(halo.filter(ImageFilter.GaussianBlur(2.5 * s)))
    d = ImageDraw.Draw(img)
    if k >= WILT: edge, ea = C['warn'], A
    else:
        edge = tuple(round(a + (b - a) * gl) for a, b in zip(C['ring'], C['warn'])); ea = round(A * (.35 + .65 * gl))
    d.rectangle([x - s, y - s, x + w - 1 + s, y + h - 1 + s], fill=edge + (ea,))
    d.rectangle([x, y, x + w - 1, y + h - 1], fill=C['track'] + (round(A * .92),))
    gx, kx = round(w * g), round(w * (1 - k))
    for px in range(w):
        a, b = px < gx, px >= kx
        if a or b:
            c = C['both'] if a and b else C['grow'] if a else C['dark']
            d.line([x + px, y, x + px, y + h - 1], fill=c + (A,))
    tx = x + round(w * (1 - WILT))                     # 条下方的小三角，尖朝上指着蔫线
    ty = y + h + s
    tri = C['warn'] if k >= NEAR else C['mark']
    d.polygon([(tx, ty - s), (tx - 4 * s, ty + 3 * s + s // 2), (tx + 4 * s, ty + 3 * s + s // 2)], fill=C['track'] + (A,))
    d.polygon([(tx, ty), (tx - 3 * s, ty + 3 * s), (tx + 3 * s, ty + 3 * s)], fill=tri + (A,))
    if mother:
        d.rectangle([x - 7 * s, y, x - 2 * s, y + h - 1], fill=C['track'] + (A,))
        d.rectangle([x - 6 * s, y + s, x - 3 * s, y + h - 1 - s], fill=C['mark'] + (A,))

plants = {'A1': (432, 127, .60, .00, 0, 1), 'B1': (537, 112, .30, .05, 1, 1), 'C2': (640, 164, .80, .40, 0, 0),
          'D2': (757, 214, .20, .55, 0, 0), 'C3': (640, 226, .50, .20, 0, 0), 'B3': (507, 262, .45, .80, 0, 0),
          'E3': (903, 282, .40, .66, 0, 0), 'D4': (792, 277, .90, .30, 1, 0), 'A4': (340, 377, .70, .10, 0, 0),
          'B5': (465, 411, .10, .50, 0, 0), 'E5': (992, 461, .25, .95, 0, 0)}
base = Image.open(ROOT + 'source/base_scene.png').convert('RGBA')

def scene(t):
    img = base.copy()
    for cell, (x, y, g, k, m, lit) in plants.items():
        bar(img, x - W // 2, y - 13 - H, g, k, m, 1.0 if lit else .78, 1, t)
    return img

still = scene(PULSE / 2); still.convert('RGB').save(ROOT + 'out/hpbar_v4_C.png')
still.crop((330, 90, 1050, 480)).resize((1440, 780), Image.NEAREST).convert('RGB').save(ROOT + 'out/hpbar_v4_C_zoom.png')
frames = [scene(i / 15).crop((330, 90, 1050, 480)).resize((1440, 780), Image.NEAREST).convert('RGB') for i in range(12)]
frames[0].save(ROOT + 'out/hpbar_v4_C_zoom.gif', save_all=True, append_images=frames[1:], duration=67, loop=0)

F = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 26)
rows = [('健康，正在长', .60, .00, 0), ('生长 50%，黑暗 20%', .50, .20, 0), ('生长 80%，黑暗 40%（重叠成灰）', .80, .40, 0),
        ('黑暗 62%（56/90）：接近蔫线，闪红光', .40, 56 / 90, 0), ('蔫：越过三角，边框常亮警示色', .45, .80, 0),
        ('快死（95%）', .25, .95, 0), ('母体：条在算结籽', .90, .30, 1)]
S = 6
def sheet(t):
    BG = [((14, 22, 29), '石板'), ((22, 16, 14), '土坑'), ((178, 135, 90), '光里')]
    cw = W * S + 90
    im = Image.new('RGBA', (60 + cw * 3 + 560, 130 + 104 * len(rows)), (23, 26, 34, 255)); d = ImageDraw.Draw(im)
    d.text((40, 20), '方案 C v4 · 单条（实际 46×6 像素，此处放大 6 倍）', font=F, fill=(239, 230, 210))
    for j, (col, name) in enumerate(BG):
        d.rectangle([40 + j * cw, 70, 40 + (j + 1) * cw - 10, im.height - 20], fill=col + (255,))
        d.text((60 + j * cw, 76), name, font=F, fill=(239, 230, 210) if j < 2 else (30, 24, 18))
    for i, (txt, g, k, m) in enumerate(rows):
        y = 140 + i * 104
        for j in range(3): bar(im, 85 + j * cw, y, g, k, m, 1.0, S, t)
        ImageDraw.Draw(im).text((60 + cw * 3, y + 2), txt, font=F, fill=(239, 230, 210))
    return im
sheet(PULSE / 2).convert('RGB').save(ROOT + 'out/hpbar_v4_C_states.png')
fs = [sheet(i / 15).convert('RGB') for i in range(12)]
fs[0].save(ROOT + 'out/hpbar_v4_C_states.gif', save_all=True, append_images=fs[1:], duration=67, loop=0)
print('ok')
