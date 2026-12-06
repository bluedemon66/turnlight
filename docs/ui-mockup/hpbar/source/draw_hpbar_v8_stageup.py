# 升阶段 / 结籽时状态条的动画（D2 样式）。总长 0.45 秒，和植株的升阶段长高动作同步。
#  0.00–0.10  满：生长条填满后整段闪亮，条高略微弹起
#  0.10–0.45  换段：一道 2px 细亮线从条顶向上飘 6px 并淡出；真条从 0 扫到新阶段的余量（0.15 秒）
#  黑暗（阴影）全程不变：升阶段不改黑暗值
import importlib.util
from PIL import Image, ImageDraw, ImageFont

ROOT = 'C:/Users/admin/Desktop/落雪/turnlight/docs/ui-mockup/hpbar/'
spec = importlib.util.spec_from_file_location('v7', ROOT + 'source/draw_hpbar_v7.py')
v7 = importlib.util.module_from_spec(spec)
_save = Image.Image.save; Image.Image.save = lambda *a, **k: None
spec.loader.exec_module(v7); Image.Image.save = _save
W, C, mix, TIP, bar = v7.W, v7.C, v7.mix, v7.TIP, v7.bar_D2

FLASH, TOTAL, SWEEP, RISE = 0.10, 0.45, 0.15, 6      # 秒 / 秒 / 秒 / 像素

def ease(u): u = max(0.0, min(1.0, u)); return 1 - (1 - u) ** 3

def stage_up(img, x, y, k, carry, m, s, t, lit=True):
    """t：动画开始后的秒数（0~TOTAL）。carry：新阶段的余量比例。"""
    w, h = W * s, 6 * s
    if t < FLASH:                                            # 满 + 闪
        bar(img, x, y, 1.0, k, m, 1, s, 0, lit)
        u = t / FLASH; a = 1 - abs(2 * u - 1)                # 0→1→0
        lay = Image.new('RGBA', img.size); d = ImageDraw.Draw(lay)
        edge = round(w * (1 - k)) if k > 0 else w
        pop = round(s * a)                                   # 条高上下各弹 1px
        d.rectangle([x, y - pop, x + edge - 1, y + h - 1 + pop], fill=TIP + (round(230 * a),))
        if m:                                                # 母体：种子图标同时放大一下
            cx, cy = x - 5 * s, y + h // 2; r = round(3 * s * (1 + .6 * a))
            d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=C['mark'] + (round(255 * a),))
        img.alpha_composite(lay)
        return
    u = (t - FLASH) / (TOTAL - FLASH)
    g = carry * ease((t - FLASH) / SWEEP)                    # 新阶段的条从 0 扫到余量
    bar(img, x, y, g, k, m, 1, s, 0, lit)
    lay = Image.new('RGBA', img.size); d = ImageDraw.Draw(lay)   # 亮影：一道 2px 细亮线从条顶上飘并淡出
    edge = round(w * (1 - k)) if k > 0 else w
    dy = round(s + RISE * s * ease(u)); a = round(220 * (1 - u) ** 1.5)
    d.rectangle([x, y - dy - 2 * s, x + edge - 1, y - dy - 1], fill=TIP + (a,))
    img.alpha_composite(lay)

# 演示时间线：长到满（0.9 秒）→ 动画 0.45 秒 → 新阶段继续长（0.9 秒）
def timeline(t, g0, carry, speed=1.0):
    t = t * speed
    if t < 0.9: return ('grow', g0 + (1 - g0) * t / 0.9)
    if t < 0.9 + TOTAL: return ('anim', t - 0.9)
    return ('grow', carry + 0.25 * (t - 0.9 - TOTAL) / 0.9)
CASES = [('升阶段：受光，没有黑暗', 0.00, .70, .05, 0), ('升阶段：带 30% 黑暗', .30, .70, .05, 0), ('母体结籽', .20, .70, .02, 1)]
F = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 24); S = 6
def frame_at(t, slow):
    im = Image.new('RGBA', (900, 120 + 120 * len(CASES)), (14, 22, 29, 255)); d = ImageDraw.Draw(im)
    d.text((30, 24), f'升阶段 / 结籽动画（放大 6 倍{"，放慢 4 倍" if slow else ""}）', font=F, fill=(239, 230, 210))
    for i, (name, k, g0, carry, m) in enumerate(CASES):
        y = 120 + i * 120
        ImageDraw.Draw(im).text((30, y - 4), name, font=F, fill=(239, 230, 210))
        kind, v = timeline(t, g0, carry)
        if kind == 'grow': bar(im, 420, y, v, k, m, 1, S, 0, True)
        else: stage_up(im, 420, y, k, carry, m, S, v)
    return im.convert('RGB')
LOOP = 0.9 + TOTAL + 0.9
for slow, fps in ((False, 30), (True, 30)):
    n = round(LOOP * (4 if slow else 1) * fps)
    fr = [frame_at(i / fps / (4 if slow else 1), slow) for i in range(n)]
    fr[0].save(ROOT + f'out/hpbar_v8_stageup{"_slow" if slow else ""}.gif', save_all=True, append_images=fr[1:],
               duration=round(1000 / fps), loop=0)
# 关键帧条：给策划案用
keys = [(0.85, '长满前'), (0.9 + 0.05, '满：闪亮'), (0.9 + 0.16, '亮影上飘'), (0.9 + 0.30, '新阶段扫入'), (0.9 + TOTAL + 0.3, '继续生长')]
strip = Image.new('RGBA', (60 + 330 * len(keys), 330), (14, 22, 29, 255)); d = ImageDraw.Draw(strip)
for j, (t, lab) in enumerate(keys):
    kind, v = timeline(t, .70, .05); x = 60 + j * 330
    if kind == 'grow': bar(strip, x, 150, v, .30, 0, 1, S, 0, True)
    else: stage_up(strip, x, 150, .30, .05, 0, S, v)
    ImageDraw.Draw(strip).text((x, 40), f'{lab}', font=F, fill=(239, 230, 210))
    ImageDraw.Draw(strip).text((x, 250), f'{t - 0.9:+.2f} 秒' if kind == 'anim' or t > 0.9 else '', font=F, fill=(160, 160, 160))
strip.convert('RGB').save(ROOT + 'out/hpbar_v8_stageup_keys.png')
print('ok')
