# dsh-lime-strata-sync

Built-in LIME Hub plugin for DeepSeek Harness that automatically keeps DeepSeek Harness synchronized with whichever model is currently loaded in LIME Hub's embedded Strata engine.

- Automatically pairs with `lime-active-model` in `cordis.patch.yml` so swapping models in LIME Hub immediately routes chats to the newly loaded model with zero DSH restarts.
- Exposes `/strata`, `strata_status`, and `strata_load_model` inside DeepSeek Harness.
