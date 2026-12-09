Use $imagegen (built-in image_gen tool only, no CLI/API fallback). This is a UI mockup task for a game.

Image 1 (attached) is the EDIT TARGET: a 1280x720 game screen. Keep everything already in it unchanged (the dome, the 5x5 soil pits, the plants, the light beam, all existing UI text and panels, colors, framing and resolution). Only ADD small status bars that float just above the top of each plant.

The existing UI style to match: flat, thin, precise; gold lines #D6B47C, cream text #EFE6D2, dark translucent navy panels, warning color #E0826B. No glow, no gradients, no fantasy ornaments, no icons other than those described.

Every bar group:
- Floats 6-10 px above the highest point of its plant, horizontally centered on the plant.
- Same screen size for near and far plants: about 46 px wide. Each bar is 4 px tall, 2 px gap between bars, 1 px dark outline (#0B0E14, 80% opacity) so it reads on any background. No numbers, no text.
- Plants inside the warm light beam (the two plants in row 1, columns A and B) show their bars at full brightness; all other bars at about 75% opacity.

Plants (cell: stage, growth fill, darkness), approximate top-of-plant screen point in brackets:
- A1 [432,127]: normal, growth 60%, darkness 0%
- B1 [537,112]: mother (largest plant with several orbs), growth 30%, darkness 5%
- C2 [640,164]: normal, growth 80%, darkness 40%
- D2 [757,214]: seedling, growth 20%, darkness 55%
- C3 [640,226]: normal, growth 50%, darkness 20%
- B3 [507,262]: wilted (brown drooping plant), growth 45%, darkness 80%
- E3 [903,282]: seedling, growth 40%, darkness 66%
- D4 [792,277]: mother, growth 90%, darkness 30%
- A4 [340,377]: seed, growth 70%, darkness 10%
- B5 [465,411]: normal, growth 10%, darkness 50%
- E5 [992,461]: wilted, growth 25%, darkness 95%
Mother plants get a tiny 4x4 px seed dot (cream) just left of the top bar, meaning the top bar now counts toward the next seed.

Generate THREE separate images, one image_gen edit call each, same plant states in all three:

Variant A, "two bars, darkness rises":
- Top bar: growth, gold #D6B47C fill from left on a dark empty track.
- Bottom bar: darkness, filling from left in cool blue-gray #8A94AA. A 1 px cream tick at 70% of the bar length (the wilt line).
- If darkness is past the tick (B3, E5): the whole bottom bar fill turns #E0826B and a tiny 3 px #E0826B triangle sits at the right end.

Variant B, "two bars, life remaining" (a classic health bar):
- Top bar: growth, gold #D6B47C fill from left.
- Bottom bar: life = 100% minus darkness. Fill from left in pale cream #EFE6D2 that SHRINKS as darkness rises (A1 almost full, E5 almost empty). A 1 px gold tick at 30% of the bar length.
- If life is below the tick (B3, E5): the remaining fill turns #E0826B.

Variant C, "one combined bar":
- A single 6 px tall bar, 46 px wide.
- Growth: gold fill from the left.
- Darkness: dark ink crosshatch pattern (#1A1E2A with lighter hatch lines) creeping in from the RIGHT end over the bar, its width = darkness %.
- If darkness is past 70% (B3, E5): the bar outline turns #E0826B.

Save the three results, unmodified, into the current working directory's out folder as hpbar_v1_A.png, hpbar_v1_B.png, hpbar_v1_C.png. Do not overwrite existing files and do not edit any other file. Finish by listing the saved paths and their pixel sizes.
