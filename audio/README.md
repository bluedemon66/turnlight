# 音频

编号和《音效》策划案 1.3 的音效清单一致；SoundDirector 按 `sfx/<编号>.ogg`、`music/stage<阶段>.mp3` 找文件，缺文件就不出声。换素材时直接替换同名文件。

- `music/`：《配乐库》选定的三首（爱给网，CC 协议可商用）。stage1 星海沉浮（第 1～6 关），stage2 急促钢琴（第 7～9 关），stage3 充满希望（第 10 关）。
- `sfx/`：每个音效先放了候选 a（全部候选见上一级目录外的 `落雪/音效素材/素材说明.md`），统一转成 ogg。L2 没有自己的文件：用 L1，音高 1.1 倍、+2 dB（SoundDirector 的 Aliases）。
  - 2026-11-29 按试玩反馈和 3.4 修改（「裁剪」= 从原文件截一段、结尾淡出，时长写在括号里）。
  - Kenney：CC0。Mixkit：Mixkit Sound Effects Free License（可商用、可用于游戏，不能单独再分发素材）。

| 编号 | 来源 | 原名 |
| --- | --- | --- |
| A1 | — | 已删（11-28，底噪太吵） |
| A2 | Kenney interface-sounds | glass_001 |
| A3 | Mixkit | Futuristic technology room ambience（A1 候选 b）：截 24 秒、低通 420 Hz、首尾 1.5 秒淡入淡出，做第 7 天起的循环；音量在 camera-levels.json `interface.roomLoopDb` |
| A3b | Mixkit | Water drop splashes in cave（原来的 A3，2 秒）：A3 响着时每 15～30 秒随机一次 |
| B1 | Kenney interface-sounds | switch_002（同 B2）：裁剪（0.12 秒），−6 dB |
| B2 | Kenney interface-sounds | switch_002：裁剪（0.14 秒） |
| B3 | Kenney interface-sounds | error_004（候选 b）：0.10 秒，−8 dB |
| B4 | — | 已删（11-28，底噪太吵） |
| C1 | Mixkit | Magic sparkle touch |
| C2 | Mixkit | Sparkling fairy glow |
| C3 | Mixkit | Lose fairy shine |
| C4 | Mixkit | Fairy magic sparkle |
| C5 | Mixkit | Dry leaves rustling |
| C6 | Mixkit | Sand swish |
| D1 | Kenney rpg-audio | handleSmallLeather（候选 b）：裁剪（0.15 秒） |
| D2 | Kenney impact-sounds | footstep_grass_000 |
| D3 | Mixkit | Digging in the garden：只留第一下，裁剪（0.18 秒） |
| D4 | Kenney interface-sounds | error_006 |
| D5 | Mixkit | Hard pop click |
| D6 | Kenney rpg-audio | cloth1 |
| D7 | Kenney rpg-audio | metalClick |
| D8 | Mixkit | Garden shovel stab |
| D9 | Mixkit | Twig breaking |
| E1 | Mixkit | Classic camera click |
| E2 | Kenney interface-sounds | toggle_001 |
| E3 | Mixkit | Watch clock knob spin |
| E4 | Mixkit | Clock ticker single |
| E5 | Mixkit | Game level completed |
| E6 | Mixkit | Losing piano |
| E7 | Mixkit | Fast tape rewind cinematic transition：裁剪（0.35 秒），实验期重来 |
| E7b | Mixkit | Transition windy swoosh（G3 候选 b）：裁剪（0.36 秒），第 7 天起重来 |
| F1 | Kenney interface-sounds | click_002 |
| F2 | Mixkit | Page turn single |
| F3 | Kenney interface-sounds | close_001 |
| F4 | Mixkit | Short pencil writing |
| F5 | Mixkit | Falling on tree leaves |
| G1 | Mixkit | Steam swoosh |
| G2 | Mixkit | Wind cold interior |
| G3 | Mixkit | Ending wind swoosh |
| H1 | Mixkit | Wind chimes |
| H2 | Mixkit | Futuristic electronic engine fail：裁剪（3.5 秒，最后 1.2 秒淡出） |
| H3 | Mixkit | Digital signal interference |
| J1 | Mixkit | Relaxing bell chime |
| J2 | Kenney interface-sounds | pluck_001 |
| J3 | Mixkit | Fairy sparkle whoosh |
| J4 | Mixkit | Heal soft water spell |
| J5 | Mixkit | Slow creaking floorboard |
| K1 | Mixkit | Glass hitting a metal |
| K2 | Mixkit | Tree branch brake |
| K3 | Mixkit | Glass break with hammer thud |
| K4 | Mixkit | Magical light transition |
| L1 | Mixkit | Creaky wooden scrap |
| L3 | Mixkit | Ship hull creak |
| L4 | Mixkit | 拼接（7.0 秒）：Collapsing structure 前 3.4 秒 → Factory metal hard hit 前 1.0 秒 → K4（Magical light transition）前 3 秒作光铺满的长音，段间 0.2 秒交叉淡化 |
| L5 | Mixkit | Futuristic Sci Fi computer ambience |
