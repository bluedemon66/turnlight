Use $imagegen (built-in image_gen tool only, no CLI/API fallback) to generate UI mockup screenshots for a 2D game. Concept mockups of one in-game screen, not finished assets.

Image 1 (out/ui_v4_wilt.png) is the APPROVED base for the core: keep its camera (looking down about 40 degrees, mild perspective), the 4 x 4 sunken planting pits at about 50% of the screen width, the ink-and-hatching art style, the near-vertical warm (#FFD38A) beam from the top with NO visible lamp or fixture, the corner UI layout, UI style and fonts.

Theme of this round: the player is a scientist watching an experiment. The planting grid is inside a small sealed biosphere chamber with a domed glass top, standing on a lab desk at night. Medium strength: clearly an experiment at a glance, but still dark, quiet and a little lonely. Not a bright busy laboratory, no microscopes or glowing screens.

Build the surroundings in three layers, from the center out:
1. Culture bed: the pits are precisely cut, engineered, like a multi-well culture plate in stone. Small engraved coordinates along the edges: letters A B C D down the left side (one per row, A is the back row) and numbers 1 2 3 4 along the front edge (one per column). The flat rim around the pits is the chamber's base plate with neat seams.
2. Chamber wall and dome: a round metal base ring encloses the bed. Above it, the glass wall and the curved glass dome are mostly invisible, shown only by faint reflections and thin highlight edges where the beam catches them, a few etched measurement ticks on the glass, and one small paper label on the glass that reads 样本 01. Near the top of the frame, the faint curved edge of the dome is visible, and the beam passes through the dome glass with a small bright spot where it enters. The lamp itself is never shown.
3. Outside the chamber: an almost black lab desk. Only dim silhouettes at the edges and corners: a pair of tweezers, a closed notebook, a small glass beaker, a pencil. These sit roughly where the corner UI is, so the UI looks like it lies on the desk. Keep them very dark and low-contrast so the UI stays readable.

Game state and UI (Simplified Chinese, exactly these strings, crisp and legible):
- Plants: mature alfalfa in pits A1 and A2 (lit by the beam); a small healthy two-leaf seedling in B1, selected with a thin dashed warm outline; a seed in B2; other pits empty.
- Top-left: 第 1 关, 1:47 with a thin progress line about 60% full.
- Top-right: 生机 70 / 150 with a bar and a small target mark.
- Info card beside the seedling with a leader line: B1 · 幼苗 · 背光, 生长 18 / 120, 黑暗 41 / 90 (thin bars). It may look like a small specimen tag.
- Bottom-left: 种子 ×1. Bottom-right buttons: 暂停, 1×, 重来. Bottom center, faint: WASD 移光　Q / E 转向

Generate 2 separate variants, one image_gen call each, landscape 16:9 if supported (otherwise the widest landscape size). Keep everything above, change only:
A. Close framing: the chamber fills most of the screen; the base ring and the glass wall run just inside the screen edges; the desk shows only in the four corners.
B. Pulled back slightly: the whole round chamber with its dome outline is visible as an object on the desk, with a little more desk around it (still dark), field still at least 45% of screen width.

Afterwards copy the two results, unmodified, into ./out/ as ui_v5_lab_a.png and ui_v5_lab_b.png. Do not overwrite existing files, do not edit other files, do not post-process. Finish by listing the saved paths and their pixel sizes.
