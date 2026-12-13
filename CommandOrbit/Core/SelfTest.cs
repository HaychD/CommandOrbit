using System.Text;

namespace CommandOrbit.Core;

internal static class SelfTest
{
    public static string MemoryProfile()
    {
        var sb = new StringBuilder();

        void Sample(string label)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            using var p = System.Diagnostics.Process.GetCurrentProcess();
            var info = GC.GetGCMemoryInfo();
            sb.AppendLine($"{label,-28} private {p.PrivateMemorySize64 / 1048576.0,6:N1} MB   managed heap {GC.GetTotalMemory(false) / 1048576.0,6:N1} MB   committed {info.TotalCommittedBytes / 1048576.0,6:N1} MB");
        }

        Sample("baseline");
        var build = FeatureLoader.Compile("Base64", SampleFeatures.All[0].Code);
        Sample("after compile");

        using(FeatureLoader.Load(build)) { }

        Sample("after load + unload");
        FeatureCompiler.Release();
        Sample("after compiler release");

        string code = SampleFeatures.NewFeatureTemplate;
        int run = code.LastIndexOf("ctx.Show", StringComparison.Ordinal);

        foreach(var (text, at) in new[] { (code, run + 4), (code.Insert(run, "Con"), run + 3), (code.Insert(run, "Console."), run + 8) })
        {
            var set = FeatureLoader.Complete(text, at, ResolvedReferences.None, explicitRequest: true, CancellationToken.None);

            foreach(var item in set.Items.Take(50)) _ = item.Description;

            sb.Append(set.Items.Count).Append(" items; ");
        }

