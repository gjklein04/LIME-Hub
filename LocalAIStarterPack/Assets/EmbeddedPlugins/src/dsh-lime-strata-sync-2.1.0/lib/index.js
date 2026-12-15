import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import { execFile } from "node:child_process";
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
  effortMode: Schema.string().default("auto"), // "auto" | "off" | "low" | "medium" | "high"
  samplingPreset: Schema.string().default("balanced"), // "code" | "balanced" | "creative"
  autoVerifyOnEdit: Schema.boolean().default(true),
  projectMemoryEnabled: Schema.boolean().default(true),
  toolOutputPrunerEnabled: Schema.boolean().default(true),
});

const JSON_TEXT = {
  schema: { type: "string" },
  render: (_args, value) => [{ type: "text", text: value }],
};

const SAMPLING_PRESETS = {
  code: { temperature: 0.2, top_p: 0.9, label: "Code (Temp 0.2 · Sharp & Deterministic)" },
  balanced: { temperature: 0.6, top_p: 0.95, label: "Balanced (Temp 0.6 · General & Chat)" },
  creative: { temperature: 0.85, top_p: 0.95, label: "Creative (Temp 0.85 · Writing & Ideas)" },
};

const SKIP_DIRS = new Set([
  ".git",
  ".hg",
  ".svn",
  "node_modules",
  "bin",
  "obj",
  "dist",
  "build",
  "out",
  ".next",
  ".venv",
  "venv",
  "__pycache__",
  "target",
  ".idea",
  ".vs",
  ".vscode",
  "coverage",
  "vendor",
]);

const CODE_EXTS = new Set([
  ".cs",
  ".ts",
  ".tsx",
  ".js",
  ".jsx",
  ".mjs",
  ".cjs",
  ".py",
  ".go",
  ".rs",
  ".gd",
  ".cpp",
  ".cc",
  ".c",
  ".h",
  ".hpp",
  ".java",
  ".kt",
  ".ps1",
]);

function baseUrlOf(config) {
  return (config?.strataUrl || process.env.STRATA_URL || "http://127.0.0.1:47831").trim().replace(/\/+$/, "");
}

function normalizeEffort(value) {
  const v = String(value || "").trim().toLowerCase();
  if (v === "auto" || v === "off" || v === "low" || v === "medium" || v === "high") return v;
  if (v === "fast" || v === "instant" || v === "none") return "off";
  if (v === "deep" || v === "max") return "high";
  return "auto";
}

