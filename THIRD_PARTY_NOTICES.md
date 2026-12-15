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

## 4. Qwen4-35B-A3B Loop adapter
Unified builds include the unmodified [Strata Loop adapter](https://huggingface.co/strata-engine/Qwen4-35B-A3B-Strata/tree/7075570aadec5c33168c9295521d032bc2b83c48) for Alibaba Qwen's Qwen4-35B-A3B under the Apache License 2.0. The license is included in `Adapters/Qwen4-Loop-Apache-2.0.txt` in the bundle and `docs/licenses` in this repository.

## 5. Qwen4-35B-A3B experimental speed projection

LIME includes lilcheaty’s unmodified [Qwen4-35B-A3B refusal projection](https://huggingface.co/lilcheaty/Qwen4-35B-A3B-refusal-projection-gguf/tree/fa9556efc285cb8629fb825810056c9b2407405c), derived from Qwen/Qwen4-35B-A3B, under the Apache License 2.0. The same Apache license text included for the Loop adapter applies to this GGUF. The SHA-256 is `c457b10f1e9996c04fde29cdb7aef5f7d63ab0920785f89b6958f5bb8c0704de`.
