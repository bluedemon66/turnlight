Use $imagegen (built-in image_gen tool only, no CLI/API fallback) to generate UI mockup screenshots for a 2D game. Concept mockups of in-game screens, not finished assets.

Attached images:
- Image 1 (out/ui_v6_cam_level1.png): APPROVED base. Keep exactly its camera (inside a domed chamber, looking down about 40 degrees), the 5 x 5 sunken pits with A-E / 1-5 coordinates, the triangular frosted-glass dome panels with metal struts and condensation, the ink-and-hatching style, the cool blue-gray palette, the camera viewfinder brackets with ● REC, and the whole UI layout, text and style.
- Image 2 (out/ui_v6_cam_level3.png): the same scene with more clues, for image 3 below.

Problem to solve: in Image 1 the light is only a pool on the floor, so the player does not feel they are controlling it. Make the light's source and movement readable WITHOUT ever showing the lamp.

Light design (all images):
- Above the field, the triangular frosted-glass panel that the lamp shines on glows as a soft warm (#FFD38A) halo on the glass. Only that spot of glass glows; the lamp behind it is never visible.
- From that glowing spot, a wide, soft, hazy warm light column descends through the humid air to the lit pits. Soft blurred edges, no crisp god rays, no sharp beam edges, gentle haze. (Crisp sharp beams are reserved for later in the game; do not draw them.)
- The metal struts of the dome cast long thin soft shadows across the floor, radiating away from the light.
- The lit pits are warm; everything else stays cool and dark.

UI fixes (all images): the timer 1:47 must be in the same neutral light color as the other UI text, NOT red. No red anywhere.

Generate 3 separate images, one image_gen call each, landscape 16:9 if supported (otherwise the widest landscape size):

1. Still (level 1): light resting on pits A1 and B1 exactly as described. Halo on the glass panel directly above A1-B1. Plants as in Image 1 (mature alfalfa in A1 and B1, seedling in A2 selected with info card, seed in B2). Save as ui_v7_beam_still.png.

2. Moving (level 1, same moment a fraction of a second after the player pressed D twice): the target pits C1 and D1 are already marked with a thin dashed warm outline (the destination). The light pool is caught midway, centered between B1 and C1, slightly smeared in the direction of travel; A1 is already falling back into shadow. The light column leans slightly toward the destination. On the dome, the glass halo is caught crossing a metal strut between two panels, half on each. Strut shadows on the floor are visibly skewed compared with image 1. Everything else identical to image 1, including the selected seedling and its card. Save as ui_v7_beam_moving.png.

3. Level 3 still: same as image 1 but with the level 3 UI and clues from Image 2 (第 3 关, 生机 140 / 210, CAM 02 ● REC, DAY 003 00:42:16, vent grille and pipe, 样本 01 label). Change one thing from Image 2: the person beyond the frosted glass must be MUCH vaguer, only a soft dark blur with no readable outline, clothing or face; the distant screen glow is only a faint cold smudge. Save as ui_v7_beam_level3.png.

Afterwards copy the three results, unmodified, into ./out/ with the names above. Do not overwrite existing files, do not edit other files, do not post-process. Finish by listing the saved paths and their pixel sizes.
