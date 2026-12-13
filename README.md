<p align="center">
  <img src="LocalAIStarterPack/Assets/LimeHub.png" width="112" alt="LIME Hub Logo" />
</p>

<h1 align="center">LIME Hub — Local AI Model Environment</h1>

<p align="center">
  A sleek dark &amp; light Windows all-in-one companion suite for <strong>Strata Desktop</strong> &amp; <strong>DeepSeek Harness</strong> — featuring 1-click installation, live <strong>DSH Plugin Hub</strong> (7,900+ plugins), <strong>Skills Hub</strong> (install &amp; create skills), <strong>MCP Server Manager</strong> with prerequisite auto-install, and hardware-smart <strong>8 GB – 24 GB+ VRAM Strata Optimization</strong>.
</p>

<p align="center">
  <a href="https://github.com/gjklein04/LIME-Hub/releases/latest"><strong>⬇ Download Latest Release (Windows x64)</strong></a>
  &nbsp;•&nbsp;
  <a href="https://github.com/gjklein04/LIME-Hub/archive/refs/heads/main.zip"><strong>📦 Download Source Code (.zip)</strong></a>
</p>

---

## ✨ What's Inside LIME Hub

| Tab | What It Does |
| --- | --- |
| **✦ Setup** | Auto-installs or updates **Strata Desktop** & **DeepSeek Harness Desktop**, wires the local Strata API bridge (`127.0.0.1:47831`), installs all 14 Starter Pack plugins (English default, including **Glaude Green Splat**), and auto-tunes Strata for your GPU/CPU/RAM in 1 click. |
| **❖ Plugins & Hub** | Manage your 14 Starter Pack plugins with staged enable/disable toggles, English-only cleanup (`🌐 Clean Non-EN`), drag-and-drop `.zip`/`.tgz` custom addon injection, **and browse/search/1-click install 7,900+ community plugins** from the **DSH Plugin Hub** (`✓ EN Only` default). |
| **◈ Skills Hub** | Manage local `~/.agents/skills` & `~/.dsh/skills`, browse and 1-click install community skills from **skills.sh**, and create or edit your own custom `SKILL.md` skills directly inside LIME Hub. |
| **⬡ MCP Servers** | Stage 1-click toggles & configure MCP servers in DeepSeek Harness (`cordis.patch.yml` with `.bak` backups): **Godot, Unity, Blender, Figma, REA, Roblox Studio, Unreal Engine, Fastsh**, plus **`+ Custom MCP`** (`stdio` / `streamable-http`) and **`↓ Import from PC`**. Auto-installs missing runtimes (**Node.js/npx**, **uv/uvx**, **fastsh**) and packages when you click **Apply & Save**. |
| **⚡ Strata Tweaks** | Full Strata Desktop Tweaks control panel with **Speed**, **ESP & Loop**, **Hidden**, and **All Models** sub-tabs. Click the circled **`?`** beside any feature name to see whether it makes your model **faster**, **slower**, or boosts reliability — plus VRAM & quality impact. Freely switch **`🚀 8GB Turbo`**, **`✦ Best for My PC`**, **`⚡ Max Speed`**, and **`Stock`** without greying out until you click **`✓ Apply & Save`**. |
| **◉ Hardware** | Exact GPU VRAM, physical/logical CPU cores, RAM, and storage detection, full optimizer rationale, dedicated **8 GB VRAM + 32 GB RAM Speed-Up Guide**, and live installer/activity logs. |

### New in this build

- **Self-update** — LIME Hub checks its own GitHub releases at start, and the title-bar **↻** button checks again on every rescan. Press **Check & Update** on the Setup tab, or the **⬆ Update** button when it appears, to ask GitHub for the newest release. A newer build downloads the official release, replaces `LIME Hub.exe` and restarts the app automatically. On the current version it reports that LIME Hub is up to date.
- **MCP Hub** — browse and search the official Model Context Protocol registry inside LIME Hub. Click a server for its full store page, then **Add to DeepSeek Harness**. Prerequisites (Node.js/npx or uv/uvx) install when you press **Apply & Save**.
- **Store pages** — click any plugin, skill or MCP server to expand its full details inline with description, author, version, install source and tags. No extra window opens.
- **Offline Mode** — one toggle on the Setup tab stops all LIME Hub internet access (release checks, auto-update, Plugin Hub, Skills Hub, MCP Hub) and disables network plugins: DSH Plugin Hub, DSH Pocket phone access and DSH Free Web Search. No DeepSeek account sign-in is needed in Offline Mode; only the local Strata bridge is used.
- **Window controls** — borderless window supports resize from every edge, and the page re-lays out live while you drag. There is a maximize/restore button, double-click the title bar, and **F11** full screen (Esc to exit). The hidden non-client frame that caused a black strip at the top is gone.
- **Full feature text** — the `?` feature popup now scrolls and sizes to the text, so no description is cut off.

