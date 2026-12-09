Use $imagegen (built-in image_gen tool only, no CLI/API fallback) to generate UI mockup screenshots for a 2D game. Concept mockups of in-game screens, not finished assets.

Image 1 (out/ui_v3_corners_b.png) is the APPROVED base design. Keep exactly: its camera angle (looking down about 40 degrees, far pits smaller), the stone floor and sunken pits, the ink-and-hatching art style, the near-vertical warm beam from the top with no visible lamp or fixture, the corner UI layout, UI style, fonts and colors.

One change for all images: make the 4 x 4 field slightly smaller, about 50% of the screen width, centered, with more empty dark stone floor around it fading into darkness.

All text in Simplified Chinese, exactly the strings given, crisp and legible. Darkness is only a number and a thin bar; no mist, no special darkness effect on the plants.

Generate 3 separate images, one image_gen call each, landscape 16:9 if supported (otherwise the widest landscape size):

1. Sowing (start of level, timer not running yet)
   - Field: all 16 pits empty. The beam lands on two adjacent pits in the middle of the back row (columns 2 and 3).
   - The bottom-left seed control is active: highlighted with a warm outline and reads 已选 种子 ×3.
   - The empty pit in row 2 column 2 shows a faint translucent ghost seed and a dashed warm outline (placement preview).
   - Top-left: 第 1 关 and 3:00 with a full progress line. Top-right: 生机 0 / 150.
   - No plant info card. Bottom center hint, small: 点空坑播种　第一颗种子落地开始计时
   - Bottom-right buttons: 开始, 1×, 重来.

2. Wilted plant and low time
   - Field: same plants as Image 1 (two mature alfalfa in the lit pits, back row columns 1 and 2; seed in row 2 column 2), but the seedling in row 2 column 1 is now selected and wilted: slightly drooping, a little grayer (subtle).
   - Plant info card beside it with leader line: 幼苗 · 打蔫, a small line 生机减半　停止生长, 生长 18 / 120, 黑暗 70 / 90. Use a muted warm red accent for the 打蔫 tag and the darkness number only.
   - Top-left time 0:12 shown in the same muted warm red, progress line almost empty. Top-right: 生机 105 / 150.
   - Bottom-left 种子 ×0 (dimmed). Bottom-right: 暂停, 2× (active), 重来. Hint: WASD 移光　Q / E 转向

3. Level result (time is up, level passed)
   - Same field as Image 1 but the seedling is now a mature alfalfa as well; the beam still on the back row.
   - The scene behind is slightly dimmed. A centered result card in the same thin ink-line style (not a heavy panel): title 第 1 关　通过, line 生机 160 / 目标 150, a small line 下一关保留植株，黑暗清零，补 1 颗种子, two buttons 进入第 2 关 (primary, warm) and 重来本关.
   - Corner UI stays visible but dimmed: 第 1 关, 0:00, 生机 160 / 150.

Afterwards copy the three results, unmodified, into ./out/ as ui_v4_sowing.png, ui_v4_wilt.png, ui_v4_result.png. Do not overwrite existing files, do not edit other files, do not post-process. Finish by listing the saved paths and their pixel sizes.
