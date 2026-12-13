using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LocalAIStarterPack.Services;

public sealed class McpCatalogEntry
{
    public string Name { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Version { get; set; } = "";
    public string Author { get; set; } = "";
    public string Source { get; set; } = "Official MCP Registry";
    public string RepositoryUrl { get; set; } = "";
    public string RegistryType { get; set; } = "npm"; // npm | pypi | remote
    public string Identifier { get; set; } = "";
    public string Transport { get; set; } = "stdio"; // stdio | streamable-http
    public string Url { get; set; } = "";
    public List<string> RequiredEnv { get; } = [];
    public bool RequiresInternet { get; set; }

    public string InstallSpec => Transport == "streamable-http"
        ? $"HTTP  •  {Url}"
        : $"{RegistryType}  •  {Identifier}";

    public string MetaLine => string.Join("  •  ", new[]
    {
        string.IsNullOrWhiteSpace(Author) ? null : $"by {Author}",
        Source,
        RegistryType,
        string.IsNullOrWhiteSpace(Version) ? null : $"v{Version}",
    }.Where(x => !string.IsNullOrWhiteSpace(x)));
}

/// <summary>
/// Loads the official Model Context Protocol server registry (registry.modelcontextprotocol.io)
/// and converts entries into ready-to-add DeepSeek Harness MCP server configs.
/// Falls back to a built-in curated catalog when the registry is unreachable.
/// </summary>
public sealed class McpHubService
{
    public const string RegistryUrl = "https://registry.modelcontextprotocol.io/v0/servers?limit=100&version=latest";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("LIMEHub/1.0 (+Windows)");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return c;
    }

    private static string CachePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LimeHub",
        "mcp-hub-cache.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static IReadOnlyList<McpCatalogEntry> CuratedCatalog { get; } =
    [
        new() { Name = "filesystem", Title = "Filesystem", Description = "Secure read, write, move and search access to folders you choose. The reference local MCP server.", Author = "modelcontextprotocol", RegistryType = "npm", Identifier = "@modelcontextprotocol/server-filesystem", Transport = "stdio", Source = "Curated" },
        new() { Name = "git", Title = "Git", Description = "Inspect repositories, read history, diff commits and review branches through tools.", Author = "modelcontextprotocol", RegistryType = "pypi", Identifier = "mcp-server-git", Transport = "stdio", Source = "Curated" },
        new() { Name = "github", Title = "GitHub", Description = "Work with issues, pull requests, repositories and code search on GitHub.", Author = "modelcontextprotocol", RegistryType = "npm", Identifier = "@modelcontextprotocol/server-github", Transport = "stdio", RequiredEnv = { "GITHUB_PERSONAL_ACCESS_TOKEN" }, RequiresInternet = true, Source = "Curated" },
        new() { Name = "memory", Title = "Knowledge Memory", Description = "A persistent knowledge graph memory so the model remembers facts between sessions.", Author = "modelcontextprotocol", RegistryType = "npm", Identifier = "@modelcontextprotocol/server-memory", Transport = "stdio", Source = "Curated" },
        new() { Name = "sequential_thinking", Title = "Sequential Thinking", Description = "Structured step-by-step reasoning with revisable thought branches.", Author = "modelcontextprotocol", RegistryType = "npm", Identifier = "@modelcontextprotocol/server-sequential-thinking", Transport = "stdio", Source = "Curated" },
        new() { Name = "fetch", Title = "Fetch", Description = "Fetch a web page and convert it to clean text for the model.", Author = "modelcontextprotocol", RegistryType = "pypi", Identifier = "mcp-server-fetch", Transport = "stdio", RequiresInternet = true, Source = "Curated" },
        new() { Name = "time", Title = "Time", Description = "Time and timezone conversion tools that work fully offline.", Author = "modelcontextprotocol", RegistryType = "pypi", Identifier = "mcp-server-time", Transport = "stdio", Source = "Curated" },
        new() { Name = "sqlite", Title = "SQLite", Description = "Query and analyze local SQLite databases with read-only or write access.", Author = "modelcontextprotocol", RegistryType = "pypi", Identifier = "mcp-server-sqlite", Transport = "stdio", Source = "Curated" },
        new() { Name = "playwright", Title = "Playwright Browser", Description = "Drive a real browser for testing and scraping with accessibility snapshots.", Author = "microsoft", RegistryType = "npm", Identifier = "@playwright/mcp@latest", Transport = "stdio", RequiresInternet = true, Source = "Curated" },
        new() { Name = "puppeteer", Title = "Puppeteer Browser", Description = "Browser automation and page inspection through Puppeteer.", Author = "modelcontextprotocol", RegistryType = "npm", Identifier = "@modelcontextprotocol/server-puppeteer", Transport = "stdio", RequiresInternet = true, Source = "Curated" },
        new() { Name = "brave_search", Title = "Brave Search", Description = "Web and local search through the Brave Search API.", Author = "modelcontextprotocol", RegistryType = "npm", Identifier = "@modelcontextprotocol/server-brave-search", Transport = "stdio", RequiredEnv = { "BRAVE_API_KEY" }, RequiresInternet = true, Source = "Curated" },
        new() { Name = "context7", Title = "Context7 Docs", Description = "Up-to-date library documentation and code examples for any package.", Author = "upstash", RegistryType = "npm", Identifier = "@upstash/context7-mcp", Transport = "stdio", RequiresInternet = true, Source = "Curated" },
        new() { Name = "desktop_commander", Title = "Desktop Commander", Description = "Terminal command execution and file editing on this PC.", Author = "wonderwhy-er", RegistryType = "npm", Identifier = "@wonderwhy-er/desktop-commander", Transport = "stdio", Source = "Curated" },
        new() { Name = "everything", Title = "Everything Test Server", Description = "Reference server with prompts, resources and tools for testing an MCP client.", Author = "modelcontextprotocol", RegistryType = "npm", Identifier = "@modelcontextprotocol/server-everything", Transport = "stdio", Source = "Curated" },
    ];

