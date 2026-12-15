# dsh-lime-strata-sync v2.1.0 (LIME Harness Quality & Speed Suite)

Built-in LIME Harness plugin for DeepSeek Harness that boosts local AI output quality while keeping inference fast:

- **Automatic Strata Active-Model Sync**: Pairs with `lime-active-model` in `cordis.patch.yml` so loading/swapping models in Strata routes chat immediately with zero DSH restarts (`/strata`, `strata_status`, `strata_load_model`).
- **Adaptive Reasoning Effort Router**: Dynamically matches `reasoningEffort` (`off`/`low`/`medium`/`high`) to prompt complexity (`/effort`, `lime_route_effort`) so simple Q&A uses Strata's `loop_direct_t1` instant single-pass while hard refactors get full reasoning.
- **Fast Local Repo Symbol Map (`lime_repo_map`, `/repomap`)**: Pure-Node <30 ms outline of classes/functions/methods across C#, TS/JS, Python, Go, Rust, GDScript, and C++ — cuts prompt prefill bloat dramatically.
- **Fast Auto-Verifier (`lime_verify_workspace`, `/verify`)**: Detects the workspace build/lint tool (`dotnet build`, `tsc --noEmit`, `ruff`, `node --check`, `go vet`, `cargo check`), runs via `fastsh` when installed, and returns only concise error lines.
- **Local BM25 Project Memory (`lime_memory_save`, `lime_memory_search`, `/memory`)**: Stores concise workspace decisions and gotchas in `.lime/memory.json` (plus `LIME.md`/`CLAUDE.md`) with <2 ms BM25 retrieval so Strata's KV prefix cache stays hot.
- **Tool-Output Pruner & `<think>`/JSON Repair (`lime_prune_log`)**: Collapses repetitive test/build spam while keeping errors & stack traces, and repairs common local-LLM malformed JSON / leaked `</think>` tool fragments.