        sb.AppendLine();
        Sample("after 3 completions");
        FeatureCompiler.EndAssist();
        FeatureCompiler.Release();
        Sample("after completion release");
        return sb.ToString();
    }

    public static string Run()
    {
        var report = new StringBuilder();
        bool allOk = true;

        var cases = SampleFeatures.All.Select(s => (s.Name, s.Code, ShouldCompile: true))
            .Append(("Template", SampleFeatures.NewFeatureTemplate, true))
            .Append(("Broken", "public class Feature : IOrbitFeature { public void Run(OrbitContext ctx) { int x = \"no\"; } }", false))
            .Append(("NoFeatureClass", "public class Nope { }", false))
            .Append(("UnsafeRejected", "public class Feature : IOrbitFeature { public unsafe void Run(OrbitContext ctx) { int* p = null; } }", false))

            .Append(("CSharp14", """
                public static class Ext { extension(string s) { public string Twice => s + s; } }
                public class Feature : IOrbitFeature
                {
                    public string Name { get => field ?? ""; set => field = value.Twice; }
                    public void Run(OrbitContext ctx) { Name = "a"; }
                }
                """, true))
            .Append(("CSharp15", """
                public union Pet(int, string);
                public class Feature : IOrbitFeature
                {
                    public void Run(OrbitContext ctx)
                    {
                        List<string> names = [with(capacity: 2), "a", "b"];
                        Pet pet = names[0];
                        ctx.Notify(pet switch { int i => i.ToString(), string s => s });
                    }
                }
                """, true))
            .Append(("Namespaced","namespace A.B { public class Outer { public class F : IOrbitFeature { public void Run(OrbitContext c) { } } } }", true));

        foreach(var (name, code, shouldCompile) in cases)
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var result = FeatureLoader.Compile(name, code);
                string loadedType = "-";

                if(result.Success)
                {
                    using var loaded = FeatureLoader.Load(result);
                    loadedType = loaded.Type.FullName ?? "?";
                }

                bool ok = result.Success == shouldCompile;
                allOk &= ok;
                report.AppendLine($"{(ok ? "PASS" : "FAIL")}  {name,-22} success={result.Success} type={loadedType} {sw.ElapsedMilliseconds}ms");

                foreach(var d in result.Diagnostics.Where(d => d.IsError)) report.AppendLine($"        {d}");
            }
            catch(Exception ex)
            {
                allOk = false;
                report.AppendLine($"FAIL  {name}: {ex}");
            }
        }

        allOk &= Completion(report);
        allOk &= References(report);
        allOk &= NuGetOffline(report);

        report.Insert(0, allOk ? "ALL PASSED\n" : "SOME FAILED\n");
        return report.ToString();
    }

    private static bool Completion(StringBuilder report)
    {
        const string Body = "public class Feature : IOrbitFeature { public void Run(OrbitContext ctx) { int count = 1; string name = \"x\"; string? maybe = null; § } }";

        var cases = new (string Label, string Code, string[] Expect)[]
        {
            ("ctx members", Body.Replace("§", "ctx.|"), ["Show", "Ask", "Clipboard", "!count"]),
            ("locals in scope", Body.Replace("§", "cou|"), ["count", "name", "Console", "foreach", "ctx"]),
            ("static members", Body.Replace("§", "Console.|"), ["WriteLine", "!Length"]),
            ("string members", Body.Replace("§", "name.|"), ["Length", "Substring", "Select", "!WriteLine"]),
            ("conditional access", Body.Replace("§", "maybe?.|"), ["Length"]),
            ("using namespaces", "using Sys|", ["System", "!String"]),
            ("using sub-namespaces", "using System.|", ["IO", "Text", "Diagnostics", "!String"]),
            ("interpolation hole", Body.Replace("§", "var s = $\"{name.|}\";"), ["Length"]),
            ("no list in strings", Body.Replace("§", "var s = \"abc.|\";"), []),
            ("no list in comments", Body.Replace("§", "// ctx.|\n"), []),
            ("no list for new names", Body.Replace("§", "var na|"), []),
        };

        bool ok = true;

        foreach(var (label, raw, expect) in cases)
        {
            int at = raw.IndexOf('|');
            string code = raw.Remove(at, 1);

            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var set = FeatureLoader.Complete(code, at, ResolvedReferences.None, explicitRequest: false, CancellationToken.None);
                var names = set.Items.Select(i => i.Text).ToHashSet(StringComparer.Ordinal);
                var missing = expect.Where(e => e.StartsWith('!') ? names.Contains(e[1..]) : !names.Contains(e)).ToList();
                bool pass = missing.Count == 0 && (expect.Length > 0 || set.Items.Count == 0);
                ok &= pass;

                report.AppendLine($"{(pass ? "PASS" : "FAIL")}  Completion: {label,-22} {set.Items.Count} items {sw.ElapsedMilliseconds}ms"
                                  + (pass ? "" : $"  wrong: {string.Join(", ", missing)}"));
            }
            catch(Exception ex)
            {
                ok = false;
                report.AppendLine($"FAIL  Completion: {label}: {ex}");
            }
        }

        var write = FeatureLoader.Complete(Body.Replace("§", "Console."), Body.IndexOf('§') + 8, ResolvedReferences.None, false, CancellationToken.None)
            .Items.FirstOrDefault(i => i.Text == "WriteLine");

        bool described = write?.Description.Contains("Console.WriteLine(") == true && write.Description.Contains("overload");
        ok &= described;
        report.AppendLine($"{(described ? "PASS" : "FAIL")}  Completion: description [{write?.Description.Split('\n')[0]}]");
        return ok;
    }

    private static bool NuGetOffline(StringBuilder report)
    {
        var fails = new List<string>();
        string temp = Directory.CreateTempSubdirectory("orbit-nupkg").FullName;

        try
        {
            using(var buffer = new MemoryStream())
            {
                using(var zip = new System.IO.Compression.ZipArchive(buffer, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
                {
                    void Add(string name, string text)
                    {
                        using var w = new StreamWriter(zip.CreateEntry(name).Open());
                        w.Write(text);
                    }

                    Add("Demo.nuspec", $"""
                        <?xml version="1.0"?>
                        <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><id>Demo</id><version>1.0.0</version>
                        <dependencies>
                          <group targetFramework=".NETFramework4.6.2"><dependency id="Old" version="1.0.0" /></group>
                          <group targetFramework=".NETStandard2.0"><dependency id="Std" version="2.0.0" /></group>
                          <group targetFramework="net8.0"><dependency id="Modern" version="[3.1, 4.0)" /><dependency id="Exact" version="[5.0]" /></group>
                          <group targetFramework="net{Environment.Version.Major + 1}.0"><dependency id="Future" version="1.0.0" /></group>
                        </dependencies></metadata></package>
                        """);

                    Add("lib/net48/Demo.dll", "framework");
                    Add("lib/netstandard2.0/Demo.dll", "standard");
                    Add("lib/net8.0/Demo.dll", "net8");
                    Add("lib/net8.0/Demo.xml", "<doc/>");
                    Add("lib/net8.0-android34.0/Demo.dll", "android");
                    Add("lib/net8.0/de/Demo.resources.dll", "satellite");
                    Add("runtimes/win-x64/native/demo_native.dll", "native-x64");
                    Add("runtimes/win-x86/native/demo_native.dll", "native-x86");
                    Add("runtimes/win-x86/lib/net8.0/Demo.Arch.dll", "arch-x86");
                    Add("lib/net8.0/Demo.Helper.dll", "helper");
                    Add("runtimes/win/lib/net8.0/Demo.Helper.dll", "helper-win");
                    Add("runtimes/unix/lib/net8.0/Demo.Helper.dll", "helper-unix");
                    Add("runtimes/linux-x64/native/libdemo.so", "linux");
                }

                buffer.Position = 0;
                using var read = new System.IO.Compression.ZipArchive(buffer, System.IO.Compression.ZipArchiveMode.Read);
                NuGetClient.Extract(read, temp);
            }

            if(File.ReadAllText(Path.Combine(temp, "Demo.dll")) != "net8") fails.Add("picked the wrong lib folder");

            if(!File.Exists(Path.Combine(temp, "Demo.xml"))) fails.Add("docs not extracted");

            if(File.ReadAllText(Path.Combine(temp, "Demo.Helper.dll")) != "helper-win") fails.Add("windows-specific lib not used");

            if(File.Exists(Path.Combine(temp, "Demo.resources.dll"))) fails.Add("satellite extracted");

            foreach(var (rid, want) in new[] { ("win-x64", "native-x64"), ("win-x86", "native-x86") })
            {
                var dlls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var native = new List<string>();
                FeatureReferences.AddPackageFiles(temp, rid, dlls, native);
                string? got = native.Count == 1 ? File.ReadAllText(native[0]) : null;

                if(got != want) fails.Add($"{rid} native was [{got ?? native.Count + " files"}]");

                if(dlls.ContainsKey("Demo.Arch.dll") != (rid == "win-x86")) fails.Add($"{rid} arch-specific lib wrong");
            }

            Directory.CreateDirectory(Path.Combine(temp, FeatureReferences.NativeFolder));

            if(FeatureReferences.AddPackageFiles(temp, "win-x86", [], []) || !FeatureReferences.AddPackageFiles(temp, "win-x64", [], []))
                fails.Add("old 64-bit package layout not detected");

            var deps = NuGetClient.ReadDependencies(temp);
            string depText = string.Join(",", deps.Select(d => $"{d.Id}@{d.Version}"));

            if(depText != "Modern@3.1.0,Exact@5.0.0") fails.Add($"deps were [{depText}]");

            if(NuGetClient.FrameworkScore(AppInfo.TargetFramework + "-windows") <= NuGetClient.FrameworkScore(AppInfo.TargetFramework)
                || NuGetClient.FrameworkScore(AppInfo.TargetFramework) <= NuGetClient.FrameworkScore("netcoreapp3.1")
                || NuGetClient.FrameworkScore("netcoreapp3.1") <= NuGetClient.FrameworkScore("netstandard2.1")
                || NuGetClient.FrameworkScore("net472") != 0 || NuGetClient.FrameworkScore($"net{Environment.Version.Major + 1}.0") != 0
                || NuGetClient.FrameworkScore("net9.0-ios18.0") != 0)
                fails.Add("framework ranking");

            if(NuGetVersion.Normalize("1.0") != "1.0.0" || NuGetVersion.Normalize("2.1.0.0+abc") != "2.1.0"
                || NuGetVersion.Compare("1.10.0", "1.9.0") <= 0 || NuGetVersion.Compare("2.0.0-beta", "2.0.0") >= 0)
                fails.Add("versions");

            if(!FeatureReferences.TryParseNuGet("nuget:Humanizer.Core/2.14.1", out var id, out var v) || id != "Humanizer.Core" || v != "2.14.1")
                fails.Add("reference parsing");
        }
        catch(Exception ex)
        {
            fails.Add(ex.ToString());
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch(IOException) { }
        }

        bool pass = fails.Count == 0;
        report.AppendLine($"{(pass ? "PASS" : "FAIL")}  NuGet unpacking (framework choice, deps, native, versions, {FeatureReferences.CurrentRid})" + (pass ? "" : ": " + string.Join("; ", fails)));
        return pass;
    }

    private static bool References(StringBuilder report)
    {
        string temp = Directory.CreateTempSubdirectory("orbit-refs").FullName;

        try
        {
            var lib = FeatureLoader.Compile("GreeterLib", """
                namespace Lib { public static class Greeter { public static string Hi(string n) => "hi " + n; } }
                public class Unused : IOrbitFeature { public void Run(OrbitContext c) { } }
                """);

            string dll = Path.Combine(temp, "OrbitFeature_GreeterLib.dll");
            File.WriteAllBytes(dll, lib.Assembly!);

            File.WriteAllText(Path.ChangeExtension(dll, ".xml"),
                """<?xml version="1.0"?><doc><members><member name="M:Lib.Greeter.Hi(System.String)"><summary>Says hi to <paramref name="n"/>.</summary></member></members></doc>""");

            const string Code = """
                public class Feature : IOrbitFeature
                {
                    public static string Test() => Lib.Greeter.Hi("orbit");
                    public void Run(OrbitContext ctx) { }
                }
                """;

            var fails = new List<string>();

            var without = FeatureLoader.Compile("UsesLib", Code);

            if(without.Success) fails.Add("compiled without the reference");

            var store = new FeatureStore(Path.Combine(temp, "Features"));
            var feature = store.Save(null, "UsesLib", "", [], Code, null, false, [dll]);

            if(feature.Manifest.References is not ["lib/OrbitFeature_GreeterLib.dll"]) fails.Add($"manifest has [{string.Join(", ", feature.Manifest.References)}]");

            if(!File.Exists(Path.Combine(feature.Folder, "lib", "OrbitFeature_GreeterLib.xml"))) fails.Add("docs not copied");

            var build = FeatureLoader.GetBuild(feature);

            if(!build.Success) fails.Add("build failed: " + string.Join("; ", build.Diagnostics));
            else
            {
                using var loaded = FeatureLoader.Load(build);
                var result = loaded.Type.GetMethod("Test")!.Invoke(null, null) as string;

                if(result != "hi orbit") fails.Add($"ran and got [{result}]");
            }

            var hi = FeatureLoader.Complete(Code.Replace("Hi(\"orbit\")", "Hi"), Code.IndexOf("Hi(", StringComparison.Ordinal) + 2,
                    FeatureLoader.ReferencesOf(feature), false, CancellationToken.None)
                .Items.FirstOrDefault(i => i.Text == "Hi");

            if(hi?.Description.Contains("Says hi to n.") != true) fails.Add($"docs: [{hi?.Description}]");

            var missing = FeatureReferences.Resolve(["lib/Nope.dll", "nuget:Nope/1.0.0"], feature.Folder);

            if(missing.Problems.Count != 2) fails.Add("missing references not reported");

            bool pass = fails.Count == 0;
            report.AppendLine($"{(pass ? "PASS" : "FAIL")}  References (DLL import, compile, load, docs)" + (pass ? "" : ": " + string.Join("; ", fails)));
            return pass;
        }
        catch(Exception ex)
        {
            report.AppendLine($"FAIL  References: {ex}");
            return false;
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch(IOException) { } catch(UnauthorizedAccessException) { }
        }
    }
}