    public async Task<(bool Success, List<McpCatalogEntry> Entries, string? Error)> FetchCatalogAsync(
        bool forceRefresh,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (NetworkGuard.OfflineMode)
        {
            var cached = LoadCache();
            if (cached.Count > 0)
                return (true, MergeWithCurated(cached), "Offline Mode — showing the last saved MCP catalog.");
            return (true, CuratedCatalog.ToList(), "Offline Mode — showing the built-in MCP catalog. Turn Offline Mode off to load the live registry.");
        }

        if (!forceRefresh)
        {
            var cached = LoadCache();
            if (cached.Count > 0) return (true, MergeWithCurated(cached), null);
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(25));
            var json = await Http.GetStringAsync(RegistryUrl, cts.Token);
            var entries = ParseRegistry(json);
            if (entries.Count == 0)
                return (true, CuratedCatalog.ToList(), "The MCP registry returned no installable servers — showing the built-in catalog.");

            entries = MergeWithCurated(entries);
            SaveCache(entries);
            onLog?.Invoke($"[MCP Hub] Loaded {entries.Count} MCP servers from registry.modelcontextprotocol.io");
            return (true, entries, null);
        }
        catch (Exception ex)
        {
            onLog?.Invoke($"[MCP Hub] Registry fetch failed: {ex.Message}");
            var cached = LoadCache();
            if (cached.Count > 0)
                return (true, cached, $"Live registry unreachable ({ex.Message}) — showing the cached catalog.");
            return (true, CuratedCatalog.ToList(), $"Live registry unreachable ({ex.Message}) — showing the built-in catalog.");
        }
    }

    /// <summary>Well-known servers stay at the top, followed by the live registry catalog.</summary>
    private static List<McpCatalogEntry> MergeWithCurated(List<McpCatalogEntry> fetched)
    {
        var merged = new List<McpCatalogEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in CuratedCatalog)
        {
            if (seen.Add(ShortServerName(entry))) merged.Add(entry);
        }

        foreach (var entry in fetched.OrderBy(e => e.Title, StringComparer.OrdinalIgnoreCase))
        {
            if (seen.Add(ShortServerName(entry))) merged.Add(entry);
        }

        return merged;
    }

    public static McpServerConfig ToServerConfig(McpCatalogEntry entry)
    {
        string shortName = ShortServerName(entry);
        var cfg = new McpServerConfig
        {
            Id = DshMcpService.MakeMcpId(shortName),
            ServerName = shortName,
            DisplayName = string.IsNullOrWhiteSpace(entry.Title) ? entry.Name : entry.Title,
            Description = string.IsNullOrWhiteSpace(entry.Description) ? entry.InstallSpec : entry.Description,
            Category = "MCP Hub",
            Transport = entry.Transport,
            Command = entry.Transport == "streamable-http" ? "" : (entry.RegistryType == "pypi" ? "uvx" : "cmd.exe"),
            Args = entry.Transport == "streamable-http" ? [] : (entry.RegistryType == "pypi" ? [entry.Identifier] : ["/c", "npx", "-y", entry.Identifier]),
            Url = entry.Url,
        };

        foreach (var env in entry.RequiredEnv)
            cfg.Env[env] = "";
        return cfg;
    }

    public static string ShortServerName(McpCatalogEntry entry)
    {
        string raw = entry.Name;
        if (raw.Contains('/')) raw = raw[(raw.LastIndexOf('/') + 1)..];
        if (raw.StartsWith("server-", StringComparison.OrdinalIgnoreCase)) raw = raw["server-".Length..];
        var slug = Regex.Replace(raw, @"[^A-Za-z0-9_-]+", "_").Trim('_');
        return string.IsNullOrWhiteSpace(slug) ? "mcp_server" : slug;
    }

    private static List<McpCatalogEntry> ParseRegistry(string json)
    {
        var list = new List<McpCatalogEntry>();
        var root = JsonNode.Parse(json);
        var servers = root?["servers"]?.AsArray();
        if (servers is null) return list;

        foreach (var item in servers)
        {
            if (item is not JsonObject wrapper) continue;
            var srv = wrapper["server"] as JsonObject ?? wrapper;

            string name = srv["name"]?.GetValue<string>() ?? "";
            if (string.IsNullOrWhiteSpace(name)) continue;

            var entry = new McpCatalogEntry
            {
                Name = name,
                Title = srv["title"]?.GetValue<string>() ?? name,
                Description = srv["description"]?.GetValue<string>() ?? "",
                Version = srv["version"]?.GetValue<string>() ?? "",
            };

            var repo = srv["repository"] as JsonObject;
            entry.RepositoryUrl = repo?["url"]?.GetValue<string>() ?? "";
            if (!string.IsNullOrWhiteSpace(entry.RepositoryUrl))
            {
                var m = Regex.Match(entry.RepositoryUrl, @"github\.com/([^/]+)/", RegexOptions.IgnoreCase);
                if (m.Success) entry.Author = m.Groups[1].Value;
            }

            bool filled = false;

            if (srv["packages"] is JsonArray packages)
            {
                foreach (var p in packages.OfType<JsonObject>())
                {
                    string regType = p["registryType"]?.GetValue<string>() ?? "";
                    string id = p["identifier"]?.GetValue<string>() ?? "";
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    if (!regType.Equals("npm", StringComparison.OrdinalIgnoreCase) &&
                        !regType.Equals("pypi", StringComparison.OrdinalIgnoreCase))
                        continue;

                    entry.RegistryType = regType.ToLowerInvariant();
                    entry.Identifier = id;
                    entry.Transport = "stdio";

                    if (p["environmentVariables"] is JsonArray envs)
                    {
                        foreach (var ev in envs.OfType<JsonObject>())
                        {
                            string envName = ev["name"]?.GetValue<string>() ?? "";
                            if (!string.IsNullOrWhiteSpace(envName)) entry.RequiredEnv.Add(envName);
                        }
                    }

                    filled = true;
                    break;
                }
            }

            if (!filled && srv["remotes"] is JsonArray remotes)
            {
                foreach (var r in remotes.OfType<JsonObject>())
                {
                    string url = r["url"]?.GetValue<string>() ?? "";
                    string type = r["type"]?.GetValue<string>() ?? "streamable-http";
                    if (string.IsNullOrWhiteSpace(url)) continue;
                    entry.Transport = type.Equals("sse", StringComparison.OrdinalIgnoreCase) ? "streamable-http" : type;
                    if (entry.Transport != "streamable-http") continue;
                    entry.Url = url;
                    entry.RegistryType = "remote";
                    filled = true;
                    break;
                }
            }

            if (!filled) continue;
            entry.RequiresInternet = entry.Transport == "streamable-http" ||
                                     entry.RequiredEnv.Count > 0 ||
                                     Regex.IsMatch(entry.Identifier + " " + entry.Name, "github|search|fetch|browser|web|http", RegexOptions.IgnoreCase);
            list.Add(entry);
        }

        return list;
    }

    private static List<McpCatalogEntry> LoadCache()
    {
        try
        {
            if (!File.Exists(CachePath)) return [];
            var entries = JsonSerializer.Deserialize<List<McpCatalogEntry>>(File.ReadAllText(CachePath, Encoding.UTF8), JsonOptions);
            return entries ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static void SaveCache(List<McpCatalogEntry> entries)
    {
        try
        {
            var dir = Path.GetDirectoryName(CachePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(CachePath, JsonSerializer.Serialize(entries, JsonOptions), new UTF8Encoding(false));
        }
        catch
        {
            // Best-effort cache
        }
    }
}
