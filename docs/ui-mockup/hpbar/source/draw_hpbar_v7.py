# D2：在 D（阴影覆盖）基础上打磨。对比图左 D、右 D2。
import math, importlib.util
from PIL import Image, ImageDraw, ImageFont

ROOT = 'C:/Users/admin/Desktop/落雪/turnlight/docs/ui-mockup/hpbar/'
spec = importlib.util.spec_from_file_location('v6', ROOT + 'source/draw_hpbar_v6.py')
v6 = importlib.util.module_from_spec(spec)
_save = Image.Image.save; Image.Image.save = lambda *a, **k: None   # 导入 v6 时不重写它的输出
spec.loader.exec_module(v6); Image.Image.save = _save
W, WILT, NEAR, PULSE, C, mix, glow, halo, frame, triangle = (v6.W, v6.WILT, v6.NEAR, v6.PULSE, v6.C, v6.mix,
                                                             v6.glow, v6.halo, v6.frame, v6.triangle)
TRACK = (58, 69, 82)          # ① 空槽提亮一档 #3A4552：被阴影盖住的空槽和黑边框分得开
TIP = (255, 228, 172)         # ④ 受光时生长条前端的亮点
LIT_PULSE = 1.6               # 【新参数】亮点一次起伏 1.6 秒
FEATHER = 3                   # ② 阴影前沿柔化宽度（1 倍下 3px）

def bar_D2(img, x, y, g, k, m, alpha=1, s=1, t=0, lit=False, wilted=None):
    A = round(255 * alpha); w, h = W * s, 6 * s; gl = glow(k, t); box = (x, y, x + w - 1, y + h - 1)
    wilted = k >= WILT if wilted is None else wilted
    halo(img, box, gl, s, A); d = ImageDraw.Draw(img); frame(d, box, 0, 0, s, A)
    gx = round(w * g); edge = w * (1 - k)                       # 阴影前沿（可为小数）
    gold = mix(C['grow'], (150, 140, 120), .45) if wilted else C['grow']   # ⑤ 蔫：生长暂停，金色褪成旧金
    p = .5 - .5 * math.cos(2 * math.pi * t / LIT_PULSE)
    for px in range(w):
        col = gold if px < gx else TRACK
        i = gx - 1 - px                                           # ④ 在光里：生长条前端 2px 亮点慢慢起伏（先画，阴影会盖住它）
        if lit and not wilted and 0 <= i < 2 * s:
            col = mix(gold, TIP, (.45 + .55 * p) * (1 - i / (2 * s)))
        f = min(1.0, max(0.0, (px + .5 - edge) / (FEATHER * s) + .5)) if k > 0 else 0   # 阴影强度，前沿 3px 渐变
        col = mix(col, (0, 0, 0), .58 * f)
        if k > 0 and f > 0:
            red = 1.0 if wilted else gl
            near_edge = 1 - min(1.0, abs(px + .5 - edge) / (2 * s))   # ③ 危险时只有前沿发红，阴影本身不变红褐
            col = mix(col, C['warn'], red * near_edge * .9 + (.12 if wilted else 0) * f)
        d.line([x + px, y, x + px, y + h - 1], fill=col + (A,))
        if px < gx and not wilted:                                # ⑥ 金色上沿 1px 稍亮、下沿稍暗：有一点材质
            d.point((x + px, y), fill=mix(col, (255, 255, 255), .18) + (A,))
            d.point((x + px, y + h - 1), fill=mix(col, (0, 0, 0), .18) + (A,))        # 下沿暗
    triangle(d, x + round(w * (1 - WILT)), y + h + s, k, s, A)
    if m:                                                        # ⑦ 母体：小方点换成一颗种子形状
        cx, cy = x - 5 * s, y + h // 2
        d.ellipse([cx - 3 * s, cy - 3 * s, cx + 2 * s, cy + 3 * s], fill=C['ring'] + (A,))
        d.ellipse([cx - 2 * s, cy - 2 * s, cx + 1 * s, cy + 2 * s], fill=C['mark'] + (A,))

def bar_D(img, x, y, g, k, m, alpha=1, s=1, t=0, lit=False, wilted=None): v6.bar_D(img, x, y, g, k, m, alpha, s, t)

VARIANTS = [('D（上一版）', bar_D), ('D2（打磨后）', bar_D2)]
rows = [('在光里，正在长', .60, .00, 0, 1), ('不在光里', .60, .00, 0, 0), ('生长 50%，黑暗 20%', .50, .20, 0, 0),
        ('生长 80%，黑暗 40%', .80, .40, 0, 0), ('黑暗 62%：接近蔫线', .40, 56 / 90, 0, 0),
        ('蔫（80%）', .45, .80, 0, 0), ('快死（95%）', .25, .95, 0, 0), ('母体，算结籽', .90, .30, 1, 1)]
F = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 24); S = 6
def sheet(t):
    cw = W * S + 120
    im = Image.new('RGBA', (360 + cw * 2, 110 + 96 * len(rows)), (14, 22, 29, 255)); d = ImageDraw.Draw(im)
    for j, (name, _) in enumerate(VARIANTS): d.text((400 + j * cw, 28), name, font=F, fill=(239, 230, 210))
    for i, (txt, g, k, m, lit) in enumerate(rows):
        y = 100 + i * 96
        ImageDraw.Draw(im).text((30, y), txt, font=F, fill=(239, 230, 210))
        for j, (_, fn) in enumerate(VARIANTS): fn(im, 400 + j * cw, y, g, k, m, 1, S, t, bool(lit))
    return im.convert('RGB')
N = 24; step = 1.6 / N
sheet(PULSE / 2).save(ROOT + 'out/hpbar_v7_D2_states.png')
fs = [sheet(i * step) for i in range(N)]
fs[0].save(ROOT + 'out/hpbar_v7_D2_states.gif', save_all=True, append_images=fs[1:], duration=round(step * 1000), loop=0)

plants = {'A1': (432, 127, .60, .00, 0, 1), 'B1': (537, 112, .30, .05, 1, 1), 'C2': (640, 164, .80, .40, 0, 0),
          'D2': (757, 214, .20, .55, 0, 0), 'C3': (640, 226, .50, .20, 0, 0), 'B3': (507, 262, .45, .80, 0, 0),
          'E3': (903, 282, .40, .66, 0, 0), 'D4': (792, 277, .90, .30, 1, 0), 'A4': (340, 377, .70, .10, 0, 0),
          'B5': (465, 411, .10, .50, 0, 0), 'E5': (992, 461, .25, .95, 0, 0)}
base = Image.open(ROOT + 'source/base_scene.png').convert('RGBA')
def field(t, fn=bar_D2):
    img = base.copy()
    for cell, (x, y, g, k, m, lit) in plants.items(): fn(img, x - W // 2, y - 19, g, k, m, 1.0 if lit else .82, 1, t, bool(lit))
    return img
field(PULSE / 2).convert('RGB').save(ROOT + 'out/hpbar_v7_D2.png')
fz = [field(i * step).crop((330, 90, 1010, 480)).resize((1360, 780), Image.NEAREST).convert('RGB') for i in range(N)]
fz[0].save(ROOT + 'out/hpbar_v7_D2_zoom.gif', save_all=True, append_images=fz[1:], duration=round(step * 1000), loop=0)
fz[6].save(ROOT + 'out/hpbar_v7_D2_zoom.png')
print('ok')
