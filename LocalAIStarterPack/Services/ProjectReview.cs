using System.Text;

namespace LocalAIStarterPack.Services;

// Only a folder chosen in the native picker can be tracked. Original bytes stay
// in memory, separate from Chat and the persisted Swarm handoff summaries.
public sealed class ProjectReview
{
    public string Root { get; }
    public string Host { get; } = Guid.NewGuid().ToString("N") + ".lime.invalid";
    const int MaxFile = 2 * 1024 * 1024, MaxBytes = 48 * 1024 * 1024;
    static readonly HashSet<string> Ignore = new(StringComparer.OrdinalIgnoreCase)
        { "node_modules", "bin", "obj", "venv", "__pycache__", "target", "vendor", "coverage" };
    static readonly HashSet<string> Source = new(StringComparer.OrdinalIgnoreCase)
        { ".html",".htm",".css",".scss",".js",".mjs",".jsx",".tsx",".ts",".vue",".svelte",".json",".md",".txt",
          ".cs",".csproj",".sln",".cpp",".h",".hpp",".c",".php",".py",".java",".kt",".go",".rs",".rb",".xml",
          ".toml",".yaml",".yml",".gd",".tscn",".shader",".glsl",".wgsl",".sql",".svg",".png",".jpg",".jpeg",".webp",".gif",".ico",".wasm" };
    public static string? Mime(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".js" or ".mjs" => "text/javascript", ".css" => "text/css", ".json" => "application/json",
        ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".webp" => "image/webp",
        ".svg" => "image/svg+xml", ".ico" => "image/x-icon", ".wasm" => "application/wasm",
        ".mp3" => "audio/mpeg", ".wav" => "audio/wav", ".ogg" => "audio/ogg", ".woff2" => "font/woff2",
        ".glb" or ".bin" => "application/octet-stream", ".gltf" => "model/gltf+json", _ => null
    };
    public ProjectReview(string root)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!Directory.Exists(Root) || Root == Path.GetPathRoot(Root) || IsLink(Root))
            throw new IOException("Select a local project directory, not a drive or link.");
    }
    static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    static bool Allowed(string part) => part.Length > 0 && part[0] != '.' && !Ignore.Contains(part)
        && !part.Contains(':') && part.TrimEnd(' ','.') == part
        && !part.Equals("secrets.json",StringComparison.OrdinalIgnoreCase)
        && !part.Equals("credentials.json",StringComparison.OrdinalIgnoreCase);
    string Resolve(string relative)
    {
        string path = Root;
        if (IsLink(path)) throw new IOException("Project folder changed.");
        foreach (string part in relative.Split('/','\\'))
        {
            if (!Allowed(part) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new IOException("Invalid project path.");
            path = Path.Combine(path,part);
            try { if (IsLink(path)) throw new IOException("Linked files are excluded."); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return path;
    }
    public byte[] Asset(string name)
    {
        if (Mime(name) == null) throw new IOException();
        var file = Resolve(name);
        if (new FileInfo(file).Length > 32 * 1024 * 1024) throw new IOException();
        return File.ReadAllBytes(file);
    }
    public string Html(string name)
    {
        if (!IsHtml(name)) throw new IOException("Choose an HTML entry point.");
        string path = Resolve(name);
        if (new FileInfo(path).Length > MaxFile) throw new IOException("HTML preview limit is 2 MB.");
        return File.ReadAllText(path);
    }
    static bool IsHtml(string name) => Path.GetExtension(name).ToLowerInvariant() is ".html" or ".htm";
    IEnumerable<string> Files(string folder)
    {
        if (IsLink(folder)) yield break;
        foreach (var path in Directory.EnumerateFileSystemEntries(folder))
        {
            if (!Allowed(Path.GetFileName(path)) || IsLink(path)) continue;
            if (Directory.Exists(path))
            {
                foreach (var file in Files(path)) yield return file;
            }
            else if (Source.Contains(Path.GetExtension(path))) yield return path;
        }
    }
    string Relative(string file) => Path.GetRelativePath(Root,file).Replace('\\','/');
    public string[] Entries() => Files(Root).Where(IsHtml).Select(Relative)
        .OrderBy(p=>p.Equals("index.html",StringComparison.OrdinalIgnoreCase)?0:1).ThenBy(p=>p.Length).Take(100).ToArray();

    sealed record Revision(byte[]? Before, byte[]? After, string Author, string Id, string Run, bool Approved = false);
    readonly Dictionary<string, Revision> changes = new();
    Dictionary<string,byte[]>? baseline;
    string author = "", trackingRun = "";
    public int Excluded { get; private set; }
    Dictionary<string,byte[]> Snapshot()
    {
        Dictionary<string,byte[]> data = new();
        long size=0;
        foreach (var file in Files(Root))
        {
            var name = Relative(file);
            if (new FileInfo(file).Length > MaxFile)
            {
                // Never mistake a file that crossed the size limit for an addition or deletion.
                data[name]=Oversize;
                continue;
            }
            if (data.Count >= 5000 || (size+=new FileInfo(file).Length)>MaxBytes)
                throw new IOException("Project too large for change review. Link a smaller source folder.");
            data[name]=File.ReadAllBytes(Resolve(name));
        }
        return data;
    }
    static readonly byte[] Oversize = new byte[1];
    static bool Equal(byte[]? a, byte[]? b) => a==null || b==null ? a==b : a.AsSpan().SequenceEqual(b);
    public void Begin(string bee, string run = "")
    {
        if (baseline != null) throw new InvalidOperationException("Previous review is still open.");
        baseline=Snapshot();
        author=bee;
        trackingRun=run;
    }
    public void Finish()
    {
        if (baseline is not {} before) return;
        baseline=null;
        var after=Snapshot();
        Excluded=0;
        foreach (var name in before.Keys.Union(after.Keys))
        {
            var a=before.GetValueOrDefault(name);
            var b=after.GetValueOrDefault(name);
            if (a==Oversize || b==Oversize) { Excluded++; continue; }
            if (Equal(a,b)) continue;
            var owners=author;
            var eligibleRun=trackingRun;
            if (changes.TryGetValue(name,out var old) && Equal(old.After,a))
            {
                // A new run must never accept another run's pending edits.
                if (!old.Approved && old.Run!=trackingRun) eligibleRun="";
                if (!old.Approved || old.Run==trackingRun)
                {
                    a=old.Before;
                    owners=string.Join(" → ",old.Author.Split(" → ").Append(author).Distinct());
                }
            }
            if (Equal(a,b)) changes.Remove(name);
            else changes[name]=new(a,b,owners,Guid.NewGuid().ToString("N"),eligibleRun);
        }
    }
    bool MatchesDisk(string file, Revision change)
    {
        var path=Resolve(file);
        var info=new FileInfo(path);
        if (!info.Exists) return change.After==null && !Directory.Exists(path);
        return change.After!=null && info.Length==change.After.Length && Equal(File.ReadAllBytes(path),change.After);
    }

    // Automatic approval is a review status only. Keep undo bytes until the
    // next edit, dismissal or unlink. Never write project files in this path.
    public int ApproveReviewed(string run)
    {
        if (baseline!=null || string.IsNullOrWhiteSpace(run))
            throw new InvalidOperationException("Finish the active assignment first.");
        int count=0;
        foreach (var (file,change) in changes.ToArray())
        {
            if (change.Approved || change.Run!=run) continue;
            try
            {
                if (!MatchesDisk(file,change)) continue;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            changes[file]=change with { Approved=true };
            count++;
        }
        return count;
    }

    public object[] List() => changes.Select(pair=>(object)new {
        file=pair.Key, id=pair.Value.Id, bee=pair.Value.Author, approved=pair.Value.Approved,
        kind=pair.Value.Before==null?"Added":pair.Value.After==null?"Deleted":"Edited"
    }).ToArray();
    static string Describe(byte[]? data)
    {
        if (data==null) return "";
        if (data.Contains((byte)0) || data.Length > 300000) return $"[{data.Length:N0} bytes · {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data))}]";
        return Encoding.UTF8.GetString(data);
    }
    public string Version(string file) => changes[file].Id;
    public object Compare(string file)
    {
        var revision = changes[file];
        var type = Mime(file);
        string? Preview(byte[]? data) => data != null && type is ("image/png" or "image/jpeg" or "image/gif" or "image/webp")
            ? $"data:{type};base64,{Convert.ToBase64String(data)}" : null;
        return new {
            before=Describe(revision.Before), after=Describe(revision.After),
            beforeImage=Preview(revision.Before), afterImage=Preview(revision.After)
        };
    }
    public void Decide(string file,string version,bool undo)
    {
        if (baseline!=null || !changes.TryGetValue(file,out var change) || version!=change.Id)
            throw new InvalidOperationException("The comparison changed. Refresh it first.");
        var path=Resolve(file);
        if (!MatchesDisk(file,change)) throw new IOException("This file changed again. Your newer edits were left untouched.");
        if (undo)
        {
            if (change.Before==null) File.Delete(path);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    File.WriteAllBytes(temp,change.Before);
                    File.Move(temp,path,change.After!=null);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }
        changes.Remove(file);
    }
}
