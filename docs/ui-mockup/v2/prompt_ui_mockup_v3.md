Use $imagegen (built-in image_gen tool only, no CLI/API fallback) to generate UI mockup screenshots for a 2D game. Concept mockup of one in-game screen, not a finished asset.

Attached images:
- Image 1 (out/ui_v2_corners.png) is the previous mockup. KEEP its UI layout, UI style, Chinese text, ink-and-hatching art style, stone pits and plants. This round only changes the composition and the light.
- Image 2 (ref/atmosphere.png) is a FRAMEWORK AND MOOD REFERENCE ONLY for the sense of empty space and the strong slanted light shaft. Do NOT copy its cave walls, pillars, purple mist or white thorny plants.

What to change compared with Image 1:
1. Smaller field, more empty space. The 4 x 4 grid of sunken planting pits must sit in the middle of the screen and take only about 50-55% of the screen width. Around it, a wide dark stone floor (same blue-gray flagstones, unplantable, some cracked) fading into deep darkness toward all screen edges. The scene should feel vast, quiet and a little lonely.
2. A clearly visible slanted light shaft. A warm (#FFD38A) beam comes from above, out of frame at the top, and descends diagonally across the screen with soft visible rays and floating dust, landing on the two leftmost pits of the back row. NO lamp, no lantern, no fixture, no visible ceiling hole. Where it lands, the warm light also spills softly onto the surrounding stone rims, then falls off quickly. Everything else stays cool and dark.
3. Same plants as Image 1: mature alfalfa in the two lit pits; in row 2 column 1 a small two-leaf seedling, selected with a thin dashed warm outline around its pit; in row 2 column 2 a seed in the soil; other pits empty.

UI (same layout as Image 1, Simplified Chinese, exactly these strings, crisp and legible):
- Top-left: 第 1 关, then 1:47 with a thin progress line.
- Top-right: 生机 70 / 150 with a bar and a small target mark.
- Plant info card floating beside the selected seedling with a thin leader line: 幼苗 · 背光, 生长 18 / 120, 黑暗 41 / 90 (each with a thin bar). The card must not cover any pit, plant or the light.
- Bottom-left: 种子 ×1 with a small seed icon.
- Bottom-right buttons: 暂停, 1×, 重来.
- Bottom center, small and faint: WASD 移光　Q / E 转向
- Since the field is now smaller, UI sits on the dark empty floor and never overlaps the grid.

Generate 2 separate variants, one image_gen call each, landscape 16:9 if supported (otherwise the widest landscape size). Keep everything the same except:
A. Camera as in Image 1 (looking down about 55 degrees); the light shaft enters from the upper left.
B. Camera slightly lower (about 40 degrees), so the floor recedes more and far pits are noticeably smaller; the light shaft comes almost straight down from the top center, slightly slanted.

Afterwards copy the two results, unmodified, into ./out/ as ui_v3_corners_a.png and ui_v3_corners_b.png. Do not overwrite existing files, do not edit other files, do not post-process. Finish by listing the saved paths and their pixel sizes.
