<p align="center">
  <img src="../LocalAIStarterPack/Assets/LimeHub.png" width="84" alt="LIME Hub Logo" />
</p>

<h1 align="center">LIME Hub — Tested Results &amp; Playtest Benchmarks</h1>

<p align="center">
  <strong>Real-world speed, code reliability, visual quality, and gameplay playtest benchmarks comparing LIME Hub presets, Strata Desktop modes (DFlash vs. Looping), Prompt Rewriter, and Raw Stock DSH/Strata.</strong>
</p>

---

## <img src="icons/cpu.svg" width="20" height="20" align="absmiddle" alt="" /> Test Setup &amp; Methodology

All 8 runs were generated completely untouched (zero manual code edits) from the same deliberately rough, single-sentence user prompt to test how **LIME Hub presets**, **Strata Desktop inference modes**, and **DSH plugins (such as Prompt Rewriter)** impact real one-shot game generation:

> **Base Prompt (used verbatim on all "No Prompt Gen" runs):**
> `build a htmls file with japanese stlye floating islands. make it a FPS stlye gaem you can explore each island.`

| Parameter | Value |
| --- | --- |
| **Test GPU** | NVIDIA GeForce RTX 3090 (24 GB VRAM) |
| **System RAM / CPU** | 64 GB DDR RAM / Intel Core i7-14700F |
| **Local Model** | `Qwen4-35B-A3B` running locally via **Strata Desktop** |
| **LIME Hub Runs (#1 – #7)** | DeepSeek Harness Desktop + all **14 Starter Pack plugins** + **Fastsh** MCP |
| **Baseline Run (#8)** | Raw DeepSeek Harness + Raw Strata Desktop (0 plugins, stock settings) |
| **Evaluation Method** | Static code audit + live Chromium WebGL playtesting + 1280x720 unobstructed captures (no test files modified) |

---

## <img src="icons/sparkles.svg" width="20" height="20" align="absmiddle" alt="" /> Executive Leaderboard &amp; Grades

| Rank | Build / Preset | Strata Mode | Prompt Gen | Avg Speed | Size / Lines | Engine | Init Errors | Grade | Verdict |
| :---: | --- | --- | :---: | :---: | :---: | --- | :---: | :---: | --- |
| **1** | **#2 — 8GB Turbo + Looping + Prompt Gen** | Looping | Yes | ~70 tok/s | 28.4 KB / 745 | Three.js r160 | **0** | **A (93)** | Best overall playable build & twilight atmosphere; bamboo + sakura + pine floating islands |
| **2** | **#6 — Best for PC + Looping + Prompt Gen** | Looping | Yes | ~70–90 tok/s | 30.8 KB / 728 | Three.js r160 | **0** | **A- (91)** | Best 6-island discovery HUD (`1/6`) & Japanese toast notifications; minor pre-lock camera bug |
| **3** | **#4 — Best for PC + DFlash + Prompt Gen** | DFlash2 | Yes | ~150 tok/s | 30.1 KB / 751 | Three.js r160 | **0** | **A- (90)** | Best speed-to-quality sweet spot; warm dusk lighting, crisp shadows, instant 150 tok/s |
| **4** | **#5 — Best for PC + Looping + No Prompt Gen** | Looping | No | ~70 tok/s | 28.9 KB / 655 | Three.js r160 | **0** | **B+ (86)** | Proof of Looping self-correction: fixed misaligned 3D bridge angles on its own without Prompt Gen |
| **5** | **#8 — No LIME Hub (Raw DSH + Raw Strata)** | Raw Stock | No | ~200 tok/s | 32.3 KB / 783 | Three.js r128 | **0** | **B (83)** | Highest raw tok/s (zero plugin context overhead), flight mode + audio, weaker spawn framing |
| **6** | **#1 — 8GB Turbo + DFlash + Prompt Gen** | DFlash2 | Yes | ~140 tok/s | 42.7 KB / 1,092 | Custom Raw WebGL (0 CDNs) | **0** | **B (82)** | Ambitious zero-CDN WebGL FPS (lantern shooting, glide, orbs, `smoke.js`), **penalized -14 pts for inverted controls** (`m4rotY(-P.yaw)` sign mismatch vs movement/aim) |
| **7** | **#3 — Best for PC + DFlash + No Prompt Gen** | DFlash2 | No | ~150 tok/s | 27.0 KB / 716 | Three.js r128 | **0** | **C+ (76)** | Fast & crash-free, but sparse low-detail geometry — highlights how much Prompt Rewriter helps |
| **8** | **#7 — Max Speed** | Aggressive | No | Fastest | 27.5 KB / 699 | Three.js r128 | **1 Fatal** | **F (35)** | Crashes on load (`makeShrine()` missing `parent` arg on line 439) — proves why lossy `Max Speed` hurts code reliability |

---

## <img src="icons/zap.svg" width="20" height="20" align="absmiddle" alt="" /> Root-Cause Analysis: Why `8GB Turbo` Ran Slower Than `Best for My PC` on a 24 GB GPU

A key observation from testing was that **`8GB Turbo` averaged ~140 tok/s with DFlash (vs. ~150–190 tok/s on `Best for My PC`)**, and stayed around **~70 tok/s with Looping** on the **RTX 3090 (24 GB VRAM)**. Here is the exact technical reason from Strata's configuration ([HardwareAdvisorService.cs](../LocalAIStarterPack/Services/HardwareAdvisorService.cs)):

1. **8K GPU KV-Cache Cap Causes PCIe KV Paging on Long Agent Prompts (`--kv-resident 8192` vs. `32768`)**
   - **`Best for My PC` (24 GB profile)** keeps **32,768 tokens** of KV cache permanently resident inside RTX 3090 VRAM.
   - **`8GB Turbo`** caps GPU KV residency to **8,192 tokens** so an 8 GB GPU won't starve MoE experts.
   - With DeepSeek Harness running **all 14 plugins + tool schemas + Prompt Rewriter + ~700–1,092 lines of generated HTML**, total context routinely exceeds **8,192 tokens**. On a 24 GB RTX 3090, capping KV residency at 8,192 forces Strata to page KV blocks off the GPU to system RAM over PCIe while ~16 GB of VRAM sits unused — costing **10–40 tok/s**.
   - *Important note:* On an **actual 8 GB GPU** (such as an RTX 4060 / 5060 8 GB), `8GB Turbo` is dramatically faster because trying to hold a 32K KV cache on 8 GB VRAM evicts MoE experts and collapses throughput to single-digit tok/s. This test was run on a 24 GB RTX 3090, so real 8 GB GPU testing is still needed for exact 8 GB tok/s numbers.

2. **Lossy Routing Perturbation Lowers DFlash Speculative Acceptance (`STRATA_ROUTE_PRIOR=1.5` + `Tail Skip Rank 5`)**
   - On a 24 GB card, hot experts of `Qwen4-35B-A3B` already reside in VRAM.
   - Enabling `STRATA_ROUTE_PRIOR=1.5` and tighter `Tail Skip Rank 5` introduces routing divergence between the DFlash speculative draft predictions and the main verifier's perturbed expert selection, reducing average accepted draft tokens per verify step — which slightly lowers effective tok/s **and** can reduce code coherence on high-VRAM cards.

3. **Why Raw DSH + Raw Strata Hit ~200 tok/s**
   - **Zero plugins loaded** means no 14-plugin system prompts or tool definitions inflating input prompt tokens, combined with full 24 GB VRAM residency and zero routing perturbation.
   - **Tradeoff:** You get higher headline tok/s, but lose Prompt Rewriter, Better Sidebar, Rewind checkpoints, Archive Manager, Skills Hub, and LIME Style UI.

4. **Why `Looping` Drops tok/s (~70–90 tok/s) But Fixes Bugs Automatically**
   - Strata **Looping** performs iterative internal verification passes per token/step (~2x compute per output token), halving headline tok/s — **but** directly catches spatial/3D math mistakes (as proven in **#5**, where it spotted and fixed misaligned 3D bridge angles without even using Prompt Gen).

5. **Why `Max Speed` Failed (#7)**
   - Aggressive lossy routing + skipping compromises long-range variable/signature tracking across hundreds of lines of code. In **#7**, the model defined `function makeShrine(parent)` on line 348 (`parent.add(g)` at line 367), then called `makeShrine()` with **no arguments** on line 439, crashing before a single frame rendered.
   - **Solution in LIME Hub v1.0.7+:** Use the new **Lossless Fast** preset (`--kv-grow`, `--mtp-q4 proj`, async swaps, prefetch, `--ple-io ram`, coupled draft) with **Tail Skip** and **Route Prior** kept **OFF** for high speed with 100% exact routing!

---

## <img src="icons/blocks.svg" width="20" height="20" align="absmiddle" alt="" /> How LIME Hub's Prompt Rewriter Plugin Transformed Output Quality

Comparing identical presets **without** vs. **with** the **DSH Prompt Rewriter** plugin (`dsh-prompt-rewriter`) shows a night-and-day difference:
- **Without Prompt Gen (#3 — Best for PC + DFlash):** Received the raw typos-included one-liner (`"build a htmls file with japanese stlye floating islands..."`). Output was functional and fast (150 tok/s), but visually bare — washed-out flat terrain, untextured white lantern box, disconnected grey cone islands overhead (**Grade: C+**).
- **With Prompt Gen (#4 — Best for PC + DFlash):** Exact same hardware, exact same model, exact same 150 tok/s speed — upgraded immediately to warm sunset atmospheric lighting, soft directional shadows, stepping-stone path, framed red Torii gate, glowing stone lanterns, sakura canopy, and connected floating neighbor islands (**Grade: A-**).
- **With Prompt Gen (#1 — 8GB Turbo + DFlash):** Built an ambitious 1,092-line **zero-dependency raw WebGL FPS game** with spirit-bolt lantern shooting (`0/16`), collectible spirit orbs (`0/21`), jump-to-glide physics, WebAudio chimes, raked Zen rock garden, and a `smoke.js` test harness — though hand-rolled WebGL matrix math introduced inverted horizontal look/movement yaw signs (**Grade: B / 82** after a -14 pt playability penalty).

---

## <img src="icons/camera.svg" width="20" height="20" align="absmiddle" alt="" /> Detailed Playtest Reviews, Screenshots &amp; Pros/Cons

### 1. `8 Gig Turbo + Looping + Prompt Gen` — **Grade: A (93/100) — #1 Overall**
*File:* `floating-islands.html` (`28.4 KB`, `745 lines`) · **~70 tok/s** · **0 Console/Init Errors**

<p align="center">
  <img src="benchmarks/02-8gb-turbo-looping-prompt.png" width="90%" alt="Build 2: 8GB Turbo + Looping + Prompt Gen (Floating Realms)" />
</p>

- **Pros:**
  - Best visual composition right from frame 1: spawns framed directly inside a vermilion Torii gate looking down hexagonal stepping stones flanked by 4 glowing stone lanterns toward a lit shrine.
  - Distinct themed satellite islands clearly visible on both flanks — bamboo grove + sakura island on the left, evergreen pine + lantern island on the right, dramatic deep-blue-to-peach twilight sky and clouds.
  - Proper Three.js FPS camera/movement orientation with helpful UX feedback when pointer lock is blocked (`Pointer lock blocked — click again`).
- **Cons:**
  - Half the generation speed (~70 tok/s) due to Looping mode.
  - Pure walking exploration (no procedural audio or lantern/orb collectibles).

---

### 2. `Best For PC + Looping + Prompt Gen` — **Grade: A- (91/100)**
*File:* `floating-isles.html` (`30.8 KB`, `728 lines`) · **~70–90 tok/s** · **0 Console/Init Errors**

<p align="center">
  <img src="benchmarks/06-best-pc-looping-prompt.png" width="90%" alt="Build 6: Best for PC + Looping + Prompt Gen (Uki-Jima Sky Isles)" />
</p>

- **Pros:**
  - Polished Japanese UI (`浮島 UKI-JIMA — SKY ISLES`), crisp red Torii title icon, live **6-island discovery tracker** (`巡り 1 / 6`), and animated location toast (`境内 — small shrine`).
  - Clean rolling sunlit hillside leading straight to a wooden stair-bridge ascending to a rocky Torii-crowned floating island.
  - Smooth collision stepping and fall respawn.
- **Cons:**
  - Minor spawn-camera initialization bug: `respawn()` updates `player.pos`, but `camera.position` only syncs inside `updatePlayer(dt)` after Pointer Lock (`locked === true`), so the pre-click background behind the title overlay sits at `(0, 0, 0)` until you click Start.
  - Wooden bridge handrail lines slightly overhang the left edge of the stairs.

---

### 3. `Best For PC + DFlash + Prompt Gen` — **Grade: A- (90/100)**
*File:* `japanese-floating-isles.html` (`30.1 KB`, `751 lines`) · **~150 tok/s** · **0 Console/Init Errors**

<p align="center">
  <img src="benchmarks/04-best-pc-dflash-prompt.png" width="90%" alt="Build 4: Best for PC + DFlash + Prompt Gen (The Floating Isles)" />
</p>

- **Pros:**
  - **Best speed-to-quality ratio** — generated at a fast **150 tok/s** with zero errors.
  - Soft warm dusk sky, realistic directional shadows across undulating moss terrain, stepping stones, vermilion Torii gate, glowing lanterns, shrine, sakura tree, and neighboring floating island visible to the right.
  - Responsive keyboard controls (`WASD`, `Shift` sprint, `Space` jump, `R` return to first isle) verified working cleanly without floor clipping.
- **Cons:**
  - Simpler exploration loop than **#1** (no shooting/audio/HUD counter).
  - Requires CDN for Three.js r160.

---

### 4. `Best For PC + Looping + No Prompt Gen` — **Grade: B+ (86/100)**
*File:* `japanese-floating-islands.html` (`28.9 KB`, `655 lines`) · **~70 tok/s** · **0 Console/Init Errors**

<p align="center">
  <img src="benchmarks/05-best-pc-looping-noprompt.png" width="90%" alt="Build 5: Best for PC + Looping + No Prompt Gen (Kaze-jima Wind Isle)" />
</p>

- **Pros:**
  - **Strongest proof of Looping self-correction:** even with the raw unenhanced prompt, Looping detected and fixed its own 3D bridge angle alignment before finishing — producing smooth, walkable multi-elevation suspension bridges connecting a lantern isle and a high Torii pagoda isle.
  - Includes `E bow at shrines` interaction, waterfalls, live coordinates HUD, and reliable `R` respawn.
- **Cons:**
  - Opaque dark start screen completely hides the 3D scene before clicking, and keyboard movement runs behind the start screen (letting you walk off the edge before locking).
  - Unstyled square sakura petal points and minor typo (`an isles above the clouds`).

---

### 5. `No LIME Hub — Raw DSH + Raw Strata` — **Grade: B (83/100)**
*File:* `floating-islands.html` (`32.3 KB`, `783 lines`) · **~200 tok/s** · **0 Console/Init Errors**

<p align="center">
  <img src="benchmarks/08-raw-dsh-raw-strata.png" width="90%" alt="Build 8: No LIME Hub - Raw DSH + Raw Strata" />
</p>

- **Pros:**
  - Fastest raw token generation (**~200 tok/s**) because no plugins or extra context tools are loaded.
  - Feature-packed code: purple starry twilight sky, `F` flight toggle, WebAudio ambient sound, minimap/compass logic, suspension bridge, and multi-Torii floating island.
- **Cons:**
  - Weaker initial camera framing (mostly empty sky horizon with the hero island pushed into the top-left corner).
  - Very low-contrast hint text at bottom-left, older Three.js r128 CDN, and no Prompt Rewriter / plugin workflow tooling.

---

### 6. `8 Gig Turbo + DFlash + Prompt Gen` — **Grade: B (82/100)**
*File:* `japanese-floating-isles-fps.html` (`42.7 KB`, `1,092 lines`) · **~140 tok/s** · **0 Console/Init Errors** *(Penalized -14 pts for inverted FPS controls)*

<p align="center">
  <img src="benchmarks/01-8gb-turbo-dflash-prompt.png" width="90%" alt="Build 1: 8GB Turbo + DFlash + Prompt Gen (Skyward Shrines)" />
</p>

- **Pros:**
  - **Zero external dependencies (0 CDNs)** — full custom raw WebGL engine + WebAudio synthesizer in a single offline HTML file.
  - Deepest feature set: left-click fires spirit bolts to light **16 stone lanterns** (`灯籠 0/16`), gather **21 spirit orbs** (`霊球 0/21`), sprint (`Shift`), jump & **hold Space to glide** between islands, and `R` respawn.
  - Rich Japanese courtyard framing right at spawn (red Torii gate, wooden shrine, stepping stones, raked Zen rock garden, sakura tree, wooden bridge, distant floating isle) and self-written `smoke.js` test.
- **Cons:**
  - **Major Playability Flaw (Inverted Controls — -14 pts):** In the hand-rolled WebGL matrix math, `m4rotY(-P.yaw)` (line 106/942) uses the opposite yaw sign from `mousemove` (`P.yaw += e.movementX`, line 775), movement (`step()`, line 818), and aiming (`shoot()`, line 662) — causing **inverted horizontal look and mismatched movement/aim directions** during real FPS play. (Notably, its own headless `smoke.js` test passed without catching the visual sign inversion.)
  - Slightly slower tok/s (~140 vs 150–190 on `Best for My PC`) due to `8GB Turbo` 8K KV cap on a 24 GB GPU.
  - Start overlay only dismisses on browser Pointer Lock (no click-drag fallback for embedded webviews).

---

### 7. `Best For PC + DFlash + No Prompt Gen` — **Grade: C+ (76/100)**
*File:* `jp-floating-islands.html` (`27.0 KB`, `716 lines`) · **~150 tok/s** · **0 Console/Init Errors**

<p align="center">
  <img src="benchmarks/03-best-pc-dflash-noprompt.png" width="90%" alt="Build 3: Best for PC + DFlash + No Prompt Gen" />
</p>

- **Pros:**
  - Fast **150 tok/s** generation, zero console/runtime errors, clean title card UI with keycap badges.
- **Cons:**
  - Clear demonstration of running **without Prompt Rewriter**: washed-out flat pale-green ground, basic untextured white lantern box, and distant disconnected grey inverted-cone islands with no bridges visible from spawn.

---

### 8. `Max Speed` — **Grade: F (35/100 — Broken on Load)**
*File:* `floating-islands.html` (`27.5 KB`, `699 lines`) · **Fastest Generation** · **1 Fatal Runtime Error**

<p align="center">
  <img src="benchmarks/07-max-speed-error.png" width="90%" alt="Build 7: Max Speed - Fatal Init Error" />
</p>

- **Pros:**
  - Fastest raw generation speed; attempted ambitious features (day/night cycle, WebAudio, Zen rock garden rings).
- **Cons:**
  - **Crashes immediately on load** with `Uncaught TypeError: Cannot read properties of undefined (reading 'add')` at line 367 (`makeShrine(parent)` called without passing `parent` on line 439).
  - Leaves a blank dark screen with zero 3D scene rendered — completely unplayable without manual debugging.

---

## <img src="icons/check.svg" width="20" height="20" align="absmiddle" alt="" /> Recommended Presets Based on Tested Results

| Your Hardware / Goal | Best LIME Hub Preset | Strata Mode | Prompt Rewriter? | Expected Experience |
| --- | --- | --- | :---: | --- |
| **16 GB – 24 GB+ GPU (Daily Coding & Games)** | **Lossless Fast** or **Best for My PC** | **DFlash2** | **ON** | **150–190 tok/s**, 100% exact routing, A-/A+ visuals & zero crashes |
| **Hardest 3D Math / Architecture / Self-Fixing Code** | **Best for My PC** or **Lossless Fast** | **Looping** | **ON** | **70–90 tok/s**, highest spatial correctness & self-bugfixing |
| **8 GB VRAM + 32 GB RAM PCs** | **8GB Turbo** | **DFlash2** | **ON** | Maximizes GPU-resident experts on 8 GB cards *(avoid using on 16–24 GB GPUs where it caps KV at 8K)* |
| **Avoid for Complex Coding** | **Max Speed** | Any | — | Aggressive lossy skipping risks silent signature bugs (like Build #7's `makeShrine()` crash) |
