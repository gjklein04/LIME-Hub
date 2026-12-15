using System.Drawing.Drawing2D;
using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private int _guideSubTabIndex; // 0 = Strata, 1 = DeepSeek Harness, 2 = ComfyUI Offline, 3 = Best ComfyUI Models

    private static readonly Lazy<Image?> _showcaseOverviewImage = new(() => LoadEmbeddedShowcaseImage("Showcase:qwen4-tower-pc-overview.jpg"));
    private static readonly Lazy<Image?> _showcaseCloseupImage = new(() => LoadEmbeddedShowcaseImage("Showcase:qwen4-tower-pc-closeup.jpg"));

    private static Image? LoadEmbeddedShowcaseImage(string resourceName)
    {
        try
        {
            using var stream = typeof(MainForm).Assembly.GetManifestResourceStream(resourceName);
            if (stream is null) return null;
            using var raw = Image.FromStream(stream);
            return new Bitmap(raw);
        }
        catch
        {
            return null;
        }
    }

    // ==================== TAB 6: INTERACTIVE SETUP & MODEL GUIDE ====================
    private void BuildGuideTab()
    {
        var p = AppleTheme.Current;
        int y = 0;

        var pageHeader = new StudioPageHeaderControl
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 56),
            Title = LocalizationService.T("header.guide", "Local AI Setup & Model Guide"),
            Subtitle = "Step-by-step instructions for Strata Desktop, DeepSeek Harness, 100% Offline ComfyUI + Blender 3D pipeline & best local models",
        };
        _contentHost.Controls.Add(pageHeader);
        y = pageHeader.Bottom + 4;

        var subTabs = new AppleSegmentedControl
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 32),
            Items =
            [
                "⚡ Strata Desktop",
                "❖ DeepSeek Harness",
                "◆ ComfyUI & 3D Pipeline",
                "★ Best ComfyUI Models",
            ],
            SelectedIndex = _guideSubTabIndex,
        };
        subTabs.SelectedIndexChanged += (_, _) =>
        {
            _guideSubTabIndex = subTabs.SelectedIndex;
            RebuildActiveMainTab();
        };
        _contentHost.Controls.Add(subTabs);
        y = subTabs.Bottom + 10;

        var scroll = new ScrollableContentPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, Math.Max(140, _contentHost.Height - y)),
            AutoScroll = true,
            BackColor = p.WindowBackground,
        };

        int w = Math.Max(320, scroll.Width - SystemInformation.VerticalScrollBarWidth - 6);
        int cy = 0;

        switch (_guideSubTabIndex)
        {
            case 0: cy = BuildStrataGuideSection(scroll, w, cy); break;
            case 1: cy = BuildDshGuideSection(scroll, w, cy); break;
            case 2: cy = BuildComfyGuideSection(scroll, w, cy); break;
            default: cy = BuildBestComfyModelsSection(scroll, w, cy); break;
        }

        // Bottom breathing room
        scroll.Controls.Add(new Panel { Location = new Point(0, cy), Size = new Size(10, 14), BackColor = Color.Transparent });
        _contentHost.Controls.Add(scroll);
    }

    private int BuildStrataGuideSection(ScrollableContentPanel scroll, int w, int y)
    {
        y = AddGuideBanner(
            scroll, w, y,
            "Strata Desktop is your local LLM inference engine (OpenAI-compatible API on http://127.0.0.1:47831/v1).",
            "It runs large Mixture-of-Experts (MoE) models like Qwen4-35B-A3B and Qwen3.8 locally on your GPU + RAM with zero cloud costs.",
            AppleTheme.Current.Green);

        y = AddGuideStepCard(scroll, w, y, "STRATA SETUP STEPS",
        [
            ("1. Install Strata Desktop",
                "Go to Setup and click Auto-Setup All (or Auto-Install next to Strata Desktop). LIME Harness silently installs Strata and wires the local API bridge into DeepSeek Harness."),
            ("2. Download a Model That Fits Your GPU VRAM",
                "Open Strata Desktop → Models and download a quant sized for your card:\n" +
                "• 8 GB VRAM (e.g. RTX 5060 / 4060): Qwen4-35B-A3B Compact (.strata), Inkling-2-Mini SQ-10, or Qwen3.8 Q2_0 / IQ2_XS.\n" +
                "• 12–16 GB VRAM: Qwen4-35B-A3B Q3 / Compact or Qwen3.8-Flash-Next.\n" +
                "• 24 GB+ VRAM (e.g. RTX 3090 / 4090 / 5090): Qwen4-35B-A3B UD-Q4_K_XL or Qwen3.8-Flash-Next IQ3_S."),
            ("3. Run Hardware Auto-Optimization",
                "Back in LIME Harness → Setup, click Auto-Optimize for This PC (or Auto-Optimize for Small Cards on 8–12 GB GPUs) and click Sync Models. LIME Harness tunes --vram-reserve-mib, --pool-workers, --kv int8, --kv-resident, --ple-io ram, and GPU vision automatically."),
            ("4. Pick a Speed Preset in Strata Tweaks",
                "• Lossless Fast: 100% exact model routing + free lossless speedups (best quality-to-speed default).\n" +
                "• Best for My PC: Full hardware-matched profile for your detected GPU/CPU/RAM.\n" +
                "• Small Cards: Tight 640 MiB VRAM reserve + Qwen4 main engine + GPU-prior routing for 8–12 GB cards.\n" +
                "• Max Speed: Maximum decode tok/s (may trade minor accuracy on complex code)."),
        ]);

        y = AddGuideActionStrip(scroll, w, y,
        [
            ("Go to Setup", AppleButtonVariant.Primary, () => _mainTabs.SelectedIndex = 0),
            ("Open Strata Tweaks", AppleButtonVariant.Success, () => _mainTabs.SelectedIndex = 4),
            ("View Hardware Report", AppleButtonVariant.Secondary, () => _mainTabs.SelectedIndex = 5),
        ]);

        return y;
    }

    private int BuildDshGuideSection(ScrollableContentPanel scroll, int w, int y)
    {
        y = AddGuideBanner(
            scroll, w, y,
            "DeepSeek Harness (DSH) is your agentic coding, file editing, MCP & 3D orchestration workspace.",
            "LIME Harness connects DSH directly to your local Strata models, manages plugins/skills/MCPs, and protects against breaking host updates.",
            AppleTheme.Current.InfoBlue);

        y = AddGuideStepCard(scroll, w, y, "DEEPSEEK HARNESS SETUP & POWER WORKFLOW",
        [
            ("1. Install & Complete First-Launch Sign-In",
                "Click Auto-Setup All on Setup to install DeepSeek Harness Desktop. Launch DSH and complete its normal first-time sign-in, then select your local Strata model (e.g. qwen4-35b-a3b-ud-q4_k_xl) in the bottom model picker."),
            ("2. Choose Your Profile (Default vs Max Speed vs Custom)",
                "On Setup → Profile:\n" +
                "• Default: Uses DeepSeek Harness's native Standard mode (most reliable results) + all shipped starter plugins.\n" +
                "• Max Speed: Switches DSH to minimal context + Strata Max Speed and keeps only zero-slowdown/speed-up plugins (LIME Style, Save Token, Context Inspector, Ops, Fastsh).\n" +
                "• + New Profile: Snapshot your own custom Strata + plugin setups anytime."),
            ("3. Manage Plugins, Skills & MCP Servers",
                "• Plugins & Hub: Toggle any starter plugin slider ON (uninstalled starter plugins auto-install on Apply & Save) or browse 7,900+ community plugins.\n" +
                "• Skills Hub: Toggle local skills ON/OFF losslessly with sliders, create custom SKILL.md files, or install from skills.sh.\n" +
                "• MCP Servers: Enable Godot, Unity, Blender, Figma, REA, Roblox Studio, or Unreal — click Test on any row to verify the live MCP JSON-RPC handshake."),
            ("4. Version Compatibility Guard",
                "If a newer DeepSeek Harness release breaks older plugins, click Versions on Setup → DeepSeek Harness to downgrade/switch versions cleanly in 1 click."),
        ]);

        y = AddGuideActionStrip(scroll, w, y,
        [
            ("Open Plugins & Hub", AppleButtonVariant.Primary, () => _mainTabs.SelectedIndex = 1),
            ("Open Skills Hub", AppleButtonVariant.Secondary, () => _mainTabs.SelectedIndex = 2),
            ("Open MCP Servers", AppleButtonVariant.Success, () => _mainTabs.SelectedIndex = 3),
        ]);

        return y;
    }

    private int BuildComfyGuideSection(ScrollableContentPanel scroll, int w, int y)
    {
        y = AddGuideBanner(
            scroll, w, y,
            "100% Free & Offline — Skip 'api_*' Cloud Templates (No Sign-In Needed!)",
            "ComfyUI puts paid cloud 'api_*' templates at the top of the 3D Model list — those ask you to sign in. Ignore them! Scroll to the BOTTOM of the 3D Model list and pick local templates like 'Hunyuan3D 2.1' or 'Hunyuan3D 2.0' for 100% free offline generation.",
            AppleTheme.Current.Orange);

        y = AddComfyShowcaseCard(scroll, w, y);

        y = AddGuideStepCard(scroll, w, y, "COMFYUI → BLENDER → GAME ENGINE PIPELINE (RECOMMENDED WORKFLOW)",
        [
            ("Step 1: Generate the Base 3D Mesh in ComfyUI (Free & Offline)",
                "LLMs like Qwen4-35B struggle to hand-code complex 3D vertices from scratch in Blender. Let ComfyUI (running Hunyuan3D 2.1 or TRELLIS locally) sculpt the base textured .glb mesh in ~10–20 seconds!"),
            ("Step 2: Clean, Smooth & Refine Textures in Blender (via Blender MCP)",
                "Once ComfyUI saves the .glb into .comfyui-outputs/, ask Qwen4-35B to import it into Blender via Blender MCP to:\n" +
                "• Center the origin (Z = 0) and scale to real-world meters,\n" +
                "• Apply smooth shading / weighted normals and clean/decimate dense AI triangles to game-ready polycounts (5k–20k tris),\n" +
                "• Tweak PBR materials (Roughness, Metallic, normal strength) and export clean .glb / .fbx."),
            ("Step 3: Drop Straight into Godot, Unity, Unreal, or Roblox",
                "Use LIME Harness's Game Engine MCP servers so Qwen4-35B places your cleaned, textured .glb straight into your scene and writes the gameplay scripts."),
        ]);

        y = AddGuideStepCard(scroll, w, y, "ONE-CLICK LIME HARNESS SETUP (ZERO MANUAL COMFYUI WIRING NEEDED!)",
        [
            ("1. Click 'Setup 3D Pack' (Below or on Setup Tab)",
                "LIME Harness automatically handles everything in 1 click:\n" +
                "• Installs ComfyUI Desktop (if missing),\n" +
                "• Downloads the 100% free, zero-login offline Text-to-3D models (Hunyuan3D 2.1 + FLUX.1 [schnell] FP8) straight into ComfyUI's checkpoints folder (skipping any file you already have),\n" +
                "• Installs & enables the autonomous dsh-comfyui-bridge v2.0 plugin in DeepSeek Harness."),
            ("2. Just Ask Qwen4 in DeepSeek Harness — DSH Manages Everything!",
                "You never even have to open ComfyUI or wire a workflow manually! Just tell Qwen4-35B:\n" +
                "\"Generate a 3D medieval Japanese stone lantern using ComfyUI Text-to-3D, then import it into Blender to smooth, decimate, and refine the textures.\""),
            ("3. Automatic Single-GPU VRAM Handoff & Auto-Launch (Zero GPU Overload!)",
                "When Qwen4-35B calls comfyui_text_to_3d, dsh-comfyui-bridge v2.0 automatically:\n" +
                "① Auto-launches ComfyUI if closed → ② Unloads Qwen4-35B from Strata (freeing full GPU VRAM) → ③ Generates a clean concept render (FLUX Schnell) & frees VRAM → ④ Generates the 3D .glb mesh (Hunyuan3D 2.1) & frees ComfyUI VRAM → ⑤ Reloads Qwen4-35B in Strata automatically!"),
            ("4. Useful Slash Commands Inside DeepSeek Harness",
                "Type /comfyui to inspect offline 3D readiness & VRAM handoff, /comfyui start to boot ComfyUI, or /comfyui free to manually unload ComfyUI VRAM."),
        ]);

        y = AddGuideActionStrip(scroll, w, y,
        [
            ("Setup 3D Pack (1-Click)", AppleButtonVariant.Primary, async () => await SetupFullOfflineTextTo3DPackAsync()),
            (_appsSnap.ComfyHasTrellis2 ? "TRELLIS.2 PBR Ready ✓" : "Install TRELLIS.2 PBR (4B)",
                AppleButtonVariant.Success,
                async () => await InstallTrellis2WithUiAsync()),
            (_appsSnap.ComfyUiInstalled ? "Launch ComfyUI" : "Install ComfyUI Only",
                AppleButtonVariant.Secondary,
                async () =>
                {
                    if (_appsSnap.ComfyUiInstalled) await LaunchOrRestartComfyUiWithUiAsync();
                    else await InstallOrUpdateComfyUiAsync();
                }),
            ("See Best ComfyUI Models →", AppleButtonVariant.Secondary, () => { _guideSubTabIndex = 3; RebuildActiveMainTab(); }),
        ]);

        return y;
    }

    private int BuildBestComfyModelsSection(ScrollableContentPanel scroll, int w, int y)
    {
        y = AddGuideBanner(
            scroll, w, y,
            "Best 100% Free, Local, Offline Models for ComfyUI (Zero Sign-In Required)",
            "All models below run locally on your own GPU with zero subscriptions or API keys. Avoid any ComfyUI template prefixed with 'api_'.",
            AppleTheme.Current.Green);

        y = AddModelCatalogCard(scroll, w, y, "BEST LOCAL 3D MODEL GENERATORS (IMAGE → TEXTURED .GLB / .OBJ)",
        [
            ("Hunyuan3D 2.1", "Built-in Template: 3d_hunyuan3d-v2.1", "12–24 GB VRAM", AppleBadgeTone.Green,
                "Best built-in local 3D generator in ComfyUI right out of the box. Sharp geometry + high-resolution PBR textures from a single reference image. Zero custom nodes needed!"),
            ("Hunyuan3D 2.0 / 2.0 MV Turbo", "Built-in: 3d_hunyuan3d_multiview_to_model_turbo", "10–16 GB VRAM", AppleBadgeTone.Green,
                "Fast built-in single-view and multi-view 3D mesh generator. Turbo variant generates clean game prop base meshes rapidly on mid-range and 24 GB GPUs."),
            ("TRELLIS / TRELLIS 2 (Microsoft)", "ComfyUI Custom Nodes • MIT License", "12–16 GB VRAM", AppleBadgeTone.Blue,
                "Fastest open-source structured-latent 3D model (~5–17s) with full PBR channels (Color, Metallic, Roughness) and permissive MIT license for commercial games."),
        ]);

        y = AddModelCatalogCard(scroll, w, y, "BEST LOCAL IMAGE MODELS (CONCEPT ART, TEXTURES & 3D INPUT IMAGES)",
        [
            ("FLUX.1 [schnell] (FP8 / GGUF)", "4-Step Ultra-Fast • Apache 2.0", "8–12 GB VRAM", AppleBadgeTone.Green,
                "Generates crisp, centered concept renders in 4 steps (~2 seconds on RTX 3090) — ideal for feeding clean isolated prop images into Hunyuan3D 2.1 or TRELLIS."),
            ("FLUX.1 [dev] (FP8 / Q4–Q8 GGUF)", "20-Step Studio Quality", "12–24 GB VRAM", AppleBadgeTone.Blue,
                "Top-tier local lighting, materials, and prompt accuracy for hero concept art, environment backdrops, and detailed game textures."),
            ("SDXL / Juggernaut XL / Illustrious XL", "Small-Card Friendly • Huge LoRA Ecosystem", "6–8 GB VRAM", AppleBadgeTone.Green,
                "Runs super fast even on 8 GB GPUs (RTX 4060 / 5060) with thousands of free stylized, anime, pixel-art, and PBR texture LoRAs."),
            ("Qwen-Image / HiDream-I1", "Modern Text & Layout Rendering", "12–24 GB VRAM", AppleBadgeTone.Blue,
                "Best free local models when you need accurate in-image text, UI mockups, signs, posters, or game logos."),
        ]);

        y = AddModelCatalogCard(scroll, w, y, "BEST LOCAL VIDEO, UPSCALING & 3D CLEANUP HELPERS",
        [
            ("RMBG-2.0 / BiRefNet (Background Removal)", "Essential Before Image → 3D!", "< 2 GB VRAM", AppleBadgeTone.Green,
                "Cleanly strips backgrounds from concept images before sending them to Hunyuan3D / TRELLIS — dramatically reduces floating artifacts on generated 3D meshes."),
            ("4x-UltraSharp / Real-ESRGAN 4x", "Texture & Sprite Upscaler", "< 1 GB VRAM", AppleBadgeTone.Green,
                "Ultra-fast local 4× upscaler for sharpening game textures, UI icons, and rendered concept sheets."),
            ("Wan 2.1 / Wan 2.2 (1.3B or 14B FP8)", "Local Video Generation", "8–24 GB VRAM", AppleBadgeTone.Neutral,
                "Leading open-source local text/image-to-video models (1.3B runs on 8 GB cards; 14B FP8 shines on 24 GB GPUs) + LTX-Video for fast previews."),
        ]);

        y = AddGuideActionStrip(scroll, w, y,
        [
            ("← Back to ComfyUI Pipeline", AppleButtonVariant.Secondary, () => { _guideSubTabIndex = 2; RebuildActiveMainTab(); }),
            (_appsSnap.ComfyUiInstalled ? "Launch ComfyUI" : "Install ComfyUI",
                AppleButtonVariant.Primary,
                async () =>
                {
                    if (_appsSnap.ComfyUiInstalled) await LaunchOrRestartComfyUiWithUiAsync();
                    else await InstallOrUpdateComfyUiAsync();
                }),
        ]);

        return y;
    }

    private int AddComfyShowcaseCard(ScrollableContentPanel scroll, int w, int y)
    {
        var lbl = CreateSectionLabel("LOCAL 3D SHOWCASE — QWEN4-35B-A3B + COMFYUI + BLENDER", Math.Max(220, w - 12));
        lbl.Location = new Point(6, y);
        scroll.Controls.Add(lbl);
        y += 20;

        const int padX = 16;
        const int gap = 14;
        const string title = "Custom RGB Gaming PC Tower (Zero Cloud APIs)";
        const string subtitle = "Produced locally from a generic prompt via LIME Harness — exported as .blend & .stl";
        const string badgeText = "Qwen4-35B-A3B • Local";

        int innerW = Math.Max(220, w - padX * 2);
        int subH = MeasureWrappedHeight(subtitle, innerW, 8.1f, FontStyle.Regular);
        int headerH = 12 + 22 + subH + 10;

        int maxTile = Math.Max(110, (innerW - gap) / 2);
        int tileSize = Math.Min(maxTile, 264);
        int totalH = headerH + tileSize + 24 + 12;

        var card = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, totalH),
            DrawRowDividers = false,
        };
        card.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;

            using var tf = AppleTheme.MakeFont(9.3f, FontStyle.Bold);
            using var sf = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
            using var cf = AppleTheme.MakeFont(7.8f, FontStyle.Regular);
            using var badgeFont = AppleTheme.MakeFont(7.4f, FontStyle.Bold);

            var bSz = TextRenderer.MeasureText(g, badgeText, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
            int pillW = bSz.Width + 18;
            int pillH = 20;
            var pillRect = new RectangleF(card.Width - padX - pillW, 12, pillW, pillH);
            AppleBadge.DrawPill(g, pillRect, badgeText, AppleBadgeTone.Green, badgeFont, showDot: true);

            int titleW = Math.Max(120, (int)pillRect.Left - padX - 10);
            TextRenderer.DrawText(g, title, tf, new Rectangle(padX, 11, titleW, 22), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, subtitle, sf, new Rectangle(padX, 34, innerW, subH), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

            int rowW = tileSize * 2 + gap;
            int startX = Math.Max(padX, (card.Width - rowW) / 2);
            int imgY = headerH;

            DrawShowcaseTile(g, _showcaseOverviewImage.Value, new Rectangle(startX, imgY, tileSize, tileSize), "3/4 Exterior View", cf, p);
            DrawShowcaseTile(g, _showcaseCloseupImage.Value, new Rectangle(startX + tileSize + gap, imgY, tileSize, tileSize), "Interior Hardware Close-Up", cf, p);
        };

        scroll.Controls.Add(card);
        return card.Bottom + 14;
    }

    private static void DrawShowcaseTile(Graphics g, Image? img, Rectangle rect, string caption, Font captionFont, ApplePalette p)
    {
        var rectF = new RectangleF(rect.X, rect.Y, rect.Width, rect.Height);
        using var clipPath = AppleTheme.RoundedRect(rectF, 10f);

        var state = g.Save();
        g.SetClip(clipPath);
        using (var bg = new SolidBrush(p.ShellBackground))
            g.FillRectangle(bg, rect);

        if (img is not null && img.Width > 0 && img.Height > 0)
        {
            float scale = Math.Min((float)rect.Width / img.Width, (float)rect.Height / img.Height);
            float dw = img.Width * scale;
            float dh = img.Height * scale;
            float dx = rect.X + (rect.Width - dw) / 2f;
            float dy = rect.Y + (rect.Height - dh) / 2f;

            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(img, dx, dy, dw, dh);
        }
        g.Restore(state);

        using var borderPen = new Pen(p.CardBorder, 1f);
        g.DrawPath(borderPen, clipPath);

        TextRenderer.DrawText(g, caption, captionFont, new Rectangle(rect.X, rect.Bottom + 4, rect.Width, 18), p.TextSecondary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private int AddGuideBanner(ScrollableContentPanel scroll, int w, int y, string title, string body, Color accent)
    {
        int cardH = MeasureWrappedHeight(body, w - 36, 8.2f, FontStyle.Regular) + 38;
        var card = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, Math.Max(62, cardH)),
            DrawRowDividers = false,
        };
        card.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;

            using var bar = new SolidBrush(accent);
            g.FillRectangle(bar, 1, 10, 4, card.Height - 20);

            using var tf = AppleTheme.MakeFont(9.4f, FontStyle.Bold);
            using var bf = AppleTheme.MakeFont(8.2f, FontStyle.Regular);
            TextRenderer.DrawText(g, title, tf, new Rectangle(16, 10, card.Width - 28, 22), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, body, bf, new Rectangle(16, 33, card.Width - 28, card.Height - 40), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        };
        scroll.Controls.Add(card);
        return card.Bottom + 12;
    }

    private int AddGuideStepCard(ScrollableContentPanel scroll, int w, int y, string sectionTitle, (string Title, string Body)[] steps)
    {
        var lbl = CreateSectionLabel(sectionTitle, Math.Max(220, w - 12));
        lbl.Location = new Point(6, y);
        scroll.Controls.Add(lbl);
        y += 20;

        int padX = 16;
        int innerW = Math.Max(200, w - padX * 2);
        var heights = new int[steps.Length];
        int totalH = 8;
        for (int i = 0; i < steps.Length; i++)
        {
            int bodyH = MeasureWrappedHeight(steps[i].Body, innerW, 8.2f, FontStyle.Regular);
            heights[i] = 24 + bodyH + 16;
            totalH += heights[i];
        }

        var card = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, totalH),
            DrawRowDividers = false,
        };
        card.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            using var tf = AppleTheme.MakeFont(9.1f, FontStyle.Bold);
            using var bf = AppleTheme.MakeFont(8.2f, FontStyle.Regular);
            using var divPen = new Pen(p.CardDivider, 1f);

            int ry = 4;
            for (int i = 0; i < steps.Length; i++)
            {
                if (i > 0)
                    g.DrawLine(divPen, padX, ry, card.Width - padX, ry);

                TextRenderer.DrawText(g, steps[i].Title, tf, new Rectangle(padX, ry + 8, innerW, 20), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, steps[i].Body, bf, new Rectangle(padX, ry + 29, innerW, heights[i] - 34), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                ry += heights[i];
            }
        };
        scroll.Controls.Add(card);
        return card.Bottom + 14;
    }

    private int AddModelCatalogCard(
        ScrollableContentPanel scroll,
        int w,
        int y,
        string sectionTitle,
        (string Name, string Tag, string VramBadge, AppleBadgeTone Tone, string Summary)[] models)
    {
        var lbl = CreateSectionLabel(sectionTitle, Math.Max(220, w - 12));
        lbl.Location = new Point(6, y);
        scroll.Controls.Add(lbl);
        y += 20;

        int padX = 16;
        int innerW = Math.Max(200, w - padX * 2);
        var heights = new int[models.Length];
        int totalH = 8;
        for (int i = 0; i < models.Length; i++)
        {
            int bodyH = MeasureWrappedHeight(models[i].Summary, innerW, 8.1f, FontStyle.Regular);
            heights[i] = 42 + bodyH + 14;
            totalH += heights[i];
        }

        var card = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, totalH),
            DrawRowDividers = false,
        };
        card.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            using var tf = AppleTheme.MakeFont(9.3f, FontStyle.Bold);
            using var mf = AppleTheme.MakeFont(7.7f, FontStyle.Regular);
            using var bf = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
            using var badgeFont = AppleTheme.MakeFont(7.5f, FontStyle.Bold);
            using var divPen = new Pen(p.CardDivider, 1f);

            int ry = 4;
            for (int i = 0; i < models.Length; i++)
            {
                if (i > 0)
                    g.DrawLine(divPen, padX, ry, card.Width - padX, ry);

                var m = models[i];
                var bSz = TextRenderer.MeasureText(g, m.VramBadge, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
                int pillW = bSz.Width + 18;
                int pillH = 20;
                var pillRect = new RectangleF(card.Width - padX - pillW, ry + 9, pillW, pillH);
                AppleBadge.DrawPill(g, pillRect, m.VramBadge, m.Tone, badgeFont, showDot: false);

                int titleW = Math.Max(120, (int)pillRect.Left - padX - 10);
                TextRenderer.DrawText(g, m.Name, tf, new Rectangle(padX, ry + 7, titleW, 20), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, m.Tag, mf, new Rectangle(padX, ry + 26, titleW, 16), p.AccentBlue,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, m.Summary, bf, new Rectangle(padX, ry + 44, innerW, heights[i] - 50), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

                ry += heights[i];
            }
        };
        scroll.Controls.Add(card);
        return card.Bottom + 14;
    }

    private int AddGuideActionStrip(ScrollableContentPanel scroll, int w, int y, (string Label, AppleButtonVariant Variant, Action OnClick)[] actions)
    {
        int x = 0;
        foreach (var act in actions)
        {
            var captured = act.OnClick;
            int bw = Math.Max(126, act.Label.Length * 7 + 30);
            if (x + bw > w) break;
            var btn = new AppleButton
            {
                Text = act.Label,
                Variant = act.Variant,
                CornerRadius = 8f,
                FontSizePt = 8.2f,
                Size = new Size(bw, 32),
                Location = new Point(x, y),
                Enabled = !_isBusy,
            };
            btn.Click += (_, _) => captured();
            scroll.Controls.Add(btn);
            x = btn.Right + 8;
        }
        return y + 40;
    }

    private static int MeasureWrappedHeight(string text, int maxWidth, float fontPt, FontStyle style)
    {
        using var font = AppleTheme.MakeFont(fontPt, style);
        var sz = TextRenderer.MeasureText(
            text,
            font,
            new Size(Math.Max(120, maxWidth), int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        return sz.Height + 4;
    }
}
