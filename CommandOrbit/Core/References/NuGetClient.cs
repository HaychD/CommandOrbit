using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Xml.Linq;

namespace CommandOrbit.Core;

public static class NuGetClient
{
    private const string ServiceIndex = "https://api.nuget.org/v3/index.json";
    private const string FlatContainer = "https://api.nuget.org/v3-flatcontainer/";
    private const string FallbackSearch = "https://azuresearch-usnc.nuget.org/query";
    private const string Tfm = "net10.0";
    private static string? _searchUrl;

    private static HttpClient NewClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"CommandOrbit/{AppInfo.Version}");
        return http;
    }

    public static async Task<IReadOnlyList<PackageInfo>> SearchAsync(string query, CancellationToken ct)
    {
        using var http = NewClient();

        string url = (_searchUrl ??= await FindSearchUrl(http, ct))
                     + $"?q={Uri.EscapeDataString(query)}&take=25&prerelease=false&semVerLevel=2.0.0";

        using var stream = await http.GetStreamAsync(url, ct);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        var list = new List<PackageInfo>();

        foreach(var p in json.RootElement.GetProperty("data").EnumerateArray())
        {
            string authors = p.TryGetProperty("authors", out var a) && a.ValueKind == JsonValueKind.Array
                ? string.Join(", ", a.EnumerateArray().Select(x => x.GetString()))
                : "";

            list.Add(new PackageInfo(
                p.GetProperty("id").GetString() ?? "",
                p.GetProperty("version").GetString() ?? "",
                (p.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "").ReplaceLineEndings(" ").Trim(),
                p.TryGetProperty("totalDownloads", out var n) && n.TryGetInt64(out var count) ? count : 0,
                authors));
        }

        return list;
    }

    private static async Task<string> FindSearchUrl(HttpClient http, CancellationToken ct)
    {
        try
        {
            using var stream = await http.GetStreamAsync(ServiceIndex, ct);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            foreach(var r in json.RootElement.GetProperty("resources").EnumerateArray())
            {
                if(r.GetProperty("@type").GetString()?.StartsWith("SearchQueryService", StringComparison.Ordinal) == true)
                    return r.GetProperty("@id").GetString() ?? FallbackSearch;
            }
        }
        catch(Exception ex) when(ex is HttpRequestException or JsonException or KeyNotFoundException)
        {
            AppPaths.Log(ex, "NuGet service index");
        }

        return FallbackSearch;
    }

    public static async Task<string> InstallAsync(string id, string version, IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        version = NuGetVersion.Normalize(version);
        using var http = NewClient();
        var framework = FrameworkAssemblyNames();

        var chosen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(string Id, string Version)>();
        queue.Enqueue((id, version));

        while(queue.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (pid, pver) = queue.Dequeue();

            if(chosen.TryGetValue(pid, out var have) && NuGetVersion.Compare(have, pver) >= 0) continue;

            if(chosen.Count > 200) throw new InvalidOperationException("This package has too many dependencies to resolve.");

            int queued = queue.Select(q => q.Id).Where(q => !q.Equals(pid, StringComparison.OrdinalIgnoreCase) && !chosen.ContainsKey(q))
                .Distinct(StringComparer.OrdinalIgnoreCase).Count();

            progress?.Report(new InstallProgress(pid, pver, chosen.Count, queued));
            pver = await DownloadAsync(http, pid, pver, ct);
            chosen[pid] = pver;

            foreach(var d in ReadDependencies(FeatureReferences.PackageFolder(pid, pver)))
            {
                if(framework.Contains(d.Id) || IsPlatformPackage(d.Id)) continue;

                queue.Enqueue(d);
            }
        }

        var root = FeatureReferences.PackageFolder(id, chosen[id]);

        await File.WriteAllLinesAsync(Path.Combine(root, FeatureReferences.ClosureFile),
            chosen.Select(kv => $"{kv.Key}/{kv.Value}"), ct);

        return FeatureReferences.NuGet(id, chosen[id]);
    }

    private static async Task<string> DownloadAsync(HttpClient http, string id, string version, CancellationToken ct)
    {
        var folder = FeatureReferences.PackageFolder(id, version);

        if(File.Exists(Path.Combine(folder, ".nuspec")) && !Directory.Exists(Path.Combine(folder, FeatureReferences.NativeFolder))) return version;

        string lower = id.ToLowerInvariant();

        using var response = await http.GetAsync($"{FlatContainer}{lower}/{version.ToLowerInvariant()}/{lower}.{version.ToLowerInvariant()}.nupkg",
            HttpCompletionOption.ResponseHeadersRead, ct);

        if(response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            var next = await NextVersionAsync(http, lower, version, ct)
                       ?? throw new InvalidOperationException($"Package {id} {version} wasn't found on nuget.org.");

            return await DownloadAsync(http, id, next, ct);
        }

        response.EnsureSuccessStatusCode();

        var temp = folder + ".tmp-" + Guid.NewGuid().ToString("N")[..6];
        Directory.CreateDirectory(temp);

        try
        {
            await using(var body = await response.Content.ReadAsStreamAsync(ct))
            {
                using var buffer = new MemoryStream();
                await body.CopyToAsync(buffer, ct);
                buffer.Position = 0;
                using var zip = new ZipArchive(buffer, ZipArchiveMode.Read);
                Extract(zip, temp);
            }

            if(Directory.Exists(folder)) Directory.Delete(folder, recursive: true);

            Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
            Directory.Move(temp, folder);
        }
        catch
        {
            try { Directory.Delete(temp, recursive: true); } catch { }

            throw;
        }

        return version;
    }

    private static async Task<string?> NextVersionAsync(HttpClient http, string lowerId, string min, CancellationToken ct)
    {
        using var response = await http.GetAsync($"{FlatContainer}{lowerId}/index.json", ct);

        if(!response.IsSuccessStatusCode) return null;

        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);

        return json.RootElement.GetProperty("versions").EnumerateArray()
            .Select(v => v.GetString() ?? "")
            .Where(v => !v.Contains('-') && NuGetVersion.Compare(v, min) >= 0)
            .OrderBy(v => v, Comparer<string>.Create(NuGetVersion.Compare))
            .FirstOrDefault();
    }

    internal static void Extract(ZipArchive zip, string target)
    {
        var nuspec = zip.Entries.FirstOrDefault(e => !e.FullName.Contains('/') && e.Name.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));
        nuspec?.ExtractToFile(Path.Combine(target, ".nuspec"));

        foreach(var prefix in new[] { "lib/", "runtimes/win/lib/" })
            ExtractBestLib(zip, prefix, target);

        foreach(var rid in FeatureReferences.WindowsRids)
            ExtractBestLib(zip, $"runtimes/{rid}/lib/", Path.Combine(target, FeatureReferences.RuntimesFolder, rid));

        foreach(var rid in FeatureReferences.WindowsRids.Prepend("win"))
        {
            string prefix = $"runtimes/{rid}/native/";

            foreach(var e in zip.Entries.Where(e => e.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                         && e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            {
                var dir = Path.Combine(target, FeatureReferences.RuntimesFolder, rid, FeatureReferences.NativeFolder);
                Directory.CreateDirectory(dir);
                e.ExtractToFile(Path.Combine(dir, e.Name), overwrite: true);
            }
        }
    }

    private static void ExtractBestLib(ZipArchive zip, string prefix, string target)
    {
        int depth = prefix.Count(c => c == '/') + 1;

        var libs = zip.Entries
            .Where(e => e.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && e.Name.Length > 0
                        && e.FullName.Count(c => c == '/') == depth)
            .GroupBy(e => e.FullName[prefix.Length..].Split('/')[0], StringComparer.OrdinalIgnoreCase)
            .Select(g => (Score: FrameworkScore(g.Key), Files: g))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .FirstOrDefault();

        if(libs.Files is null) return;

        Directory.CreateDirectory(target);

        foreach(var e in libs.Files)
        {
            if(e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                e.ExtractToFile(Path.Combine(target, e.Name), overwrite: true);
        }
    }

    internal static List<(string Id, string Version)> ReadDependencies(string folder)
    {
        var path = Path.Combine(folder, ".nuspec");

        if(!File.Exists(path)) return [];

        var doc = XDocument.Load(path);
        var dependencies = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "dependencies");

        if(dependencies is null) return [];

        IEnumerable<XElement> items;
        var groups = dependencies.Elements().Where(e => e.Name.LocalName == "group").ToList();

        if(groups.Count == 0)
            items = dependencies.Elements().Where(e => e.Name.LocalName == "dependency");
        else
        {
            var best = groups
                .Select(g => (Group: g, Score: (string?)g.Attribute("targetFramework") is { } tf ? FrameworkScore(NuSpecTfm(tf)) : 1))
                .Where(x => x.Score > 0)
                .MaxBy(x => x.Score);

            if(best.Group is null) return [];

            items = best.Group.Elements().Where(e => e.Name.LocalName == "dependency");
        }

        var list = new List<(string, string)>();

        foreach(var d in items)
        {
            if((string?)d.Attribute("id") is not { Length: > 0 } did) continue;

            string range = (string?)d.Attribute("version") ?? "0.0.0";

            string min = range.Trim('[', '(', ' ').Split(',')[0].Trim(']', ')', ' ');
            list.Add((did, min.Length == 0 ? "0.0.0" : NuGetVersion.Normalize(min)));
        }

        return list;
    }

    private static string NuSpecTfm(string tf)
    {
        tf = tf.Trim();

        if(tf.StartsWith(".NETStandard", StringComparison.OrdinalIgnoreCase)) return "netstandard" + tf[12..];

        if(tf.StartsWith(".NETCoreApp", StringComparison.OrdinalIgnoreCase)) return "netcoreapp" + tf[11..];

        if(tf.StartsWith(".NETFramework", StringComparison.OrdinalIgnoreCase)) return "netframework";

        return tf;
    }

    internal static int FrameworkScore(string tfm)
    {
        tfm = tfm.ToLowerInvariant();
        string platform = "";
        int dash = tfm.IndexOf('-');

        if(dash >= 0) (tfm, platform) = (tfm[..dash], tfm[(dash + 1)..]);

        bool windows = platform.StartsWith("windows", StringComparison.Ordinal);

        if(platform.Length > 0 && !windows) return 0;

        if(tfm.StartsWith("netstandard", StringComparison.Ordinal))
            return Version.TryParse(tfm[11..], out var s) ? 500 + s.Major * 10 + s.Minor : 0;

        if(tfm.StartsWith("netcoreapp", StringComparison.Ordinal))
            return Version.TryParse(tfm[10..], out var c) ? 1000 + c.Major * 20 + c.Minor : 0;

        if(tfm.StartsWith("net", StringComparison.Ordinal) && tfm.Contains('.')
            && Version.TryParse(tfm[3..], out var n) && n.Major >= 5 && n <= Version.Parse(Tfm[3..]))
            return 1000 + n.Major * 20 + n.Minor + (windows ? 5 : 0);

        return 0;
    }

    private static HashSet<string> FrameworkAssemblyNames() =>
        ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(f => !AppPaths.IsPrivateAssembly(f))
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsPlatformPackage(string id) =>
        id.Equals("NETStandard.Library", StringComparison.OrdinalIgnoreCase)
        || id.StartsWith("Microsoft.NETCore.", StringComparison.OrdinalIgnoreCase)
        || id.StartsWith("runtime.", StringComparison.OrdinalIgnoreCase);
}
