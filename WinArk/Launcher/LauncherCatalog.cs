using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WinArk;

internal enum ResultKind { Application, Folder, File }

internal sealed record LauncherItem(string Name, string Target, ResultKind Kind, string? Alias = null)
{
    public bool FromStart { get; init; }
    public string Detail => FromStart
        ? (Alias?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true ? $"开始菜单  ·  {Alias}" : "开始菜单")
        : Target;
    public string TypeLabel => Kind switch { ResultKind.Application => "应用", ResultKind.Folder => "文件夹", _ => "文件" };
    public string Glyph => Kind switch { ResultKind.Application => "\uECAA", ResultKind.Folder => "\uE8B7", _ => "\uE8A5" };

    public static bool IsApplication(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".exe" or ".lnk" or ".appref-ms" or ".url" or ".msc" or ".com";

    public static LauncherItem Local(string path, bool folder = false)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        if (folder) return new(name.Length == 0 ? path : name, path, ResultKind.Folder);
        return IsApplication(path)
            ? new(Path.GetFileNameWithoutExtension(name), path, ResultKind.Application, name)
            : new(name, path, ResultKind.File);
    }
}

internal sealed record LauncherCatalog(LauncherItem[] Items, int StartCount, string[] Missing, bool ShellUnavailable)
{
    public static LauncherCatalog Empty { get; } = new([], 0, [], false);
    public static readonly string[] StartRoots = [Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)];

    public static LauncherCatalog Build(LauncherOptions options, CancellationToken token, Action<LauncherCatalog> appsReady)
    {
        var items = new List<LauncherItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();
        void Add(LauncherItem item)
        {
            if (seen.Add(item.Target)) items.Add(item);
        }
        bool shellOk = ReadStartApps(Add, token);
        foreach (var root in StartRoots)
            foreach (var (path, folder) in Walk(root, token))
                if (!folder && LauncherItem.IsApplication(path) && !seen.Contains(path))
                    Add(LauncherItem.Local(path) with { FromStart = true });
        int startCount = items.Count;
        foreach (string path in options.Applications)
        {
            token.ThrowIfCancellationRequested();
            if (File.Exists(path) && LauncherItem.IsApplication(path)) Add(LauncherItem.Local(path));
            else missing.Add(path);
        }

        LauncherCatalog Snapshot() => new(items.ToArray(), startCount, missing.ToArray(), !shellOk);
        if (options.Folders.Length > 0) appsReady(Snapshot());
        foreach (string root in options.Folders.OrderBy(p => p.Length))
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(root)) { missing.Add(root); continue; }
            if (seen.Contains(root)) continue;
            Add(LauncherItem.Local(root, true));
            foreach (var (path, folder) in Walk(root, token))
                if (!seen.Contains(path)) Add(LauncherItem.Local(path, folder));
        }
        return Snapshot();
    }

    // Never recurse through junctions, including links back to the same directory.
    private static IEnumerable<(string Path, bool Folder)> Walk(string root, CancellationToken token)
    {
        if (string.IsNullOrEmpty(root)) yield break;
        var pending = new Stack<string>();
        pending.Push(root);
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 };
        while (pending.TryPop(out string? dir))
        {
            token.ThrowIfCancellationRequested();
            FileSystemInfo[] entries;
            try { entries = new DirectoryInfo(dir).GetFileSystemInfos("*", options); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { continue; }
            foreach (var entry in entries)
            {
                token.ThrowIfCancellationRequested();
                bool folder = entry is DirectoryInfo;
                if (folder && !entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) pending.Push(entry.FullName);
                yield return (entry.FullName, folder);
            }
        }
    }

    // AppsFolder also contains packaged apps with no .lnk. Prefer a real
    // shortcut where available so its arguments and working directory survive.
    private static bool ReadStartApps(Action<LauncherItem> add, CancellationToken token)
    {
        dynamic? shell = null, folder = null, entries = null;
        int count = 0;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!);
            folder = shell!.NameSpace("shell:AppsFolder");
            if (folder == null) return false;
            entries = folder.Items();
            int n = entries.Count;
            for (int i = 0; i < n; i++)
            {
                token.ThrowIfCancellationRequested();
                dynamic? item = null;
                try
                {
                    item = entries.Item(i);
                    if (item == null) continue;
                    string name = item.Name, id = item.Path;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(id)) continue;
                    string target = @"shell:AppsFolder\" + id;
                    string alias = id.Split('!', '_')[0];
                    try
                    {
                        if (item.ExtendedProperty("System.AppUserModel.BestShortcut") is byte[] pidl)
                        {
                            var path = new StringBuilder(260);
                            if (SHGetPathFromIDListW(pidl, path) && File.Exists(path.ToString()))
                                target = path.ToString();
                        }
                        if (item.ExtendedProperty("System.Link.TargetParsingPath") is string exe && exe.Length > 0)
                            alias = Path.GetFileName(exe);
                    }
                    catch (COMException) { /* The shell identity is sufficient. */ }
                    add(new LauncherItem(name, target, ResultKind.Application, alias) { FromStart = true });
                    count++;
                }
                catch (COMException) { /* An app may be uninstalled mid-enumeration. */ }
                finally { Release(item); }
            }
        }
        catch (COMException) { return false; }
        finally { Release(entries); Release(folder); Release(shell); }
        return count > 0;

        static void Release(object? obj)
        {
            if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool SHGetPathFromIDListW(byte[] pidl, StringBuilder path);

    public const int Limit = 80;

    public LauncherItem[] Search(string query, CancellationToken token)
    {
        var words = query.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];
        const StringComparison compare = StringComparison.OrdinalIgnoreCase;
        // Keep only the best results, even if a short query matches a whole drive.
        var hits = new PriorityQueue<LauncherItem, (int, ResultKind, int, string, int)>(Limit,
            Comparer<(int, ResultKind, int, string, int)>.Create((a, b) => b.CompareTo(a)));
        int order = 0;
        foreach (var item in Items)
        {
            token.ThrowIfCancellationRequested();
            int score = 0;
            foreach (var word in words)
            {
                int pos = item.Name.IndexOf(word, compare);
                if (pos == 0) score += word.Length == item.Name.Length ? 0 : 2;
                else if (pos > 0) score += 5;
                else if (item.Alias?.Contains(word, compare) == true) score += 6;
                else { score = -1; break; }
            }
            if (score < 0) continue;
            var rank = (score, item.Kind, item.Name.Length, item.Name, order++);
            if (hits.Count < Limit) hits.Enqueue(item, rank);
            else hits.EnqueueDequeue(item, rank);
        }
        token.ThrowIfCancellationRequested();
        var results = new LauncherItem[hits.Count];
        while (hits.Count > 0) results[hits.Count - 1] = hits.Dequeue();
        return results;
    }
}
