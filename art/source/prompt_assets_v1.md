Use $imagegen (built-in image_gen tool only, no CLI/API fallback) to generate game art assets. These are production textures and sprites for a Godot game, not mockups.

Attached image (style reference only): the approved mockup. Match its look: black ink outlines and hand-drawn hatching, flat muted color under the ink, cool dark blue-gray world, quiet and slightly lonely. Do NOT reproduce the mockup's composition, UI or text.

Generate 6 separate images, one image_gen call each. No text, no labels, no watermark, no frame, no UI in any of them.

1. floor_stone.png — square, seamlessly tileable texture, seen straight from above (orthographic, no perspective, no lighting direction). Dark blue-gray engineered stone base plate: large flat cut stone slabs with fine seams, subtle cracks, ink hatching. Low contrast, evenly lit, dark overall (average brightness about 25%). Edges must tile seamlessly.

2. soil.png — square, seamlessly tileable texture, straight from above, no perspective, evenly lit. Dark moist soil with small pebbles and crumbs, ink stippling and hatching. Dark brown-gray, low contrast. Edges must tile seamlessly.

3. glass_droplets.png — square, seamlessly tileable. Condensation droplets and a few short running streaks on glass, drawn as pale gray-white highlights ONLY, on a pure black (#000000) background. Black means clear glass (will be used as a brightness mask). Small and medium droplets, evenly spread, moderate density.

4. seedling.png — one small young plant sprite: a short stem with two rounded seed leaves (cotyledons) and a tiny third leaf starting, straight side view, upright, centered, the stem base at the bottom center of the canvas. Muted green leaves with ink outline and light hatching; a soft warm light tint (#ECCE96) on the upward-facing edges. Plant fills about 70% of the canvas height. Background: one flat solid #FF00FF, nothing else (no ground, no shadow).

5. seed.png — one seed lying on its side, oval, light tan with a darker seam line, ink outline and hatching, side view slightly from above, centered. Seed fills about 50% of the canvas width. Background: one flat solid #FF00FF, nothing else.

6. wilted_mature.png — the same kind of plant as the attached alfalfa reference (Image 2), but wilted: stems drooping and bending outward, leaves hanging down and slightly curled, flower clusters faded and hanging, colors grayer and duller. Same framing as Image 2: straight side view, whole plant, all stems meet at one narrow base at the bottom center, plant fills about 85% of the canvas height. Background: one flat solid #FF00FF, nothing else.

Use square canvases for all six (1024 x 1024 if supported).

Afterwards copy the six results, unmodified, into ./out/ with exactly the names above. Do not overwrite existing files, do not edit other files, do not post-process. Finish by listing the saved paths, their pixel sizes, and for 4-6 whether the background is solid #FF00FF.