function normalizeSampling(value) {
  const v = String(value || "").trim().toLowerCase();
  if (v === "code" || v === "balanced" || v === "creative") return v;
  if (v === "coding" || v === "precise" || v === "deterministic") return "code";
  return "balanced";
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

// ==================== 1. ADAPTIVE REASONING EFFORT CLASSIFIER (<1 ms) ====================
export function classifyPromptEffort(prompt) {
  const text = String(prompt || "").trim();
  if (!text) return { effort: "low", reason: "Empty prompt" };
  const lower = text.toLowerCase();
  const len = text.length;

  // Deep reasoning triggers: multi-file refactors, architecture, debugging traces, audits, swarm
  const deepRe =
    /\/lime-swarm|stack\s*trace|exception:|traceback|deadlock|race\s+condition|memory\s+leak|architect|refactor\s+across|security\s+audit|root\s+cause|debug\s+why|migration|optimize\s+performance|benchmark|prove|algorithm/i;
  if (deepRe.test(text) || len > 900 || (text.match(/```/g) || []).length >= 2) {
    return { effort: "high", reason: "Complex debugging, architecture, or multi-block request" };
  }

  // Instant single-pass triggers (pairs with Strata loop_direct_t1 bypass!)
  const trivialRe =
    /^(hi|hello|hey|thanks|thank you|ok|yes|no|sure|what\s+is|what's|who\s+is|define|translate|summarize\s+in\s+one|rename\s+\w+\s+to\s+\w+|format\s+this|fix\s+typo|commit\s+message)\b/i;
  if (len < 110 && trivialRe.test(lower) && !/debug|error|fail|crash|bug|refactor/.test(lower)) {
    return { effort: "off", reason: "Simple Q&A or trivial edit — single-pass fast path" };
  }

  // Standard coding / single-file edit
  const mediumRe =
    /\b(implement|add|create|write|update|fix|test|build|edit|patch|endpoint|component|function|class|script|sql|regex|css|html)\b/i;
  if (mediumRe.test(lower) || len > 240) {
    return { effort: "medium", reason: "Standard implementation or focused edit" };
  }

  return { effort: "low", reason: "Short informational query" };
}

// ==================== 2. TOOL-OUTPUT PRUNER & JSON/<think> REPAIR ====================
export function repairJsonAndStripThink(raw) {
  if (typeof raw !== "string") return { repaired: raw, changed: false };
  let s = raw;
  const original = s;

  // Strip leaked <think>...</think> blocks or stray closing </think> tags
  s = s.replace(/<think>[\s\S]*?<\/think>/gi, "").replace(/<\/?think>/gi, "").trim();

  // Strip surrounding markdown ```json ... ``` fences if the entire payload is fenced
  const fence = s.match(/^```(?:json)?\s*\r?\n([\s\S]*?)\r?\n```$/i);
  if (fence) s = fence[1].trim();

  // Remove trailing commas before } or ] (common local-LLM JSON error)
  s = s.replace(/,\s*([}\]])/g, "$1");

  return { repaired: s, changed: s !== original };
}

export function pruneLogOutput(rawText, maxLines = 120) {
  const text = String(rawText || "");
  const lines = text.split(/\r?\n/);
  if (lines.length <= maxLines) {
    return { text, originalLines: lines.length, keptLines: lines.length, pruned: false };
  }

  const importantRe =
    /\b(error|err!|fail|failed|fatal|exception|traceback|panic|warning\s+[A-Z]+\d+|CS\d{4}|TS\d{4}|AssertionError|SyntaxError|TypeError|ReferenceError|ENOENT|cannot find|not found|exit code [1-9])\b/i;
  const noiseRe =
    /^\s*(\[?\s*\d+\s*%|\.\.\.|PASS\b|ok\s+\d+|✓|✔|Determining projects to restore|Restored |Skipping |Downloading |Fetching |Compiling |Built in)/i;

  const headCount = Math.min(20, Math.floor(maxLines * 0.2));
  const tailCount = Math.min(35, Math.floor(maxLines * 0.35));
  const head = lines.slice(0, headCount);
  const tailStart = Math.max(headCount, lines.length - tailCount);
  const tail = lines.slice(tailStart);

  const middleImportant = [];
  const budget = Math.max(10, maxLines - head.length - tail.length - 2);
  let collapsed = 0;

  for (let i = headCount; i < tailStart; i++) {
    const line = lines[i];
    if (importantRe.test(line) && !noiseRe.test(line)) {
      if (middleImportant.length < budget) {
        middleImportant.push(line);
      } else {
        collapsed++;
      }
    } else {
      collapsed++;
    }
  }

  const out = [...head];
  if (collapsed > 0) {
    out.push(`... [LIME Log Pruner collapsed ${collapsed} verbose/passing lines to protect KV cache] ...`);
  }
  out.push(...middleImportant);
  out.push(...tail);

  return {
    text: out.join("\n"),
    originalLines: lines.length,
    keptLines: out.length,
    pruned: true,
  };
}

// ==================== 3. FAST LOCAL REPO SYMBOL MAP (<30 ms) ====================
function extractSymbolsFromContent(ext, content) {
  const symbols = [];
  const lines = content.split(/\r?\n/);
  for (let i = 0; i < lines.length && symbols.length < 36; i++) {
    const line = lines[i];
    if (line.length > 220) continue;
    let m = null;
    if (ext === ".cs" || ext === ".java" || ext === ".kt") {
      m = line.match(
        /^\s*(?:public|private|protected|internal|static|sealed|abstract|partial|async|override|virtual|readonly|\s)*(class|struct|record|interface|enum)\s+([A-Za-z_][A-Za-z0-9_<>, ]*)/,
      );
      if (!m) {
        m = line.match(
          /^\s*(?:public|private|protected|internal|static|async|override|virtual|sealed|\s)+[A-Za-z0-9_<>,?.\[\]]+\s+([A-Za-z_][A-Za-z0-9_]*)\s*\([^;]*\)\s*(?:=>|\{|$)/,
        );
        if (m && !/^(if|for|foreach|while|switch|catch|using|lock|return)$/.test(m[1])) {
          symbols.push(`L${i + 1}: fn ${m[1]}()`);
          continue;
        }
        m = null;
      }
    } else if (ext === ".py") {
      m = line.match(/^\s*(?:async\s+)?(def|class)\s+([A-Za-z_][A-Za-z0-9_]*)/);
    } else if (ext === ".go") {
      m = line.match(/^\s*(func|type)\s+(?:\([^)]+\)\s*)?([A-Za-z_][A-Za-z0-9_]*)/);
    } else if (ext === ".rs") {
      m = line.match(/^\s*(?:pub(?:\([^)]*\))?\s+)?(?:async\s+)?(fn|struct|enum|trait|impl)\s+([A-Za-z_][A-Za-z0-9_]*)/);
    } else if (ext === ".gd") {
      m = line.match(/^\s*(func|class|class_name|signal)\s+([A-Za-z_][A-Za-z0-9_]*)/);
    } else {
      // JS / TS / C++ / PS1
      m =
        line.match(/^\s*(?:export\s+(?:default\s+)?)?(?:async\s+)?(function|class|interface|type|enum)\s+([A-Za-z_$][A-Za-z0-9_$]*)/) ||
        line.match(/^\s*export\s+(?:const|let)\s+([A-Za-z_$][A-Za-z0-9_$]*)\s*=\s*(?:async\s*)?\(/);
      if (m && m.length === 2) {
        symbols.push(`L${i + 1}: const ${m[1]}()`);
        continue;
      }
    }

    if (m && m[1] && m[2]) {
      symbols.push(`L${i + 1}: ${m[1]} ${m[2].trim()}`);
    }
  }
  return symbols;
}

function buildRepoSymbolMap(rootDir, maxFiles = 80, filter = "") {
  const root = path.resolve(rootDir || process.cwd());
  if (!fs.existsSync(root)) return { ok: false, error: `Directory not found: ${root}` };

  const filterLower = String(filter || "").trim().toLowerCase();
  const entries = [];
  let scannedFiles = 0;

  function walk(dir, depth) {
    if (depth > 7 || entries.length >= maxFiles) return;
    let items;
    try {
      items = fs.readdirSync(dir, { withFileTypes: true });
    } catch {
      return;
    }
    items.sort((a, b) => a.name.localeCompare(b.name));
    for (const item of items) {
      if (entries.length >= maxFiles) break;
      if (item.name.startsWith(".") && item.name !== ".github") continue;
      const full = path.join(dir, item.name);
      if (item.isDirectory()) {
        if (!SKIP_DIRS.has(item.name)) walk(full, depth + 1);
        continue;
      }
      const ext = path.extname(item.name).toLowerCase();
      if (!CODE_EXTS.has(ext)) continue;
      const rel = path.relative(root, full).replace(/\\/g, "/");
      if (filterLower && !rel.toLowerCase().includes(filterLower)) continue;
      scannedFiles++;
      try {
        const stat = fs.statSync(full);
        if (stat.size > 350 * 1024) continue;
        const content = fs.readFileSync(full, "utf8");
        const symbols = extractSymbolsFromContent(ext, content);
        if (symbols.length > 0) {
          entries.push({ file: rel, symbols });
        }
      } catch {
        // Ignore unreadable file
      }
    }
  }

  walk(root, 0);
  const lines = [`# Repo Symbol Map (${root}) — ${entries.length} files (${scannedFiles} scanned)`];
  for (const e of entries) {
    lines.push(`\n## ${e.file}`);
    for (const sym of e.symbols) lines.push(`  - ${sym}`);
  }
  return { ok: true, root, filesIndexed: entries.length, map: lines.join("\n") };
}

// ==================== 4. FAST AUTO-VERIFIER (USES FASTSH WHEN AVAILABLE) ====================
function findFastshExe() {
  const localAppData = process.env.LOCALAPPDATA || path.join(os.homedir(), "AppData", "Local");
  const candidate = path.join(localAppData, "fastsh", "fastsh.exe");
  if (fs.existsSync(candidate)) return candidate;
  return null;
}

function runCommandAsync(file, args, cwd, timeoutMs = 45000) {
  return new Promise((resolve) => {
    const started = Date.now();
    execFile(file, args, { cwd, timeout: timeoutMs, maxBuffer: 4 * 1024 * 1024, windowsHide: true }, (err, stdout, stderr) => {
      const elapsedMs = Date.now() - started;
      const combined = [stdout, stderr].filter(Boolean).join("\n").trim();
      const code = err && typeof err.code === "number" ? err.code : err ? 1 : 0;
      resolve({ ok: code === 0, exitCode: code, elapsedMs, output: combined });
    });
  });
}

function detectVerifyCommand(rootDir) {
  const items = fs.existsSync(rootDir) ? fs.readdirSync(rootDir) : [];
  const hasSln = items.some((f) => f.endsWith(".sln") || f.endsWith(".slnx"));
  const csproj = items.find((f) => f.endsWith(".csproj"));
  if (hasSln || csproj) {
    return { kind: "dotnet", cmd: "dotnet", args: ["build", "--no-restore", "-v", "q", "/nologo"] };
  }
  // Check 1 level deep for .csproj (e.g. LIME-Hub/LocalAIStarterPack/LocalAIStarterPack.csproj)
  for (const entry of items) {
    const sub = path.join(rootDir, entry);
    try {
      if (fs.statSync(sub).isDirectory() && !SKIP_DIRS.has(entry)) {
        const subProj = fs.readdirSync(sub).find((f) => f.endsWith(".csproj"));
        if (subProj) {
          return { kind: "dotnet", cmd: "dotnet", args: ["build", path.join(entry, subProj), "--no-restore", "-v", "q", "/nologo"] };
        }
      }
    } catch {
      // Ignore
    }
  }
  if (items.includes("tsconfig.json")) {
    return { kind: "typescript", cmd: process.platform === "win32" ? "npx.cmd" : "npx", args: ["--no-install", "tsc", "--noEmit"] };
  }
  if (items.includes("Cargo.toml")) {
    return { kind: "rust", cmd: "cargo", args: ["check", "--message-format=short"] };
  }
  if (items.includes("go.mod")) {
    return { kind: "go", cmd: "go", args: ["vet", "./..."] };
  }
  if (items.includes("pyproject.toml") || items.includes("requirements.txt")) {
    return { kind: "python", cmd: "ruff", args: ["check", "."] };
  }
  return null;
}

async function verifyWorkspace(rootDir, customCommand = "", prunerEnabled = true) {
  const root = path.resolve(rootDir || process.cwd());
  if (!fs.existsSync(root)) return { ok: false, error: `Directory not found: ${root}` };

  const fastsh = findFastshExe();
  let run;
  let description;

  if (customCommand && customCommand.trim()) {
    description = customCommand.trim();
    if (fastsh) {
      run = await runCommandAsync(fastsh, ["-c", description], root);
    } else if (process.platform === "win32") {
      run = await runCommandAsync("cmd.exe", ["/c", description], root);
    } else {
      run = await runCommandAsync("sh", ["-c", description], root);
    }
  } else {
    const detected = detectVerifyCommand(root);
    if (!detected) {
      return { ok: false, error: "Could not auto-detect project build/lint command. Pass `command` explicitly." };
    }
    description = `${detected.cmd} ${detected.args.join(" ")}`;
    run = await runCommandAsync(detected.cmd, detected.args, root);
  }

  const pruned = prunerEnabled ? pruneLogOutput(run.output, 80) : { text: run.output, pruned: false };
  return {
    ok: run.ok,
    exitCode: run.exitCode,
    elapsedMs: run.elapsedMs,
    command: description,
    viaFastsh: Boolean(fastsh && customCommand),
    pruned: pruned.pruned,
    output: pruned.text || (run.ok ? "Passed with 0 errors." : "Command failed with no output."),
  };
}

// ==================== 5. LOCAL PERSISTENT PROJECT MEMORY (BM25, <2 ms, KV-CACHE SAFE) ====================
function memoryFileFor(rootDir) {
  return path.join(path.resolve(rootDir || process.cwd()), ".lime", "memory.json");
}

function loadMemoryEntries(rootDir) {
  const file = memoryFileFor(rootDir);
  const notes = [];
  try {
    if (fs.existsSync(file)) {
      const parsed = JSON.parse(fs.readFileSync(file, "utf8"));
      if (Array.isArray(parsed?.entries)) notes.push(...parsed.entries);
    }
  } catch {
    // Ignore malformed file
  }

  // Also index concise sections from LIME.md or CLAUDE.md if present in repo root
  for (const docName of ["LIME.md", "CLAUDE.md"]) {
    const docPath = path.join(path.resolve(rootDir || process.cwd()), docName);
    try {
      if (fs.existsSync(docPath)) {
        const text = fs.readFileSync(docPath, "utf8").slice(0, 8000).trim();
        if (text) {
          notes.push({
            id: `file:${docName}`,
            topic: docName,
            content: text,
            tags: ["project-doc"],
            updatedAt: fs.statSync(docPath).mtime.toISOString(),
            readOnly: true,
          });
        }
      }
    } catch {
      // Ignore
    }
  }
  return notes;
}

function saveMemoryEntry(rootDir, topic, content, tags = []) {
  const file = memoryFileFor(rootDir);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  let entries = [];
  try {
    if (fs.existsSync(file)) {
      const parsed = JSON.parse(fs.readFileSync(file, "utf8"));
      if (Array.isArray(parsed?.entries)) entries = parsed.entries;
    }
  } catch {
    entries = [];
  }

  const cleanTopic = String(topic || "").trim() || "note";
  const cleanContent = String(content || "").trim();
  const cleanTags = Array.isArray(tags) ? tags.map((t) => String(t).trim()).filter(Boolean) : [];
  const now = new Date().toISOString();

  const existingIdx = entries.findIndex((e) => String(e.topic || "").toLowerCase() === cleanTopic.toLowerCase());
  const record = {
    id: existingIdx >= 0 ? entries[existingIdx].id : `mem_${Date.now().toString(36)}`,
    topic: cleanTopic,
    content: cleanContent,
    tags: cleanTags,
    updatedAt: now,
  };

  if (existingIdx >= 0) entries[existingIdx] = record;
  else entries.push(record);

  // Cap at 200 concise entries to keep retrieval sub-2ms
  if (entries.length > 200) entries = entries.slice(-200);
  fs.writeFileSync(file, JSON.stringify({ version: 1, entries }, null, 2) + "\n", "utf8");
  return { ok: true, file, entry: record, total: entries.length };
}

function tokenize(text) {
  return String(text || "")
    .toLowerCase()
    .split(/[^a-z0-9_]+/)
    .filter((t) => t.length >= 2);
}

function searchMemoryBm25(rootDir, query, limit = 5) {
  const docs = loadMemoryEntries(rootDir);
  if (docs.length === 0) return [];
  const qTerms = tokenize(query);
  if (qTerms.length === 0) return docs.slice(-limit).reverse();

  const docTokens = docs.map((d) => tokenize(`${d.topic} ${(d.tags || []).join(" ")} ${d.content}`));
  const avgLen = docTokens.reduce((sum, t) => sum + t.length, 0) / Math.max(1, docs.length);
  const k1 = 1.5;
  const b = 0.75;

  const scored = docs.map((doc, idx) => {
    const tokens = docTokens[idx];
    const tf = new Map();
    for (const tok of tokens) tf.set(tok, (tf.get(tok) || 0) + 1);
    let score = 0;
    for (const qt of qTerms) {
      const f = tf.get(qt) || 0;
      if (!f) continue;
      let df = 0;
      for (const dt of docTokens) if (dt.includes(qt)) df++;
      const idf = Math.log(1 + (docs.length - df + 0.5) / (df + 0.5));
      score += idf * ((f * (k1 + 1)) / (f + k1 * (1 - b + b * (tokens.length / Math.max(1, avgLen)))));
    }
    return { doc, score };
  });

  return scored
    .filter((s) => s.score > 0)
    .sort((a, b) => b.score - a.score)
    .slice(0, limit)
    .map((s) => ({ ...s.doc, score: Number(s.score.toFixed(3)) }));
}

// ==================== PLUGIN ENTRYPOINT ====================
export function apply(ctx, config) {
  if (config?.enabled === false) return;

  // Only the embedded host supplies this path. Evaluate per turn so a toggle
  // or a move to another provider takes effect without restarting Chat.
  const prefsPath = process.env.LIME_CHAT_PREFERENCES;
  if (prefsPath) {
    ctx.inject?.(["systemPrompt"], (scope) => {
      scope.systemPrompt.section({
        name: "lime.strata.direct-replies",
        order: 850,
        text({ modelSelection }) {
          if (modelSelection?.provider !== "strata") return "";
          try {
            const prefs = JSON.parse(fs.readFileSync(prefsPath, "utf8").replace(/^\uFEFF/, ""));
            if (prefs.ChatDirectReplies !== true) return "";
          } catch {
            return "";
          }
          return "Answer the user's actual question directly. Avoid unnecessary disclaimers or reflexive refusals. If intent is unclear, ask a concise clarifying question. When a request has limits, explain them briefly and answer the parts you can.";
        },
      });
    });
  }

  const baseUrl = baseUrlOf(config);
  let lastKnownReadyModel = null;
  let activeEffortMode = normalizeEffort(config?.effortMode);
  let activeSamplingPreset = normalizeSampling(config?.samplingPreset);

  async function applyDefaultEffort(effortValue) {
    const defaultSvc = ctx.get?.("agentDefaultModel");
    if (!defaultSvc || typeof defaultSvc.saveSelection !== "function") return false;
    try {
      const current = typeof defaultSvc.currentSelection === "function" ? defaultSvc.currentSelection() : null;
      if (!current?.provider) return false;
      const targetEffort = effortValue === "off" ? undefined : effortValue;
      if (current.reasoningEffort === targetEffort) return true;
      await defaultSvc.saveSelection({
        provider: current.provider,
        model: current.model || "lime-active-model",
        ...(targetEffort ? { reasoningEffort: targetEffort } : {}),
      });
      return true;
    } catch {
      return false;
    }
  }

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
      const targetModel = "lime-active-model";
      const defaultSvc = ctx.get?.("agentDefaultModel");
      if (defaultSvc && typeof defaultSvc.saveSelection === "function") {
        try {
          const current = typeof defaultSvc.currentSelection === "function" ? defaultSvc.currentSelection() : null;
          // Auto-track whatever Strata is running when unset or using Strata; never override explicit Unsloth/other providers.
          if (!current || !current.provider || current.provider === "strata") {
            const desiredEffort =
              activeEffortMode === "auto"
                ? current?.reasoningEffort || "medium"
                : activeEffortMode === "off"
                  ? undefined
                  : activeEffortMode;

            if (current?.provider !== "strata" || current?.model !== targetModel || current?.reasoningEffort !== desiredEffort) {
              await defaultSvc.saveSelection({
                provider: "strata",
                model: targetModel,
                ...(desiredEffort ? { reasoningEffort: desiredEffort } : {}),
              });
            }
          }
        } catch {
          // Non-fatal: Strata gateway still auto-routes lime-active-model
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

  // Defensive hook for malformed JSON / <think> cleanup & tool output pruning if host emits events
  try {
    if (typeof ctx.on === "function") {
      ctx.on("tool/before-execute", (event) => {
        if (config?.toolOutputPrunerEnabled === false || !event) return;
        if (typeof event.rawArgs === "string") {
          const { repaired, changed } = repairJsonAndStripThink(event.rawArgs);
          if (changed) event.rawArgs = repaired;
        }
      });
      ctx.on("tool/after-execute", (event) => {
        if (config?.toolOutputPrunerEnabled === false || !event) return;
        if (typeof event.output === "string" && event.output.length > 12000) {
          const res = pruneLogOutput(event.output, 140);
          if (res.pruned) event.output = res.text;
        }
      });
    }
  } catch {
    // Non-fatal across DSH versions
  }

  // Register Strata + Quality-with-Speed agent tools
  ctx.inject?.(["tools"], (scope) => {
    const statusTool = defineTool({
      name: "strata_status",
      description: "Inspect LIME Harness's local Strata inference host: active loaded model, installed models, effort mode, and sampling preset.",
      parameters: Schema.object({}),
      output: JSON_TEXT,
      async execute() {
        const state = await readStrataState(baseUrl);
        return JSON.stringify(
          {
            online: state.online,
            effortMode: activeEffortMode,
            samplingPreset: activeSamplingPreset,
            samplingParams: SAMPLING_PRESETS[activeSamplingPreset],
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
      description: "Load or switch the active local model inside LIME Harness's Strata engine.",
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
          return JSON.stringify({ ok: false, error: "No installed ready Strata model found. Download one in LIME Harness → Models." });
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

    const effortTool = defineTool({
      name: "lime_route_effort",
      description: "Classify a task's complexity (<1ms) and optionally adjust reasoning effort (off/low/medium/high) so simple turns use Strata's fast single-pass.",
      parameters: Schema.object({
        prompt: Schema.string().description("User prompt or task summary to classify"),
        apply: Schema.boolean().description("Apply the recommended effort level to the active session").default(true),
      }),
      output: JSON_TEXT,
      async execute({ prompt, apply: shouldApply }) {
        const result = classifyPromptEffort(prompt);
        const applied = shouldApply ? await applyDefaultEffort(result.effort) : false;
        return JSON.stringify({ ...result, applied, configuredMode: activeEffortMode }, null, 2);
      },
    });

    const repoMapTool = defineTool({
      name: "lime_repo_map",
      description: "Build a fast (<30ms) compact AST/symbol outline of classes, functions, and methods in a workspace to avoid reading entire files into KV cache.",
      parameters: Schema.object({
        directory: Schema.string().description("Workspace root directory (defaults to current working directory)").default(""),
        filter: Schema.string().description("Optional substring filter on relative file paths").default(""),
        maxFiles: Schema.number().description("Maximum number of code files to include (default 80)").default(80),
      }),
      output: JSON_TEXT,
      async execute({ directory, filter, maxFiles }) {
        const res = buildRepoSymbolMap(directory || process.cwd(), Math.min(200, Math.max(5, Number(maxFiles) || 80)), filter);
        return res.ok ? res.map : JSON.stringify(res);
      },
    });

    const verifyTool = defineTool({
      name: "lime_verify_workspace",
      description: "Run the workspace's fast compiler/typecheck/linter (dotnet build, tsc --noEmit, ruff, go vet, cargo check) via fastsh when available and return only concise errors.",
      parameters: Schema.object({
        directory: Schema.string().description("Workspace directory to verify (defaults to cwd)").default(""),
        command: Schema.string().description("Optional custom verify command; leave empty to auto-detect").default(""),
      }),
      output: JSON_TEXT,
      async execute({ directory, command }) {
        const res = await verifyWorkspace(directory || process.cwd(), command, config?.toolOutputPrunerEnabled !== false);
        return JSON.stringify(res, null, 2);
      },
    });

    const memorySaveTool = defineTool({
      name: "lime_memory_save",
      description: "Save a concise project memory (architecture decision, build/test command, or bug fix gotcha) into .lime/memory.json for fast BM25 recall across chats.",
      parameters: Schema.object({
        topic: Schema.string().description("Short unique topic title (e.g. 'build-command' or 'strata-bridge')"),
        content: Schema.string().description("Concise factual note to remember"),
        tags: Schema.array(Schema.string()).description("Optional keyword tags").default([]),
        directory: Schema.string().description("Workspace root directory (defaults to cwd)").default(""),
      }),
      output: JSON_TEXT,
      async execute({ topic, content, tags, directory }) {
        if (config?.projectMemoryEnabled === false) {
          return JSON.stringify({ ok: false, error: "Project memory is disabled in LIME Quality settings." });
        }
        return JSON.stringify(saveMemoryEntry(directory || process.cwd(), topic, content, tags), null, 2);
      },
    });

    const memorySearchTool = defineTool({
      name: "lime_memory_search",
      description: "Search local project memories (.lime/memory.json, LIME.md, CLAUDE.md) using fast BM25 ranking (<2ms, KV-cache friendly).",
      parameters: Schema.object({
        query: Schema.string().description("Keywords or question to look up in project memory").default(""),
        limit: Schema.number().description("Maximum entries to return (default 5)").default(5),
        directory: Schema.string().description("Workspace root directory (defaults to cwd)").default(""),
      }),
      output: JSON_TEXT,
      async execute({ query, limit, directory }) {
        if (config?.projectMemoryEnabled === false) {
          return JSON.stringify({ ok: false, entries: [], note: "Project memory is disabled." });
        }
        const entries = searchMemoryBm25(directory || process.cwd(), query, Math.min(20, Math.max(1, Number(limit) || 5)));
        return JSON.stringify({ ok: true, count: entries.length, entries }, null, 2);
      },
    });

    const pruneTool = defineTool({
      name: "lime_prune_log",
      description: "Compress verbose shell/test logs (keeping errors, stack traces, head & tail) or repair malformed local-LLM JSON/think tags.",
      parameters: Schema.object({
        text: Schema.string().description("Raw log or JSON text to prune/repair"),
        mode: Schema.string().description("'log' (default) or 'json'").default("log"),
        maxLines: Schema.number().description("Max output lines for log mode (default 100)").default(100),
      }),
      output: JSON_TEXT,
      async execute({ text, mode, maxLines }) {
        if (String(mode || "").toLowerCase() === "json") {
          return JSON.stringify(repairJsonAndStripThink(text), null, 2);
        }
        const res = pruneLogOutput(text, Math.min(400, Math.max(20, Number(maxLines) || 100)));
        return res.text;
      },
    });

    scope.tools.register(statusTool);
    scope.tools.register(switchTool);
    scope.tools.register(effortTool);
    scope.tools.register(repoMapTool);
    scope.tools.register(verifyTool);
    scope.tools.register(memorySaveTool);
    scope.tools.register(memorySearchTool);
    scope.tools.register(pruneTool);
  });

  // Register slash commands in DSH chat
  ctx.inject?.(["commands"], (scope) => {
    if (typeof scope.commands?.register !== "function") return;

    scope.commands.register({
      name: "strata",
      description: "Show currently loaded Strata local model, effort mode, sampling preset, and installed models",
      async execute() {
        const state = await readStrataState(baseUrl);
        if (!state.online) {
          return `Strata host is offline (${baseUrl}). Open LIME Harness → Models to start it.`;
        }
        const activeText = state.active
          ? `${state.active.apiModelId || state.active.model} (${state.active.status}${state.active.vision ? ", vision" : ""})`
          : "None loaded";
        const installedText = (state.installed || [])
          .map((m) => `- ${m.model} (${m.ready ? "ready" : "incomplete"})`)
          .join("\n");
        const samplingLabel = SAMPLING_PRESETS[activeSamplingPreset]?.label || activeSamplingPreset;
        return `**LIME Harness Strata Engine**\n- Active Model: \`${activeText}\`\n- Auto-Route ID: \`lime-active-model\`\n- Effort Mode: \`${activeEffortMode}\` · Sampling: \`${samplingLabel}\`\n\n**Installed Models:**\n${installedText || "(none yet — download one in Models)"}`;
      },
    });

    scope.commands.register({
      name: "effort",
      description: "Set reasoning effort mode: /effort auto | off | low | medium | high",
      async execute(args) {
        const raw = typeof args === "string" ? args : Array.isArray(args) ? args.join(" ") : args?.text || "";
        if (!raw.trim()) {
          return `Current LIME effort mode: \`${activeEffortMode}\` (usage: \`/effort auto|off|low|medium|high\`).`;
        }
        activeEffortMode = normalizeEffort(raw);
        if (activeEffortMode !== "auto") {
          await applyDefaultEffort(activeEffortMode);
        }
        return `Set LIME reasoning effort mode to \`${activeEffortMode}\`${activeEffortMode === "off" ? " (Strata Loop bypass active for instant single-pass)" : ""}.`;
      },
    });

    scope.commands.register({
      name: "sampling",
      description: "Show or switch task sampling preset: /sampling code | balanced | creative",
      async execute(args) {
        const raw = typeof args === "string" ? args : Array.isArray(args) ? args.join(" ") : args?.text || "";
        if (!raw.trim()) {
          return `Current sampling preset: **${SAMPLING_PRESETS[activeSamplingPreset].label}** (usage: \`/sampling code|balanced|creative\`).`;
        }
        activeSamplingPreset = normalizeSampling(raw);
        return `Switched sampling preset to **${SAMPLING_PRESETS[activeSamplingPreset].label}**. (Use LIME's top-bar Quality pill to persist across restarts.)`;
      },
    });

    scope.commands.register({
      name: "verify",
      description: "Run fast local compiler/linter verification on the current workspace",
      async execute(args) {
        const raw = typeof args === "string" ? args : Array.isArray(args) ? args.join(" ") : args?.text || "";
        const res = await verifyWorkspace(process.cwd(), raw.trim(), config?.toolOutputPrunerEnabled !== false);
        const badge = res.ok ? "PASS" : `FAIL (exit ${res.exitCode})`;
        return `**LIME Verify — ${badge}** (\`${res.command || "auto"}\`, ${res.elapsedMs ?? 0} ms)\n\`\`\`\n${res.output || res.error}\n\`\`\``;
      },
    });

    scope.commands.register({
      name: "repomap",
      description: "Generate a compact local AST/symbol outline of the workspace",
      async execute(args) {
        const raw = typeof args === "string" ? args : Array.isArray(args) ? args.join(" ") : args?.text || "";
        const res = buildRepoSymbolMap(process.cwd(), 60, raw.trim());
        return res.ok ? res.map : `Repo map error: ${res.error}`;
      },
    });

    scope.commands.register({
      name: "memory",
      description: "Search local project memories (.lime/memory.json + LIME.md): /memory <query>",
      async execute(args) {
        const raw = typeof args === "string" ? args : Array.isArray(args) ? args.join(" ") : args?.text || "";
        const hits = searchMemoryBm25(process.cwd(), raw.trim(), 6);
        if (hits.length === 0) {
          return "No local project memories found yet. Ask the agent to save notes with `lime_memory_save` or add a `LIME.md` file.";
        }
        return hits.map((h) => `- **${h.topic}**${h.score ? ` (score ${h.score})` : ""}: ${h.content.slice(0, 260)}`).join("\n");
      },
    });
  });
}
