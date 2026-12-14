import Schema from "@deepseek-ai/schemastery";
import { defineTool } from "@deepseek-ai/dsh-tools";

export const name = "lime-strata-sync";
export const inject = [];

export const Config = Schema.object({
  enabled: Schema.boolean().default(true),
  strataUrl: Schema.string().default("http://127.0.0.1:47831"),
  autoSyncDefaultModel: Schema.boolean().default(true),
  autoLoadLastModelWhenIdle: Schema.boolean().default(true),
  pollIntervalMs: Schema.number().default(4000),
});

const JSON_TEXT = {
  schema: { type: "string" },
  render: (_args, value) => [{ type: "text", text: value }],
};

function baseUrlOf(config) {
  return (config?.strataUrl || process.env.STRATA_URL || "http://127.0.0.1:47831").trim().replace(/\/+$/, "");
}

async function fetchJson(url, options = {}, timeoutMs = 4000) {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    const res = await fetch(url, { ...options, signal: controller.signal });
    const text = await res.text();
    let json = null;
    try {
      json = JSON.parse(text);
    } catch {
      json = null;
    }
    return { ok: res.ok, status: res.status, json, text };
  } catch (err) {
    return { ok: false, status: 0, json: null, text: String(err?.message || err) };
  } finally {
    clearTimeout(timer);
  }
}

async function readStrataState(baseUrl) {
  const native = await fetchJson(`${baseUrl}/api/native`, {}, 3500);
  if (!native.ok || !native.json) {
    return { online: false, error: native.text || "Strata host offline" };
  }

  const root = native.json;
  const instances = Array.isArray(root.instances) ? root.instances : [];
  const defaultId = root.defaultId || null;
  const active =
    instances.find((i) => i.id === defaultId && i.status === "ready") ||
    instances.find((i) => i.status === "ready") ||
    instances.find((i) => i.status === "loading") ||
    null;

  const installed = Array.isArray(root.installed?.models) ? root.installed.models : [];
  return {
    online: true,
    available: Boolean(root.available),
    defaultId,
    active,
    instances,
    installed,
  };
}

export function apply(ctx, config) {
  if (config?.enabled === false) return;

  const baseUrl = baseUrlOf(config);
  let lastSyncedModelId = null;
  let lastKnownReadyModel = null;

  async function syncActiveModelOnce() {
    const state = await readStrataState(baseUrl);
    if (!state.online) return state;

    const activeReady =
      state.instances.find((i) => i.id === state.defaultId && i.status === "ready") ||
      state.instances.find((i) => i.status === "ready");

    if (activeReady?.model) {
      lastKnownReadyModel = activeReady.model;
    }

    if (config?.autoSyncDefaultModel !== false && activeReady?.apiModelId) {
      const targetModel =
        state.instances.filter((i) => i.status === "ready").length > 1
          ? activeReady.apiModelId
          : "lime-active-model";

      if (targetModel !== lastSyncedModelId) {
        const defaultSvc = ctx.get?.("agentDefaultModel");
        if (defaultSvc && typeof defaultSvc.saveSelection === "function") {
          try {
            const current = typeof defaultSvc.currentSelection === "function" ? defaultSvc.currentSelection() : null;
            if (!current || current.provider === "strata") {
              await defaultSvc.saveSelection({
                provider: "strata",
                model: targetModel,
                ...(current?.reasoningEffort ? { reasoningEffort: current.reasoningEffort } : {}),
              });
              lastSyncedModelId = targetModel;
            }
          } catch {
            // Non-fatal: Strata gateway still auto-routes lime-active-model
          }
        }
      }
    }

    return state;
  }

  // Periodic background sync (purely loopback)
  const intervalMs = Math.max(2000, Number(config?.pollIntervalMs) || 4000);
  const timer = setInterval(() => {
    void syncActiveModelOnce().catch(() => {});
  }, intervalMs);
  if (typeof timer.unref === "function") timer.unref();

  ctx.effect?.(() => () => clearInterval(timer), "lime-strata-sync: poll timer");
  void syncActiveModelOnce().catch(() => {});

  // Register Strata status & live model switcher tools for the agent
  ctx.inject?.(["tools"], (scope) => {
    const statusTool = defineTool({
      name: "strata_status",
      description: "Inspect LIME Hub's local Strata inference host: active loaded model, installed models, and vision capability.",
      parameters: Schema.object({}),
      output: JSON_TEXT,
      async execute() {
        const state = await readStrataState(baseUrl);
        return JSON.stringify(
          {
            online: state.online,
            activeModel: state.active
              ? {
                  id: state.active.id,
                  model: state.active.model,
                  apiModelId: state.active.apiModelId,
                  status: state.active.status,
                  vision: Boolean(state.active.vision),
                }
              : null,
            installedModels: (state.installed || []).map((m) => ({
              model: m.model,
              ready: Boolean(m.ready),
              vision: Boolean(m.visionPrepared),
            })),
          },
          null,
          2,
        );
      },
    });

    const switchTool = defineTool({
      name: "strata_load_model",
      description: "Load or switch the active local model inside LIME Hub's Strata engine.",
      parameters: Schema.object({
        model: Schema.string().description("Installed Strata model ID to load (leave empty to reload the last active or first ready model).").default(""),
      }),
      output: JSON_TEXT,
      async execute({ model }) {
        const state = await readStrataState(baseUrl);
        if (!state.online) {
          return JSON.stringify({ ok: false, error: "Strata host is offline at " + baseUrl });
        }

        const target =
          (model || "").trim() ||
          lastKnownReadyModel ||
          state.installed.find((m) => m.ready)?.model;

        if (!target) {
          return JSON.stringify({ ok: false, error: "No installed ready Strata model found. Download one in LIME Hub → Strata & Models." });
        }

        for (const inst of state.instances) {
          if (inst.model !== target && inst.status !== "error") {
            await fetchJson(`${baseUrl}/api/native/instances/${encodeURIComponent(inst.id)}/unload`, { method: "POST", body: "{}" }, 10000);
          }
        }

        const op = await fetchJson(
          `${baseUrl}/api/native/operations`,
          {
            method: "POST",
            headers: { "content-type": "application/json" },
            body: JSON.stringify({ kind: "load", args: { model: target } }),
          },
          10000,
        );

        return JSON.stringify({ ok: op.ok, requestedModel: target, response: op.json || op.text });
      },
    });

    scope.tools.register(statusTool);
    scope.tools.register(switchTool);
  });

  // Register /strata slash command in DSH chat
  ctx.inject?.(["commands"], (scope) => {
    if (typeof scope.commands?.register !== "function") return;
    scope.commands.register({
      name: "strata",
      description: "Show currently loaded Strata local model and installed models",
      async execute() {
        const state = await readStrataState(baseUrl);
        if (!state.online) {
          return `Strata host is offline (${baseUrl}). Open LIME Hub → Strata & Models to start it.`;
        }
        const activeText = state.active
          ? `${state.active.apiModelId || state.active.model} (${state.active.status}${state.active.vision ? ", vision" : ""})`
          : "None loaded";
        const installedText = (state.installed || [])
          .map((m) => `- ${m.model} (${m.ready ? "ready" : "incomplete"})`)
          .join("\n");
        return `**LIME Hub Strata Engine**\n- Active Model: \`${activeText}\`\n- Auto-Route ID: \`lime-active-model\`\n\n**Installed Models:**\n${installedText || "(none yet — download one in Strata & Models)"}`;
      },
    });
  });
}
