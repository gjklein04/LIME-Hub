# Third-Party Open Source Notices

When built with `scripts/bundle-unified.ps1` (or when running with bundled runtimes), LIME Hub integrates and supervises the following open-source projects:

## 1. Strata (`Niko1221/Strata`)
- **Repository:** https://github.com/Niko1221/Strata
- **License:** MIT License
- **Usage:** Headless local Mixture-of-Experts (MoE) inference host, Strata Control, model downloader, and hardware-tuned C++ inference engines supervised by `StrataHostService`.

## 2. DeepSeek Harness (`deepseek-ai/deepseek-harness`)
- **Repository:** https://github.com/deepseek-ai/deepseek-harness
- **License:** MIT License
- **Usage:** Headless Cordis plugin runtime and web agent workspace supervised by `DshHostService` and embedded inside LIME Hub's **Chat** tab via Microsoft Edge WebView2. All `~/.dsh/profiles/desktop` plugins, skills, and MCP servers continue to run natively under DeepSeek Harness.

## 3. Microsoft Edge WebView2 SDK (`Microsoft.Web.WebView2`)
- **License:** Microsoft Software License Terms (WebView2 SDK)
- **Usage:** Hosts the embedded DeepSeek Harness Chat workspace inside LIME Hub's native Windows desktop frame.
