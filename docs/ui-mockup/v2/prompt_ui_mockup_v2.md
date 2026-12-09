Use $imagegen (built-in image_gen tool only, no CLI/API fallback) to generate UI mockup screenshots for a 2D game. This is a concept mockup of one in-game screen, not a finished asset.

Attached images:
- Image 1 (ref/atmosphere.png) is a FRAMEWORK AND MOOD REFERENCE ONLY: black ink outlines with hatching, dark blue-gray stone, one warm beam of light falling from above, a perspective grid of sunken square pits in a stone floor. Do NOT copy its cave walls, pillars, purple mist or white thorny plants.
- Image 2 (ref/alfalfa.png) is the plant art style. Plants in the mockup should look like this alfalfa.

The game: the player keeps plants alive in a dark place by moving a single beam of warm light with the keyboard. The beam always lights exactly two adjacent planting pits in the same row or column.

Scene (same in every variant):
- Camera: high front view looking down at about 55 degrees, with mild one-point perspective (near pits slightly larger than far pits). Not isometric, not a flat top-down map.
- Floor: dark blue-gray stone floor. In the center, a 4 x 4 grid of sunken square planting pits filled with dark soil. The stone floor continues beyond the grid and fades into darkness at the edges. Strong vignette.
- Light: a warm (#FFD38A) soft beam comes down from above, out of frame. NO lamp, no lantern, no light fixture, no visible ceiling hole. The beam lands as a warm glowing patch covering exactly the two leftmost pits of the back row (row 1, columns 1 and 2). Everything else stays cool and dark.
- Plants: a mature alfalfa plant in each of the two lit pits (warm light on their top edges). In row 2 column 1 (directly in front of the lit left pit, in shadow) a small two-leaf seedling, slightly gray and drooping; this seedling is selected, shown by a thin dashed light outline around its pit. In row 2 column 2 a seed just visible in the soil. All other pits empty.
- Style: hand-drawn black ink lines, hatching in shadows, flat muted color under the ink. Calm, quiet, a little lonely.

UI (all text in Simplified Chinese, exactly these strings; keep text crisp and legible):
- Level: 第 1 关
- Time left: 1:47 (with a thin progress line)
- Vitality vs target: 生机 70 / 150 (with a bar and a small mark at the target)
- Seeds: 种子 ×1
- Selected plant info: 幼苗 · 背光, 生长 18 / 120, 黑暗 41 / 90 (darkness is only a number and a thin bar, no special effect on screen)
- Buttons: 暂停, 1×, 重来
- Hint line, small and faint: WASD 移光　Q / E 转向
UI style: thin ink-drawn lines and small warm accents, mostly transparent; no heavy opaque panels, no glossy game-UI chrome, no icons from mobile games. The UI must never cover the lit pits or the plants. Keep the field the clear visual center.

Generate 3 separate variants, one image_gen call each, landscape 16:9 if supported (otherwise the widest landscape size). Keep the scene identical; change only the UI layout:
1. Corners: level and timer top-left, vitality top-right, seeds bottom-left, buttons bottom-right, plant info as a small floating card beside the selected seedling with a thin leader line.
2. Bottom band: all UI in one thin ink-ruled band along the bottom edge (level, timer, vitality, seeds, plant info, buttons from left to right); the whole upper part of the screen is free for the scene and the beam.
3. Field notes: a narrow column on the right like handwritten observation notes in ink on the dark background (not a paper panel): level, timer, vitality, seeds, then the selected plant's entry; buttons at the bottom of the column.

Afterwards copy the three results, unmodified, into ./out/ as ui_v2_corners.png, ui_v2_band.png, ui_v2_notes.png. Do not overwrite existing files, do not edit other files, do not post-process. Finish by listing the saved paths and their pixel sizes.