> ⚠ **Install everything at your own risk.** Plugins, skills and MCP servers come from third parties. LIME Hub does not verify or sandbox them and cannot protect you from malware. Only install content from authors you trust.

---

## 📸 Screenshots

<p align="center">
  <img src="docs/screenshots/01-setup-hub.png" width="49%" alt="LIME Hub Setup Tab" />
  <img src="docs/screenshots/02-plugins-hub.png" width="49%" alt="LIME Hub Plugins & Update All" />
</p>
<p align="center">
  <img src="docs/screenshots/04-mcp-servers.png" width="49%" alt="LIME Hub MCP Servers Tab" />
  <img src="docs/screenshots/04b-mcp-discover.png" width="49%" alt="LIME Hub Discover MCP Hub" />
</p>
<p align="center">
  <img src="docs/screenshots/05-strata-tweaks.png" width="49%" alt="LIME Hub Strata Tweaks" />
  <img src="docs/screenshots/06-hardware.png" width="49%" alt="LIME Hub Hardware & 8GB Turbo Guide" />
</p>

---

## 🚀 Quick Start (Windows 10 / 11 x64)

1. Go to the **[Latest Release](https://github.com/gjklein04/LIME-Hub/releases/latest)**.
2. Download **`LIME-Hub-v1.0.4-win-x64-Portable.zip`** *(recommended — self-contained, no .NET install required, includes the custom Glaude Green Splat theme)* — or **`LIME-Hub-v1.0.4-Lite.exe`** if you already have the .NET 10 Desktop Runtime.
3. Extract the folder and run **`LIME Hub.exe`**.
4. Click **`✦ Auto-Setup All`** on the Setup tab (or switch presets, plugins & MCPs freely and click **`✓ Apply & Save`**).

### ⚡ Tip for 8 GB VRAM + 32 GB RAM PCs
If Strata feels slow on an 8 GB GPU:
1. Click **`🚀 8GB Turbo`** (on Setup, Strata Tweaks, or Hardware tab) and press **`✓ Apply & Save`** — this sets a tight `640 MiB` VRAM reserve, `--kv int8`, `--kv-resident 8192`, `--kv-grow`, `--mtp-q4 proj`, `STRATA_QWEN4_ON_MAIN=1` (2–3× faster spill), `STRATA_ROUTE_PRIOR=1.5`, `STRATA_ROUTE_TAIL_SKIP=5`, async prefetch, and `--ple-io ram` (locks PLE tables in 32 GB RAM to eliminate SSD stalls), while keeping Inkling Full KV Pre-Alloc **OFF** so active experts aren't evicted.
2. Pick an 8 GB-friendly model quant in Strata: **Qwen4-35B-A3B Compact (`.strata`)**, **Inkling-2-Mini SQ-10 (`turbo-max`)**, or **Qwen3.8-Flash-Next Q2_0 / IQ2_XS** — avoid 20+ GB quants (`Ultra` / `UD-Q4_K_XL` / `IQ3_S`) that thrash PCIe.

---

## 🛠 Build From Source

Requires **.NET 10 SDK** on Windows x64:

```powershell
# Lightweight build (requires .NET 10 Desktop Runtime):
dotnet publish LocalAIStarterPack/LocalAIStarterPack.csproj -c Release -o publish

# Fully self-contained single-file executable (no runtime needed):
dotnet publish LocalAIStarterPack/LocalAIStarterPack.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish-selfcontained
```

---

## 📜 License

LIME Hub is **Source-Available — All Rights Reserved (Personal Use Only)**.
- ✅ **Allowed:** Download the source code, build locally for personal use, download official releases, and share links to this repository.
- ❌ **Not Allowed:** Redistributing, republishing, hosting modified builds/derivatives, or commercial use without written permission from **gjklein04**.

See [LICENSE](LICENSE) for full terms.
