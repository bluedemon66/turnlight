# 方案 C 第 2 版：单条，左金色生长、右黑暗往里吃，重叠处灰色，蔫线刻度。按数值精确画。
from PIL import Image, ImageDraw, ImageFont

ROOT = 'C:/Users/admin/Desktop/落雪/turnlight/docs/ui-mockup/hpbar/'
W, H = 46, 6                      # 条的屏幕尺寸，远近一样
WILT = 63 / 90                    # 蔫线：黑暗 63/90 = 70%，刻度在从右往左 70% 处
C = dict(track=(21, 25, 35), out=(11, 14, 20), grow=(214, 180, 124), dark=(66, 76, 104),
         both=(140, 137, 130), tick=(239, 230, 210), warn=(224, 130, 107))

def bar(d, x, y, g, k, mother=False, alpha=1.0, s=1):
    """在 (x,y) 画左上角为原点的条；g 生长比例，k 黑暗比例(=黑暗/90)，s 放大倍数。"""
    w, h = W * s, H * s
    def col(c): return c + (round(255 * alpha),)
    edge = C['warn'] if k >= WILT else C['out']
    d.rectangle([x - s, y - s, x + w - 1 + s, y + h - 1 + s], fill=col(edge))
    d.rectangle([x, y, x + w - 1, y + h - 1], fill=col(C['track']))
    gx, kx = round(w * g), round(w * (1 - k))          # 生长到 gx；黑暗从 kx 到右端
    for px in range(w):
        a, b = px < gx, px >= kx
        if a or b:
            c = C['both'] if a and b else C['grow'] if a else C['dark']
            d.line([x + px, y, x + px, y + h - 1], fill=col(c))
    tx = x + round(w * (1 - WILT))                     # 蔫线刻度：上下各伸出 2px
    d.line([tx, y - 2 * s, tx, y + h - 1 + 2 * s], fill=col(C['tick']), width=s)
    if mother:                                         # 母体：条左侧一个种子点，表示条在算结籽
        d.rectangle([x - 6 * s, y + s, x - 3 * s, y + h - 1 - s], fill=col(C['tick']))

# ---- 整屏 ----
plants = {  # 格：(植株顶端 x, y, 生长, 黑暗/90, 母体, 在光里)
    'A1': (432, 127, .60, .00, 0, 1), 'B1': (537, 112, .30, .05, 1, 1), 'C2': (640, 164, .80, .40, 0, 0),
    'D2': (757, 214, .20, .55, 0, 0), 'C3': (640, 226, .50, .20, 0, 0), 'B3': (507, 262, .45, .80, 0, 0),
    'E3': (903, 282, .40, .66, 0, 0), 'D4': (792, 277, .90, .30, 1, 0), 'A4': (340, 377, .70, .10, 0, 0),
    'B5': (465, 411, .10, .50, 0, 0), 'E5': (992, 461, .25, .95, 0, 0)}
img = Image.open(ROOT + 'source/base_scene.png').convert('RGBA')
lay = Image.new('RGBA', img.size); d = ImageDraw.Draw(lay)
for cell, (x, y, g, k, m, lit) in plants.items():
    bar(d, x - W // 2, y - 10 - H, g, k, m, 1.0 if lit else .78)
img.alpha_composite(lay); img.convert('RGB').save(ROOT + 'out/hpbar_v2_C.png')
z = img.crop((330, 90, 1050, 480)).resize((1440, 780), Image.NEAREST); z.save(ROOT + 'out/hpbar_v2_C_zoom.png')

# ---- 状态表（放大 6 倍）----
S = 6; F = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 26); f2 = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 20)
rows = [('健康，正在长', .60, .00, 0), ('生长 50%，黑暗 20%（不重叠）', .50, .20, 0),
        ('生长 80%，黑暗 40%（重叠成灰）', .80, .40, 0), ('黑暗快到蔫线（66%）', .40, .66, 0),
        ('蔫：越过刻度，边框变警示色', .45, .80, 0), ('快死（95%）', .25, .95, 0), ('母体：条在算结籽', .90, .30, 1)]
sheet = Image.new('RGBA', (1180, 90 + 92 * len(rows)), (23, 26, 34, 255)); d = ImageDraw.Draw(sheet)
d.text((40, 24), '方案 C v2 · 单条（实际 46×6 像素，此处放大 6 倍）', font=F, fill=C['tick'])
for i, (t, g, k, m) in enumerate(rows):
    y = 100 + i * 92
    bar(d, 80, y, g, k, m, 1.0, S)
    d.text((80 + W * S + 50, y + 2), t, font=F, fill=(239, 230, 210))
lx = 40; ly = sheet.height - 1
sheet.convert('RGB').save(ROOT + 'out/hpbar_v2_C_states.png')
print('ok')
