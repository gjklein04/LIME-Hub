<p align="center">
  <img src="LocalAIStarterPack/Assets/LimeHub.png" width="112" alt="LIME Harness Logo" />
</p>

<h1 align="center">LIME Harness — Local AI Model Environment</h1>

## Using LIME Harness 4.7.9

**Hub** shows the active Strata model, enabled plugins, DeepSeek Harness status and live CPU, memory, GPU and VRAM readings when available. Click **Choose model** to switch. DeepSeek Harness opens in its own window when startup finishes. Close that window to return to the Hub. Keep LIME running to keep your session open.

Click **ComfyUI** or **Enhance** to turn it on for the current chat. Click again to turn it off. Green means active. Send your message normally. ComfyUI is for requested media work, and Enhance refines your prompt automatically. Your choices stay with this chat after a restart.

**Swarm** opens its settings when enabled. Close the panel to keep Swarm active or choose **Remove from chat** to turn it off. Select guides and excerpts under **Knowledge**.

**Research and evidence** uses the selected model to plan up to four searches for missing facts. It uses the first line of your prompt. Keep private details out. DSH Free Web Search must be enabled and online. [How AI research works](docs/chat-studio.md#ai-research)

Under **Knowledge → Automatic guides & design style**, **Auto** matches offline guides to Swarm tasks and Enhance briefs. Choose **Thorough** for a second review and an extra small-phone check on linked HTML. [How it works](docs/chat-studio.md#knowledge-and-design)

Swarm follows the **DSH access selector** below your Chat draft. Workspace Write is the stock setting. Read Only limits Swarm to planning. Swarm continues automatically in writable modes. Full access allows broader actions. Use it only with trusted work. LIME automatically approves tracked files after successful review. Turn off **Auto-approve after review** under **Changes** for manual file review. [Permissions and approval](docs/chat-studio.md#permissions-and-approval)

Open **Chat tools → Project testing & changes** and link the same folder you opened in DSH. Preview HTML on desktop or phone, see errors as you edit, and send an issue to Swarm. The Reviewer repeats the checks and routes failures for correction. **Changes** compares files by bee and lets you keep or undo completed edits individually.

**Enhance** asks your chat model for a task brief when you send a message. The GPU queue coordinates Chat, Swarm, Enhance and direct ComfyUI workflows. Each chat in a project has its own Swarm save. With Swarm enabled, send a follow-up in that chat to continue unfinished work. To resume without adding a message, use **Swarm → Resume Swarm → Resume**. [Testing, queue and save details](docs/chat-studio.md#project-testing-and-changes).

Click **Swarm** and describe the task. For multi-part work, the Coordinator can plan several specialist bees together. Expand **Up next** to see their assignments. The Coordinator checks each report and keeps assigning work until the queue is empty. The Reviewer must give evidence for the full request and every assignment. Unresolved failures go back for corrections. Repeated failures leave a resumable **Swarm incomplete** status.

One bee at a time uses your loaded Strata model. To pick a model for each new bee, click **Swarm**, check **Choose models before work**, then start a task. Returning bees keep their model selection. See [Swarm controls and limitations](docs/chat-studio.md#swarm).

Click the green panel icon to expand the Chat sidebar. The compact icons work directly. The sidebar closes shortly after the pointer leaves.

- **DeepSeek Harness** follows the running Strata model. Use the model badge to switch providers. Find **Open folder** and **Projects** under **Chat tools → Workspace**. Projects stores local notes, file references, preferred models and pins. Chat tools also includes loop protection, voice and code export.
- **Models** lets you star a model or compare memory estimates and saved speed tests. **Presets & tuning → More profiles** offers thinking budgets and a custom preset for each model.
- **Create** opens local image and video workflows and lists recent outputs. Start with **Ask ComfyUI** for guided setup.
- **Settings** contains **Setup**, search, repair and diagnostics. Expand **Performance & recovery** to set text size, chat zoom, idle unload and GPU memory sharing. Find plugins, skills and MCP under **Advanced tools → Extensions**.

Use **Ctrl+K** to find actions, **Ctrl+M** for Models, **Ctrl+,** for Settings and **Alt+Left** to go back. See the [Chat and Create guide](docs/chat-studio.md) for local data storage, recovery and workflow limits.

## Model settings and repeated reasoning

**Settings → Auto-load last used model** is on by default. LIME remembers the last Strata model that finished loading. When there is no history, it can load a single installed model automatically. If multiple models are available, choose one in **Models**. If the remembered file is gone, LIME waits for your choice.

**Models → Edit running model** opens the active model’s settings. **Presets & tuning** and **Loop recovery** automatically follow the running Strata model when opened from the library. Once you start editing, the target stays pinned even if Strata switches models. Use **Edit** on another row to choose a different model. Check **Editing** and **Running** before saving. **Advanced settings** reveals memory, cache, CPU and drafting options without losing edits. **Chat → Models** lets you switch to Unsloth for the session and return to Strata.

- **Repeated thinking** — Open **Models → Loop recovery**. Confirm the editing target, click **Enable recovery and limit thinking**, then **Apply & Save**. This enables Strata’s recovery and auto-close options and uses a 4,096-token thinking limit if none is set. Change the limit or select Auto to remove it. Individual requests can override the model default. Start a new chat after reload.
- **If thinking still repeats**, choose **Stop** to end a detected loop, or **Still repeating?** to disable thinking, effort and the adapter. This can reduce reasoning quality. Restore Thinking Mode and Reasoning Effort to Auto under model Settings. Re-enable any desired adapter separately.
- **Loop (2 steps)** adds extra passes per token and can slow generation. Unified builds include the optional [Qwen4-35B-A3B adapter](https://huggingface.co/strata-engine/Qwen4-35B-A3B-Strata/resolve/7075570aadec5c33168c9295521d032bc2b83c48/Qwen4-35B-A3B-Loop.safetensors) in `Adapters`. Open **Edit running model → Loop & ESP**, turn Loop on, then apply the change. LIME checks the SHA-256. If the file is missing, use **Download Loop** or **Choose file**. Qwen4 GGUF on HIP does not support Loop. Qwen3.8 requires its own compatible adapter.
- **Reduce refusals (ESP)** is optional. Open **Models → Edit running model → Loop & ESP**. Qwen4-35B-A3B uses the included [community projection](https://huggingface.co/lilcheaty/Qwen4-35B-A3B-refusal-projection-gguf) on Strata’s main engine at layers 12–29. For a standalone .strata tier, review the engine switch before applying. Metal does not support this feature. The original Qwen3.8-Flash-Next uses Strata’s own projection at layers 4–44. A control vector can weaken safety behavior and affect accuracy. Results vary. Switch it off and apply to remove it.
- **Direct replies** works across Strata models in the DeepSeek Harness window. This preference asks for clear answers with fewer unnecessary refusals. It changes the prompt and leaves model weights and approvals alone. Use **Loop & ESP → Direct replies** or the Chat quality menu. Existing installations need **LIME Strata Sync 2.1** in Plugins and a Chat reload. Unsloth and cloud providers keep their own behavior.
- **Choose GGUF** accepts a custom control vector for a supported engine. Check the intended model and quantization before choosing a file. A matching width alone does not establish compatibility. Loop uses a separate SafeTensors adapter.
- **Ctrl+K** searches model settings, plugins, skills, MCP servers and commands.
- **Presets → Stock** clears model tuning overrides for one model when applied. **Settings → Setup → Profiles & add-ons → Default** resets all installed models and clears catalog presets. Use **Reset defaults** if Default is already selected. Default also restores the standard DSH preset and enables installed plugins. Save a custom profile first if you want to retain your tuning. Model files remain installed.

### Screenshots

[LIME Hub](docs/screenshots/lab/hub.png) · [Compact Hub](docs/screenshots/lab/hub-compact.png) · [DeepSeek Harness](docs/screenshots/lab/chat.png) · [Knowledge & design](docs/screenshots/lab/knowledge.png) · [Swarm queue](docs/screenshots/hive/continuation.png) · [Swarm panel](docs/screenshots/lab/swarm.png) · [ComfyUI enabled](docs/screenshots/lab/comfy-context.png) · [Quick Command](docs/screenshots/lab/quick-command.png) · [DSH permissions](docs/screenshots/lab/permissions.png) · [Desktop preview](docs/screenshots/lab/preview.png) · [Phone preview](docs/screenshots/lab/phone.png) · [Test results](docs/screenshots/lab/tests.png) · [Change review](docs/screenshots/lab/diff.png) · [Enhance](docs/screenshots/lab/enhance.png)

[First assignment](docs/screenshots/hive/first.png) · [Returning bee](docs/screenshots/hive/active.png) · [Review](docs/screenshots/hive/review.png) · [Bee models](docs/screenshots/hive/models.png) · [Coordinator](docs/screenshots/hive/coordinator.png) · [Light theme](docs/screenshots/hive/light.png) · [Chat sidebar](docs/screenshots/swarm/sidebar.png) · [Chat tools](docs/screenshots/lab/tools.png) · [Projects](docs/screenshots/studio/projects.png) · [Models](docs/screenshots/studio/models.png) · [Edit running model](docs/screenshots/studio/editor.png) · [Presets](docs/screenshots/studio/presets.png) · [Create](docs/screenshots/studio/create.png) · [Settings](docs/screenshots/studio/settings.png)

The Hub screenshots show the Windows app with sample model and system readings. The chat screenshots show the DSH client in Chromium with a simulated desktop connection. The Swarm graph uses sample handoffs and model selections. Earlier desktop screenshots were captured under Wine.

## Getting started on another Windows PC

For Windows x64, download **`LIME-Harness-*-Setup.exe`** from [Releases](https://github.com/synklein/LIME-Hub/releases/latest) for a 1-click install (it downloads and SHA-256 verifies the latest Unified release from GitHub, installs into `%LOCALAPPDATA%\LimeHarness`, and creates Start Menu & Desktop shortcuts). For offline or manual installs, choose **`LIME-Harness-*-Unified-win-x64.zip`**, extract the entire folder, and keep `runtimes` beside `LIME Harness.exe` — it includes .NET, Strata, and DeepSeek Harness. See the [first-run checklist](docs/START-HERE.txt).

In the Hub, **Create → Edit image → Check & install** guides setup for the selected workflow. Models download separately. FLUX edits a selected image, while rotate, mirror, resize and slideshows use ComfyUI without generative weights. Wan video requires additional downloads and sufficient GPU memory. See [Chat tools](docs/chat-studio.md).

<p align="center">
  <strong>An all-in-one Windows control center that installs, bridges, tunes, and manages your complete local AI workstation.</strong><br/>
  Built for <strong>Strata Desktop</strong> (local MoE model engine) and <strong>DeepSeek Harness</strong> (agentic coding &amp; tool workspace) — with 1-click setup, live <strong>DSH Plugin Hub</strong> (7,900+ plugins), <strong>Skills Hub</strong>, <strong>MCP Server Manager &amp; Discover Hub</strong>, DSH version switching with real SemVer compatibility checks, and hardware-aware <strong>Lossless Fast</strong> &amp; <strong>8 GB – 24 GB+ VRAM</strong> optimization.
</p>

<p align="center">
  <a href="https://github.com/synklein/LIME-Hub/releases/latest">
    <img src="docs/icons/download.svg" width="16" height="16" align="absmiddle" alt="" />
    <strong>Download Latest Release (Windows x64)</strong>
  </a>
  &nbsp;&nbsp;|&nbsp;&nbsp;
  <a href="docs/BENCHMARKS.md">
    <img src="docs/icons/zap.svg" width="16" height="16" align="absmiddle" alt="" />
    <strong>Tested Results &amp; Benchmarks</strong>
  </a>
  &nbsp;&nbsp;|&nbsp;&nbsp;
  <a href="https://github.com/synklein/LIME-Hub/archive/refs/heads/main.zip">
    <img src="docs/icons/code.svg" width="16" height="16" align="absmiddle" alt="" />
    <strong>Download Source Code (.zip)</strong>
  </a>
</p>

---

## 3D Showcase — Generated 100% Locally with Qwen4-35B-A3B + ComfyUI + Blender

<table>
  <tr>
    <td align="center">
      <img src="docs/showcase/qwen4-tower-pc-overview.jpg" width="420" alt="Custom RGB Gaming PC Tower — 3/4 Exterior View generated locally with Qwen4-35B-A3B + ComfyUI + Blender" /><br />
      <sub><strong>3/4 Exterior View</strong> — Panoramic glass chassis, RGB fans, 360mm AIO &amp; triple-fan GPU</sub>
    </td>
    <td align="center">
      <img src="docs/showcase/qwen4-tower-pc-closeup.jpg" width="420" alt="Custom RGB Gaming PC Tower — Interior Hardware Close-Up generated locally with Qwen4-35B-A3B + ComfyUI + Blender" /><br />
      <sub><strong>Interior Hardware Close-Up</strong> — Radiator tubing, pump block, RAM &amp; GPU detail</sub>
    </td>
  </tr>
</table>

> Produced from a **single generic prompt** running **Qwen4-35B-A3B** 100% locally via **Strata** + LIME Harness's **ComfyUI & Blender MCP** workflow — outputting ready-to-use `.blend` and `.stl` 3D assets with **zero cloud APIs**.

---

## <img src="docs/icons/cpu.svg" width="20" height="20" align="absmiddle" alt="" /> Why LIME Harness Exists (Purpose)

Running a fast, capable local AI setup on Windows usually means juggling half a dozen manual steps: downloading separate desktop engines, hand-editing `cordis.patch.yml` to wire local OpenAI endpoints, figuring out which GPU/VRAM flags speed up Mixture-of-Experts (MoE) models vs. which ones hurt quality, installing Node.js (`npx`) and Python (`uvx`) runtimes for MCP servers, and dealing with plugins breaking after a host update.

**LIME Harness solves all of that in one native Windows app:**
- **Zero-friction local AI onboarding** — Automatically detects what is missing on your PC, installs **Strata Desktop** and **DeepSeek Harness**, connects them over your local loopback bridge (`http://127.0.0.1:47831/v1`), and sets up 16 curated starter plugins (including **LIME Style UI**, **DSH Save Token**, **DSH Context Inspector**, and **Qwen38 Local QoL**).
- **Hardware-smart performance (Small Cards to 24 GB+ GPUs)** — Scans your exact GPU VRAM, CPU core count, and system RAM to tune Strata `args`, `user_args`, Vision GPU offloading, and Inkling VRAM budgets accurately. Choose **Lossless Fast** or **Auto-Optimize for This PC** for 100% lossless routing on high-VRAM cards, or **Auto-Optimize for Small Cards** for 8–12 GB GPUs.
- **One place for every extension (Plugins, Skills, & MCP Servers)** — Discover and manage 7,900+ DSH plugins, install or author `SKILL.md` skills from `skills.sh`, and toggle Studio/Game Engine MCP servers (**Godot, Unity, Blender, Figma, REA, Roblox Studio, Unreal Engine, Fastsh**) or browse the official **MCP Registry** with automatic prerequisite installation.
- **Safe, non-destructive configuration** — Every toggle and preset stages in memory first, creates `.bak` backups before writing configs, warns you before restarting apps, and checks real SemVer `engines.dsh` compatibility so you always know if a plugin needs an update or a DeepSeek Harness downgrade.

---

## <img src="docs/icons/sparkles.svg" width="20" height="20" align="absmiddle" alt="" /> What's Inside LIME Harness

| Tab | What It Does |
| --- | --- |
| **Hub** | Choose or edit your model, monitor resources, open Projects and launch the separate DeepSeek Harness window with LIME tools. |
| <img src="docs/icons/sparkles.svg" width="15" height="15" align="absmiddle" alt="" /> **Setup** | Auto-installs, updates, or **upgrades/downgrades** **Strata** & **DeepSeek Harness** (or runs directly from bundled `runtimes\strata` & `runtimes\dsh`), switches custom **Profiles**, wires the auto-model local Strata bridge (`127.0.0.1:47831`), manages all starter plugins, and runs **Auto-Optimize for This PC** or **Auto-Optimize for Small Cards** in 1 click. |
| <img src="docs/icons/blocks.svg" width="15" height="15" align="absmiddle" alt="" /> **Plugins & Hub** | Manage your Starter Pack plugins (including **LIME Strata Auto-Model Sync**) with 1-click **Enable All** / **Disable All**, **Update All**, real SemVer DSH host compatibility checks, drag-and-drop `.zip`/`.tgz` addon injection, and browse/search/1-click install 7,900+ community plugins from the **DSH Plugin Hub**. Reloads DeepSeek Harness on apply. |
| <img src="docs/icons/layers.svg" width="15" height="15" align="absmiddle" alt="" /> **Skills Hub** | Manage local `~/.agents/skills` & `~/.dsh/skills`, browse and 1-click install community skills from **skills.sh**, and create or edit your own custom `SKILL.md` skills directly inside LIME Harness. |
| <img src="docs/icons/server.svg" width="15" height="15" align="absmiddle" alt="" /> **MCP Servers** | Switch between **Installed & Studio MCPs** (**Godot, Unity, Blender, Figma, REA, Roblox Studio, Unreal Engine, Fastsh**, plus **+ Custom MCP** and **Import from PC**) and **Discover & Install (MCP Hub)** to search the official Model Context Protocol registry. Auto-installs missing runtimes (**Node.js/npx**, **uv/uvx**, **fastsh**) and packages when you click **Apply & Save**. |
| <img src="docs/icons/zap.svg" width="15" height="15" align="absmiddle" alt="" /> **Strata & Models** | Full Strata control panel with **Speed**, **ESP & Loop**, **Hidden**, **All Models**, and **`↓ Downloads & Run`** — start/stop Strata's headless host, browse the live catalog, download models with cancel support, 1-click **Start Model / Unload**, update the engine, and configure Auto-Load, Prompt Cache Spread & Download Mirrors right inside LIME Harness. |
| <img src="docs/icons/cpu.svg" width="15" height="15" align="absmiddle" alt="" /> **Hardware** | Exact GPU VRAM, physical/logical CPU cores, RAM, and storage detection, full optimizer rationale, dedicated **8 GB VRAM + 32 GB RAM Speed-Up Guide**, and live installer/activity logs. |
| **Create** | Open local media workflows or revisit recent images and videos. |
| **Settings** | Change display language (**System Default** + 9 languages applied live), toggle Dark/Light theme, Minimize to System Tray, LIME Style Theme Customizer, Offline Mode, Windows Shortcuts, Setup Backup Export/Import, and Updates. |

### Highlights in v4.0.0 (Unified All-in-One Suite — Embedded Chat, Headless Strata Model Manager & Auto-Model Sync)

- **Everything Runs Inside LIME Harness (Single Window + Win32 Job Object)** — `StrataHostService` supervises Strata's Node App Host headlessly on `127.0.0.1:47831` and `DshHostService` supervises DeepSeek Harness headlessly against `~/.dsh/profiles/desktop`, both contained in a Windows Kill-on-Close Job Object (`ProcessJobGuard`) so closing LIME Harness cleanly stops all child runtimes and frees VRAM.
- **Embedded `Chat` Tab (WebView2) With 100% Plugin Compatibility** — Hosts the full DeepSeek Harness UI (including LIME Style UI, all 16+ starter plugins, all 7,900+ DSH Plugin Hub plugins, Skills, MCP servers, and `dsh-comfyui-bridge`) inside a persistent tab that never disconnects when you switch to Strata, Plugins, or Hardware.
- **Automatic Loaded-Model Routing (`lime-active-model` + `dsh-lime-strata-sync`)** — Switching or starting a model in LIME Harness immediately routes Chat prompts to the newly loaded model with zero manual YAML edits and zero DSH restarts, plus `/strata`, `strata_status`, and `strata_load_model` inside Chat.
- **Built-In Strata Model Downloader & Settings (`Strata & Models → Downloads & Run`)** — Start/stop Strata, download models from the live catalog, track/cancel jobs, 1-click Load/Unload/Remove models, update the engine, and toggle Auto-Load, Prompt Cache Spread, and Download Mirrors natively in LIME Harness.
- **1-Command Unified Repo Bundler (`scripts/bundle-unified.ps1` + GitHub Actions)** — Packages `LIME Harness.exe`, `runtimes\strata\`, and `runtimes\dsh\` into a single portable Windows x64 bundle (while also seamlessly supporting existing local installs).

### Highlights in v3.1.0 (Full PBR Microsoft TRELLIS.2 4B Integration & Bulletproof ComfyUI Auto-Start — `dsh-comfyui-bridge v2.3.0`)

- **Full PBR Microsoft TRELLIS.2 (4B) Integration (MIT License, 100% Free & Offline)** — Auto-detects `ComfyUI-TRELLIS2` and automatically runs the full 9-node **TRELLIS.2 PBR pipeline** (`1024_cascade` / `1536_cascade` geometry + CuMesh UV unwrap + **2048px Base Color, Metallic & Roughness PBR textures** exported to `.glb`), using LIME Harness's local edge-aware transparent RGBA cutout so zero gated HuggingFace login is needed!
- **Bulletproof Detached ComfyUI Auto-Start from DSH** — Any `comfyui_*` tool (including `comfyui_status`, `comfyui_text_to_3d`, `comfyui_generate_3d`, `comfyui_generate_image`, and `comfyui_list_models`) now automatically launches ComfyUI Desktop detached via Windows shell if closed and waits up to 120 seconds for ComfyUI + TRELLIS.2 custom nodes to boot cleanly.
- **PBR-Safe Blender Finishing** — When TRELLIS.2 generates a textured `.glb`, DSH preserves its baked 2048px PBR maps (`bpy.ops.file.pack_all()`) instead of overwriting them with flat grey materials.

### Highlights in v3.0.2 (Higher-Quality 512³ 3D Meshes, Auto Floor-Shadow Removal & Automatic 3D Plugin Priority — `dsh-comfyui-bridge v2.2.0`)

- **Automatic Studio Floor-Shadow & Background Stripper** — Before Stage 2 3D generation, `dsh-comfyui-bridge` automatically strips soft floor shadows via edge-aware border flood-fill, preserves bright metallic highlights inside the subject, tight-crops, and centers the object on pure `#FFFFFF` white with 12% margin — eliminating baked flat floor slabs underneath 3D models.
- **GPU-Scaled High-Detail Voxel Resolution (`512³`)** — Automatically scales Hunyuan3D 2.1's `VAEDecodeHunyuan3D` to **`octree_resolution: 512`** (`num_chunks: 32000`, `40 steps`, `cfg: 5.5`) on 18 GB+ GPUs (**8× higher voxel density** than ComfyUI's default `256`), `384` on 12–16 GB GPUs, and `320` on 8 GB GPUs, plus sharper Blender Weighted Normal finishing that avoids melting mechanical edges.
- **Automatic Installed-Plugin 3D Priority** — While `dsh-comfyui-bridge` is installed and enabled, it registers a bundled `comfyui-3d-priority` skill and zero-overhead `agent/pre-step` router so DeepSeek Harness automatically uses **ComfyUI → Blender** for 3D model requests. If `dsh-comfyui-bridge` is uninstalled/disabled (or you explicitly ask for *"Blender only"* / *"without ComfyUI"*), DSH automatically models directly in **Blender**.

### Highlights in v3.0.1 (Bulletproof Strata Native VRAM Handoff & Smart Multi-Model Auto-Detection — `dsh-comfyui-bridge v2.1.0`)

- **Bulletproof Strata Native Engine VRAM Unload & Reload** — Wired directly to Strata Desktop's native instance API (`GET /api/native`, `POST /api/native/instances/<id>/unload`, and `POST /api/native/operations` `{ kind: "load" }`) with legacy fallback, 3× automatic reload retry backoff, and live `GET /v1/models` `status: loaded` verification before returning control to DeepSeek Harness. You can now send an AFK prompt like *"Make a car model..."* (or batch multiple models) and walk away knowing your Strata LLM (`qwen4-35b-a3b`, etc.) will always unload cleanly for ComfyUI and reload back into VRAM before Blender MCP cleanup begins.
- **Smart Auto-Detection for Any ComfyUI Image or 3D Model** — Automatically detects single-file checkpoints (**FLUX.1 [schnell]**, **FLUX Dev**, **SDXL**, **Hunyuan3D 2.1/2.0**), split diffusion UNETs (**Qwen-Image**, **Z-Image**, split **FLUX**), AND any user-selected local (non-cloud-API) ComfyUI workflow (like **TRELLIS** or custom **Qwen-Image** graphs), while automatically filtering out paid `api_*` sign-in cloud nodes.

### Highlights in v3.0.0 (1-Click Offline Text-to-3D Pack & Fully Autonomous DSH ComfyUI Bridge v2.0)

- **1-Click `Setup 3D Pack` (Optional, 100% Free & Offline, Zero Sign-In)** — Right from Setup, LIME Harness installs ComfyUI Desktop (if missing), downloads the free offline single-file checkpoints (**FLUX.1 [schnell] FP8** + **Hunyuan3D 2.1**) straight into ComfyUI's `models\checkpoints\` folder (skipping any file already installed), and installs **`dsh-comfyui-bridge v2.0.0`**.
- **Fully Autonomous DSH Text-to-3D (`dsh-comfyui-bridge v2.0.0`)** — Zero manual ComfyUI workflow wiring required! DeepSeek Harness can now call `comfyui_text_to_3d(prompt)` directly: it auto-launches ComfyUI Desktop if closed, automatically unloads Strata's LLM for single-GPU VRAM handoff, runs **FLUX.1 [schnell]** (4-step studio concept render) → frees VRAM → runs built-in **Hunyuan3D 2.1** (`SaveGLB`) → frees ComfyUI VRAM → reloads Strata's LLM automatically, and hands the `.glb` straight to **Blender MCP** for smoothing, decimation, and texture polish.

### Historical features in v2.9.0 (Guide removed in the current source)

- **Dedicated `Guide` Tab in the Studio Sidebar** — Four clean interactive walkthrough pages right inside LIME Harness:
  - **Strata Desktop**: GPU VRAM model recommendations (8 GB to 24 GB+), Auto-Optimize, Speed Presets, and local API setup.
  - **DeepSeek Harness**: First-launch setup, `Default` (Standard mode) vs `Max Speed` (`minimal`) profiles, Plugins/Skills/MCPs, and DSH version switching.
  - **ComfyUI & 3D Pipeline**: Explains how to skip paid `api_*` cloud templates, use 100% free local offline models (zero sign-in), run the **ComfyUI (base mesh) → Blender MCP (smooth/decimate/texture cleanup) → Game Engine** workflow, and use automatic single-GPU **Strata ↔ ComfyUI VRAM Handoff**.
  - **Best ComfyUI Models**: Curated, VRAM-tagged reference of the best 100% free offline models for **3D** (**Hunyuan3D 2.1**, **Hunyuan3D 2.0 MV Turbo**, **TRELLIS / TRELLIS 2**), **Images** (**FLUX.1 schnell/dev**, **SDXL/Juggernaut XL**, **Qwen-Image**), **Video** (**Wan 2.1/2.2**, **LTX-Video**), and **3D Cleanup/Upscaling** (**RMBG-2.0**, **4x-UltraSharp**).

### Highlights in v2.8.1 (Automatic Single-GPU Strata <-> ComfyUI VRAM Handoff)

- **Automatic Strata <-> ComfyUI VRAM Handoff (`dsh-comfyui-bridge` v1.1.0)** — Enabled by default so a single GPU never overloads when generating 3D models or images while running Qwen4-35B in Strata. Before queuing ComfyUI, the plugin automatically unloads the active Strata LLM (`POST /api/models/unload`), runs ComfyUI at 100% GPU speed, frees ComfyUI VRAM (`POST /free`) immediately when finished (even on error), and reloads your exact Strata model (`POST /api/models/<id>/load`) so DeepSeek Harness continues seamlessly.

### Highlights in v2.8.0 (Optional ComfyUI Desktop Installer & Seamless Active-Model DSH Bridge Plugin)

- **Optional ComfyUI Desktop Auto-Installer (Setup Tab)** — One-click download & silent installation of official **ComfyUI Desktop** for Windows (completely optional — never forced by Auto-Setup All), with Launch/Restart status right on the Setup tab.
- **Built-In `dsh-comfyui-bridge` Plugin (Embedded Inside `LIME Harness.exe`)** — Zero-dependency native DeepSeek Harness plugin that auto-discovers your running local ComfyUI instance (Desktop port `8000` or Portable port `8188`), inspects whichever local image or 3D model/workflow (**FLUX, SDXL, TRELLIS, Hunyuan3D**, etc.) is currently loaded in ComfyUI, and exposes `/comfyui` + 6 native tools (`comfyui_status`, `comfyui_list_models`, `comfyui_run_current`, `comfyui_generate_image`, `comfyui_generate_3d`, and `comfyui_free_vram` to instantly hand VRAM back to Strata Desktop).

### Highlights in v2.7.0 (Machine-Language Plugins & Native Standard Mode)

- **Machine-Language / English-Only Shipped Plugins** — Automatically strips unused locale packs and patches hardcoded Chinese plugin defaults to match your Windows system (or Settings) language — keeping English-only on English PCs and English + your OS language on non-English PCs.
- **Removed `Qwen3.8 / Local Model QoL` Plugin & Restored Native Standard Mode** — Removed `dsh-qwen38-local-qol` from the starter pack (now 15 streamlined starter plugins) and switched the **Default** profile back to DeepSeek Harness's native **Standard** mode for cleaner, more reliable results.

### Highlights in v2.6.2 (Strata Tweaks Fit & Zero Horizontal Scroll)

- **Eliminated Horizontal Scrollbar on Strata Tweaks** — Fixed sub-tab content height estimates (`Speed`, `ESP & Loop`, `Hidden`) and locked `ScrollableContentPanel` to vertical-only scrolling so every card fits cleanly inside the viewport without horizontal scrollbars.

### Highlights in v2.6.1 (Windows MCP Spawning, Blender/Unreal MCP & Live Handshake Test Fix)

- **Fixed Windows `npx` MCP Spawning (`ENOENT`)** — Wrapped all npm-based MCP servers (**Godot**, **Unreal**, **REA fallback**, and every **MCP Hub** npm server) with `cmd.exe /c npx.cmd ...` so DeepSeek Harness spawns them reliably on Windows instead of failing with `ENOENT`.
- **Fixed Blender 3D MCP & Unreal Engine MCP** — Auto-prefers local official **Blender Lab MCP** (`blender-mcp.exe`) when present (avoiding port `9876` protocol deadlocks with `mcp-for-blender`), automatically runs `uvx mcp-for-blender install-addon` on clean PCs so the matching Blender addon installs into Blender automatically, and replaced the non-existent PyPI `unreal-mcp` (404) with the verified **`@runreal/unreal-mcp`** server.
- **Real Live MCP Handshake on `Test`** — Clicking **Test** on any stdio MCP server now spawns the server and sends a real JSON-RPC `initialize` request, displaying the actual server name, version, and response latency (or exact error/stderr if something is missing).

### Highlights in v2.6.0 (All-Slider UI & Enable/Disable All Everywhere)

- **100% Toggle-Slider UI (Zero Checkboxes Anywhere)** — Removed every checkbox across the entire application (**Strata Tweaks**, **Plugins**, **Skills**, **MCP Servers**, **Settings**, and dialogs) and replaced them with smooth animated pill toggle sliders.
- **1-Click `Enable All` / `Disable All` Across Plugins, Skills, & MCP Servers** — Toggle every starter plugin, every local skill (losslessly toggling `SKILL.md` <-> `SKILL.md.disabled` without deleting files), or every toggleable MCP server ON or OFF in one click.

### Highlights in v2.5.1 (Single Unified Theme Fix)

- **Eliminated Overlapping Double-Theme Glitch** — Consolidated back to one single LIME-skinned `dsh-claude-style` theme plugin (removing the separate `dsh-lime-style` duplicate that caused duplicate composer model pickers and mascots when both were active at once). Automatically cleans up any leftover duplicate `dsh-lime-style` entries from `package.json`, `cordis.patch.yml`, and `node_modules`, and includes the composer `[data-slot-item]` safety patch inside `dsh-claude-style`.

### Highlights in v2.5.0 (DSH Composer Fix, Profile Creator, Smarter Auto-Optimizer & Auto-Install Plugins)

- **Fixed DSH Composer Duplicate Model-Picker Glitch (`dsh-lime-style`)** — Patched `dsh-lime-style` (both embedded and live installed copies, plus automatic self-heal on Apply) so the native DeepSeek Harness model picker is always hidden reliably even when other plugins inject toolbar buttons (`[data-slot-item]`) into the composer bar.
- **Custom Profile Creator + `Default` (`qwen38`) & `Max Speed` (`minimal`)** — Create and delete custom profiles directly from the Setup tab (`+ New Profile`). **`Max Speed`** switches DeepSeek Harness's default context preset (`agent-preset-registry`) to **`minimal`**, applies Strata Max Speed, and disables token-slowing plugins while keeping speed accelerators active; **`Default`** keeps **`dsh-qwen38-local-qol`** enabled with the **`qwen38`** context preset and all 16 starter plugins.
- **2 New Verified Speed-Up Plugins (16 Starter Plugins Total)** — Added **`dsh-plugin-save-token`** (*DSH Save Token*, reversibly compresses verbose tool outputs to cut prompt tokens and speed up TTFT) and **`dsh-context`** (*DSH Context Inspector*, `/context` usage & pruning dashboard), both enabled cleanly in **`Max Speed`**.
- **Fixed & Upgraded `Auto-Optimize for This PC` + Renamed `Auto-Optimize for Small Cards`** — Fixed a bug where stale `--kv-resident` values in `user_args` silently overrode tuned `args` on 24 GB GPUs. Now syncs `--vram-reserve-mib`, `--pool-workers`, `--kv int8`, and `--kv-resident` across both `args` and `user_args`, strips stale `--max-context`, tunes `vision.threads` & `vision.gpu` (GPU vision on >=20 GB cards), sets Inkling `--vram-experts-gb`, and keeps routing 100% lossless on high-VRAM GPUs. Renamed all `8GB Turbo` buttons to **Auto-Optimize for Small Cards** (`Small Cards` in compact pills).
- **Streamlined Plugins Tab (`Enable All` + Auto-Install on Toggle)** — Removed redundant checkboxes and `Install All` / `Install Selected` buttons. Added **`Enable All`** / **`Disable All`**, and toggling any uninstalled starter plugin ON automatically installs and enables it when you click **Apply & Save**.

### Highlights in v2.4.0 (Built-In Default / Max Speed Profiles, Rounded Inputs & Decluttered Setup)

- **Built-In `Default` & `Max Speed` Profile Switcher (Setup Tab Only)** — Switch cleanly between **Default** (all shipped starter plugins enabled + stock Strata tuning) and **Max Speed** (enables Strata Max Speed tweaks across installed models and automatically disables DSH plugins that slow down DeepSeek token throughput while keeping the zero-overhead LIME Style UI).
- **Decluttered Setup & Minimal Top Bar** — Moved Offline Mode, System Tray, Shortcuts, and Backup Export/Import strictly into the **Settings** tab, and removed the top-bar theme toggle (now in **Settings → Color theme**).
- **Rounded Textboxes & Toggle-to-Close Rounded Dropdowns** — Every search bar, injector box, and dialog input uses smooth antialiased rounded borders with Lime focus highlights; clicking an open dropdown trigger again cleanly closes it.

### Highlights in v2.3.0 (Settings, System Language & Single-Profile Clean-Up)

- **Dedicated Settings Tab & System Default Language** — Automatically uses your Windows system language by default, with live switching across 10 languages (**System Default, English, Español, Français, Deutsch, Português, 日本語, 한국어, 中文 (简体), Русский**), plus Dark/Light theme pills, System Tray toggle, LIME Style Customizer, Offline Mode, Shortcuts, Setup Backup Export/Import, and Updates.
- **Single Default Profile** — Ships with one streamlined default profile out of the box (no multi-profile clutter).
- **Unfiltered Plugins Discover** — Removed the language filter and English-only file stripping from **DSH Plugin Hub** so all 7,900+ community plugins and their native localizations work cleanly.
- **Updated GitHub Repository** — All app links, sidebar repo card, docs, license, and auto-updater endpoints now point to [`synklein/LIME-Hub`](https://github.com/synklein/LIME-Hub).

### Highlights in v2.1.0 (Modern Studio Shell Redesign)

- **Always-On Studio Sidebar & Inset Rounded Canvas** — Redesigned into a sleek desktop launcher shell while keeping LIME Harness's signature obsidian charcoal + vibrant Lime Green palette: bold `LIME HARNESS` wordmark + `LOCAL AI SUITE` pill, vertical navigation rail with live status indicators, bottom quick-access cards (`Quick Command Ctrl+K`, `LIME Harness GitHub`, and `v2.1.0 | Check updates`), minimal top caption bar, and a spacious inset rounded viewport.
- **3-Column Hero Telemetry Metric Strips** — Live-updating hero metric cards with crisp vertical Lime accent bars across **Setup** (`GPU VRAM | LOCAL STACK | EXTENSIONS`), **Strata Tweaks** (`SPEED BENCHMARK | ACTIVE TWEAKS | GPU VRAM`, click to run benchmark), and **Hardware** (`GPU LOAD | VRAM USED | SYSTEM RAM`).
- **Horizontal Segmented Speed Profile Selector** — Crisp inline pill bar (`Lossless Fast | Best for My PC | 8GB Turbo | Max Speed | Stock`) right inside Strata Tweaks, plus a full-width bottom console bar with live status dot and context-aware primary CTA.

### Highlights in v2.0.0 (Mega Update)

- **Live GPU Telemetry & VRAM Budget Bar** — Real-time VRAM usage, GPU load/temp, System RAM, and Strata loopback API (`127.0.0.1:47831`) status in the title bar and Hardware tab, plus a stacked visual **VRAM Fit Estimate** bar showing Weights + KV Cache + Reserve against your GPU capacity.
- **Built-In 1-Click Local Speed Benchmark (`Speed Test`)** — Benchmark your active Strata preset directly against `127.0.0.1:47831` (measuring real **TTFT ms** and **decode tok/s**), track history right inside Strata Tweaks, and export results as Markdown.
- **Smart 8GB Turbo Guardrail & Visual Preset Diffs** — Highlights exactly which Strata tweaks change (`ON *` / `OFF *` + orange left indicator) when switching presets, and warns high-VRAM (16–24 GB+) users when `8GB Turbo`'s 8K KV cap could run slower than **Lossless Fast** or **Best for My PC**.
- **Responsive Wide Sidebar + Global `Ctrl+K` Command Palette** — Widening or maximizing LIME Harness automatically switches to a sleek glass left sidebar with live Strata/DSH status dots and pending-change badges; press **`Ctrl+K`** anywhere to fuzzy-jump to any tab, preset, plugin, MCP server, or action.
- **1-Click Launch Stack, Doctor Health Check, Profile Sharing & Tray Mode** — Start Strata → wait for API ready → launch DeepSeek Harness in 1 click; run **Stack Doctor** with 1-click Auto-Fix; export/import shareable `.limeprofile.zip` bundles (with API secrets automatically scrubbed); create Desktop & Start Menu shortcuts; and optionally minimize to the Windows system tray.
- **App-Wide Named Profiles** — Switch one shared **Default / custom profile** selector across Plugins and MCPs. Each profile keeps its own DSH plugin/MCP configuration and Strata config snapshots, so speed-tweak changes in a cloned profile do not overwrite Default.
- **Standalone `dsh-lime-style` Theme Customizer, Smart Plugin Update Badges, MCP Live `Test`, DSH Profile Cloner & Skill Templates** — Customize accent palette, wordmark, or custom logo on `dsh-lime-style` without touching `dsh-claude-style`; see compatible npm update badges (`v1.8.0 → v1.8.1`); test any MCP server live; create/clone DSH profiles (`+ Profile`); and build skills faster with 1-click starter templates.

- **DSH Version Switcher & Plugin Compatibility Guard** — Reads each installed plugin's real `engines.dsh` and `peerDependencies` SemVer ranges so LIME Harness warns you whenever plugins are incompatible with your installed or target DeepSeek Harness version, and lets you upgrade or downgrade DeepSeek Harness directly from **Versions** (or browse a local `.exe` installer).
- **Plugin Updater** — Update all installed DeepSeek Harness plugins in one click with **Update All**, or update any single plugin from its inline detail card (preserving English-only cleanup).
- **SVG-Style Vector Icons** — Crisp, high-DPI vector icons across every tab, button, Setup card, safety banner, and detail view.
- **Skills-Style MCP Discover Hub** — Browse and search the official Model Context Protocol registry right alongside your Studio MCPs, expand full inline store details, and stage servers with **+ Add**.
- **Self-Update** — Checks GitHub releases on startup and via the title-bar Refresh button. When a newer build is available, the **Update** button appears to download and restart automatically; when you are already up to date, nothing clutters the screen.
- **Offline Mode** — One toggle on the Setup tab (with confirmation warning) pauses all LIME Harness internet requests (release checks, auto-update, Plugin Hub, Skills Hub, MCP Hub) and disables internet-using DSH plugins (**DSH Plugin Hub**, **DSH Pocket**, and **DSH Free Web Search**). Offline Mode does not modify DeepSeek account authentication or login.
- **Native Windows 11 Frame & Resizing** — Clean 1 px rounded Windows 11 border, smooth resize from every edge and corner, maximize/restore, double-click title bar, and **F11** fullscreen.

> <img src="docs/icons/alert.svg" width="15" height="15" align="absmiddle" alt="" /> **Third-Party Ownership &amp; Safety Disclosure:** LIME Harness does **not** own, create, maintain, verify, or sandbox any third-party plugins, skills, or MCP servers shown or installed through this app. All third-party plugins, skills, and MCP servers belong to their respective original authors (and `dsh-lime-style` is a standalone MIT-attributed skin derivative of `Nwflower/dsh-claude-style`). Install everything at your own risk — unverified third-party content can contain malware.

---

## <img src="docs/icons/zap.svg" width="20" height="20" align="absmiddle" alt="" /> Tested Results &amp; Playtest Benchmarks

-Not good testing- We benchmarked **8 untouched one-shot FPS game builds** (`Qwen4-35B-A3B` on RTX 3090 24 GB + 64 GB RAM) across **8GB Turbo**, **Best for My PC**, **Max Speed**, **DFlash vs. Looping**, **With vs. Without Prompt Rewriter**, and **Raw DSH/Strata** — playtesting every build in Chromium and grading visuals, code reliability, and throughput.

| Top Runs | Preset &amp; Mode | Speed | Errors | Grade |
| --- | --- | :---: | :---: | :---: |
| **#2 — Floating Realms** | 8GB Turbo + Looping + Prompt Gen | ~70 tok/s | 0 | **A (93)** — #1 overall: best twilight atmosphere, Torii framing, bamboo &amp; pine islands |
| **#6 — Uki-Jima Sky Isles** | Best for PC + Looping + Prompt Gen | ~70–90 tok/s | 0 | **A- (91)** — 6-island discovery HUD (`1/6`) &amp; Japanese location toasts |
| **#4 — The Floating Isles** | Best for PC + DFlash + Prompt Gen | ~150 tok/s | 0 | **A- (90)** — Best speed-to-quality sweet spot with crisp shadows &amp; dusk sky |
| **#1 — Skyward Shrines** | 8GB Turbo + DFlash + Prompt Gen | ~140 tok/s | 0 | **B (82)** — Zero-CDN raw WebGL + lantern shooting &amp; glide, **-14 pts for inverted controls** |
| **#7 — Max Speed** | Aggressive Lossy Speed | Fastest | 1 Fatal | **F (35)** — Crashes on init (`makeShrine()` missing arg) — use **Lossless Fast** instead! |

**[Read the full Tested Results, 1280x720 Screenshots, Pros/Cons Sheet &amp; 8GB Turbo Root-Cause Analysis →](docs/BENCHMARKS.md)**

---

## <img src="docs/icons/camera.svg" width="20" height="20" align="absmiddle" alt="" /> Screenshots

<p align="center">
  <img src="docs/screenshots/01-setup-hub.png" width="49%" alt="LIME Harness Setup Tab" />
  <img src="docs/screenshots/05-strata-tweaks.png" width="49%" alt="LIME Harness Strata Tweaks" />
</p>
<p align="center">
  <img src="docs/screenshots/02-plugins-hub.png" width="49%" alt="LIME Harness Plugins &amp; Hub" />
  <img src="docs/screenshots/03-skills-hub.png" width="49%" alt="LIME Harness Skills Hub" />
</p>
<p align="center">
  <img src="docs/screenshots/04-mcp-servers.png" width="49%" alt="LIME Harness MCP Servers Tab" />
  <img src="docs/screenshots/07-settings.png" width="49%" alt="LIME Harness Settings &amp; Language Tab" />
</p>
<p align="center">
  <img src="docs/screenshots/02b-plugins-discover.png" width="49%" alt="LIME Harness DSH Plugin Hub Discover" />
  <img src="docs/screenshots/06-hardware.png" width="49%" alt="LIME Harness Hardware &amp; Console" />
</p>

---

## <img src="docs/icons/rocket.svg" width="20" height="20" align="absmiddle" alt="" /> Quick Start (Windows 10 / 11 x64)

1. Go to the **[Latest Release](https://github.com/synklein/LIME-Hub/releases/latest)**.
2. **Recommended (1-click install):** Download and run **`LIME-Harness-*-Setup.exe`** — it downloads and SHA-256 verifies the latest Unified bundle from GitHub, installs into `%LOCALAPPDATA%\LimeHarness`, creates Start Menu & Desktop shortcuts, and launches LIME Harness Setup.
3. **Offline / manual install:** Download **`LIME-Harness-*-Unified-win-x64.zip`** *(includes LIME Harness, .NET 10, Strata, and DeepSeek Harness)*, extract the entire folder, and run **`LIME Harness.exe`**.
4. Click **Auto-Setup All** on the Setup tab (or switch presets, plugins & MCPs freely and click **Apply & Save**).

### <img src="docs/icons/zap.svg" width="17" height="17" align="absmiddle" alt="" /> Tip for 8 GB VRAM + 32 GB RAM PCs

If Strata feels slow on an 8 GB GPU:
1. Click **Auto-Optimize for Small Cards** (on Setup, Hardware, or **Small Cards** in Strata Tweaks) and press **Apply & Save** — this sets a tight `640 MiB` VRAM reserve, `--kv int8`, `--kv-resident 8192`, `--kv-grow`, `--mtp-q4 proj`, `STRATA_QWEN4_ON_MAIN=1` (2–3x faster spill), `STRATA_ROUTE_PRIOR=1.5`, `STRATA_ROUTE_TAIL_SKIP=5`, async prefetch, and `--ple-io ram` (locks PLE tables in 32 GB RAM to eliminate SSD stalls), while keeping Inkling Full KV Pre-Alloc **OFF** so active experts aren't evicted.
2. Pick an 8 GB-friendly model quant in Strata: **Qwen4-35B-A3B Compact (`.strata`)**, **Inkling-2-Mini SQ-10 (`turbo-max`)**, or **Qwen3.8-Flash-Next Q2_0 / IQ2_XS** — avoid 20+ GB quants (`Ultra` / `UD-Q4_K_XL` / `IQ3_S`) that thrash PCIe.

---

## <img src="docs/icons/wrench.svg" width="20" height="20" align="absmiddle" alt="" /> Build From Source

Requires **.NET 10 SDK** on Windows x64:

```powershell
# Lightweight build (requires .NET 10 Desktop Runtime):
dotnet publish LocalAIStarterPack/LocalAIStarterPack.csproj -c Release -o publish

# Fully self-contained single-file executable (no runtime needed):
dotnet publish LocalAIStarterPack/LocalAIStarterPack.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish-selfcontained
```

---

## <img src="docs/icons/scroll.svg" width="20" height="20" align="absmiddle" alt="" /> License

LIME Harness is **Source-Available — All Rights Reserved (Personal Use Only)**.
- <img src="docs/icons/check.svg" width="15" height="15" align="absmiddle" alt="" /> **Allowed:** Download the source code, build locally for personal use, download official releases, and share links to this repository.
- <img src="docs/icons/x.svg" width="15" height="15" align="absmiddle" alt="" /> **Not Allowed:** Redistributing, republishing, hosting modified builds/derivatives, or commercial use without written permission from **synklein**.

See [LICENSE](LICENSE) for full terms.
