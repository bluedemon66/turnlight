Use $imagegen (built-in image_gen tool only, no CLI/API fallback) to generate UI mockup screenshots for a 2D game. Concept mockups of in-game screens, not finished assets.

Attached images:
- Image 1 (out/ui_v7_beam_still.png): APPROVED base. Keep exactly its camera (inside a domed chamber, looking down about 40 degrees), the 5 x 5 sunken pits with A-E / 1-5 coordinates, the triangular glass dome panels with metal struts and condensation, ink-and-hatching style, cool blue-gray palette, camera brackets with ● REC, the whole UI layout, text and style, and the plants (mature alfalfa in A1 and B1, seedling in A2 selected with its info card, seed in B2). Timer text stays neutral, never red.
- Image 2 (out/ui_v3_corners_b.png): reference ONLY for the light: a single clearly visible beam of warm light falling from the top of the frame onto exactly two pits, with visible rays and floating dust.

The one change: replace the diffuse glow with ONE clear beam of light.
- A single, clearly defined warm (#FFD38A) beam enters through one triangular glass panel near the top of the frame and falls almost straight down onto pits A1 and B1. Its outline is readable from the glass to the floor: a clean shaft with soft but clear edges, gentle visible rays and fine floating dust inside it.
- Where the beam passes through the glass panel, that panel has a small bright area. Do NOT show a lamp, bulb, fixture or a hard bright point; the source stays out of frame above the glass.
- The beam lands as a bright pool covering exactly A1 and B1; the plants there are warmly lit. Everything else stays cool and dark, with long thin strut shadows across the floor.
- The beam is the brightest and most readable element in the scene; the player should feel like an observer controlling a single beam.

Generate 2 separate images, one image_gen call each, landscape 16:9 if supported (otherwise the widest landscape size):
1. Still: as above. Save as ui_v8_beam_still.png.
2. Moving (a fraction of a second after the player pressed D twice): thin dashed warm outlines already mark the destination pits C1 and D1. The beam is caught midway, its pool centered on the border between B1 and C1, the beam slightly tilted toward the destination; A1 has fallen back into shadow, B1 is half lit. The bright area on the glass is crossing a metal strut between two panels. Save as ui_v8_beam_moving.png.

Afterwards copy the two results, unmodified, into ./out/ with the names above. Do not overwrite existing files, do not edit other files, do not post-process. Finish by listing the saved paths and their pixel sizes.
