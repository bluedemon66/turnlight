Use $imagegen (built-in image_gen tool only, no CLI/API fallback) to generate UI mockup screenshots for a 2D game. Concept mockups of in-game screens, not finished assets.

Attached images:
- Image 1 (out/ui_v4_wilt.png): APPROVED base for the art style, palette and corner UI. Keep its ink lines and hatching, the cool dark blue-gray stone, warm light only where lit, and the thin gold-line UI style and fonts. Do NOT keep its large empty floor or its crisp light shaft.
- Image 2 (ref/camera_ui_ref.png): reference ONLY for the idea of a surveillance-camera overlay (corner viewfinder brackets, small REC / CAM / DAY / timestamp text) and for column letters along the top and row numbers on the left. Do not copy its plants, its 6 x 6 grid or its layout.

Concept: the whole screen is the feed of a camera mounted INSIDE a small sealed domed chamber, looking down at the plants at about 40 degrees. The player must NOT see the laboratory directly. The room outside is only hinted at.

Scene (same in both images):
- Close framing: a 5 x 5 grid of sunken square planting pits fills most of the screen (about 70% of the width), with only a narrow band of the chamber's floor around it.
- Engraved coordinates: letters A B C D E along the back (top) edge, one per column; numbers 1 2 3 4 5 down the left edge, one per row (row 1 is the back row).
- The chamber's dome is made of separate triangular frosted-glass panels in thin metal frames (a geodesic dome), NOT one smooth glass bell. Near the top and side edges of the frame, the lower triangular panels and their metal struts are visible in perspective, close to the camera. The glass is frosted: whatever lies outside is only a soft blur.
- Light: the lamp is never visible. Light comes through the frosted panels as a soft, diffuse warm (#FFD38A) oval pool on the floor, covering exactly pits A1 and B1, with gentle falloff. No crisp god rays, no visible beam edges, no bright point at the top. Everything else is cool and dark.
- Plants (alfalfa style from Image 1): mature alfalfa in A1 and B1 (lit); a small two-leaf seedling in A2, selected with a thin dashed warm outline; a seed in B2; other pits empty.

Game UI (Simplified Chinese, exactly these strings, crisp and legible; thin gold lines, mostly transparent):
- Top-left: level label and 1:47 with a thin progress line.
- Top-right: 生机 and a bar with a small target mark.
- Info card beside the seedling with a leader line: A2 · 幼苗 · 背光, 生长 18 / 120, 黑暗 41 / 90. Neutral colors only, no red.
- Left edge, vertically centered: a small collapsed tab reading 实验日志 (vertical text), like a bookmark you could pull out.
- Bottom-left: 种子 ×1. Bottom-right buttons: 暂停, 1×, 重来. Bottom center, faint: WASD 移光　Q / E 转向
- Keep the game UI inside the camera's viewfinder brackets, and never over the lit pits or the plants.

Generate 2 separate images, one image_gen call each, landscape 16:9 if supported (otherwise the widest landscape size). Everything above stays identical; only the amount of clues changes:

1. Level 1 (few clues; the player does not yet know who is watching):
   - Level label 第 1 关; vitality 生机 70 / 150.
   - Camera overlay minimal and faint: only the four corner viewfinder brackets and a tiny blinking dot with REC. No camera number, no day counter.
   - Struts and frosted panels visible at the edges, condensation droplets on the nearest glass. Beyond the glass: only darkness. Nothing else.

2. Level 3 (more clues; the scientist has been revealed):
   - Level label 第 3 关; vitality 生机 140 / 210.
   - Full camera overlay, small monospace text: top-left above the level label CAM 02  ● REC; top-right above vitality DAY 003  00:42:16.
   - Extra clues at the edges: on the chamber's base rim a small vent grille and a thin pipe; a small worn label on one strut reading 样本 01; beyond the frosted glass, the blurred silhouette of a person standing and a faint cold glow of a distant screen, both very soft and dim.

Afterwards copy the two results, unmodified, into ./out/ as ui_v6_cam_level1.png and ui_v6_cam_level3.png. Do not overwrite existing files, do not edit other files, do not post-process. Finish by listing the saved paths and their pixel sizes.
