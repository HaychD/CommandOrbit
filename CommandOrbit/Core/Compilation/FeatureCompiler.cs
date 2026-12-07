using System.Runtime;
using System.Text;
using CommandOrbit.Sdk;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CommandOrbit.Core;

internal static partial class FeatureCompiler
{
    private const string GlobalUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Text;
        global using System.Threading;
        global using System.Threading.Tasks;
        global using CommandOrbit.Sdk;
        """;

    internal const LanguageVersion ScriptLanguage = LanguageVersion.CSharp14;

    private static readonly TimeSpan IdleRelease = TimeSpan.FromSeconds(90);

    private static readonly object Gate = new();
    private static List<AssemblyMetadata>? _metadata;
    private static List<MetadataReference>? _references;
    private static Timer? _releaseTimer;

    public static void Warmup() => Task.Run(() =>
    {
        try
        {
            lock(Gate)
            {
                EnsureReferences();
                ScheduleRelease();
            }
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Compiler warmup");
        }
    });

    public static CompileResult Compile(string name, string code, IReadOnlyList<string>? extraReferences = null)
    {
        lock(Gate)
        {
            try
            {
                return CompileCore(name, code, WithExtras(extraReferences));
            }
            finally
            {
                ScheduleRelease();
            }
        }
    }

    private static CompileResult CompileCore(string name, string code, List<MetadataReference> references)
    {
        var parse = new CSharpParseOptions(ScriptLanguage);
        var userTree = CSharpSyntaxTree.ParseText(code, parse, path: "Feature.cs", encoding: Encoding.UTF8);
        var usingsTree = CSharpSyntaxTree.ParseText(GlobalUsings, parse, path: "GlobalUsings.g.cs", encoding: Encoding.UTF8);

        string asmName = "OrbitFeature_" + new string(name.Where(char.IsAsciiLetterOrDigit).ToArray());

        var compilation = CSharpCompilation.Create(
            asmName,
            [usingsTree, userTree],
            references,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release,
                allowUnsafe: false,
                nullableContextOptions: NullableContextOptions.Annotations,
                concurrentBuild: false));

        using var pe = new MemoryStream();
        var emit = compilation.Emit(pe);

        var diagnostics = emit.Diagnostics
            .Where(d => d.Severity >= DiagnosticSeverity.Warning && !d.IsSuppressed)
            .Select(d => ToDiagnostic(d, userTree))
            .OrderByDescending(d => d.IsError)
            .ThenBy(d => d.Line)
            .ToList();

        if(!emit.Success)
            return new CompileResult { Success = false, Diagnostics = diagnostics };

        var iface = compilation.GetTypeByMetadataName(typeof(IOrbitFeature).FullName!)
            ?? throw new InvalidOperationException("IOrbitFeature is missing from the compiler references.");

        var candidate = AllTypes(compilation.Assembly.GlobalNamespace)
            .FirstOrDefault(t => t.TypeKind == TypeKind.Class && !t.IsAbstract && !t.IsStatic && !t.IsGenericType
                                 && t.AllInterfaces.Contains(iface, SymbolEqualityComparer.Default));

        string? problem = candidate is null
            ? "No class implementing IOrbitFeature was found. Add e.g. `public class Feature : IOrbitFeature { public void Run(OrbitContext ctx) { ... } }`."
            : !candidate.InstanceConstructors.Any(c => c.Parameters.Length == 0
                                                       && c.DeclaredAccessibility == Microsoft.CodeAnalysis.Accessibility.Public)
                ? $"'{candidate.Name}' needs a public parameterless constructor."
                : null;

        if(problem is not null)
        {
            diagnostics.Insert(0, new CompileDiagnostic(true, 0, 0, "ORBIT01", problem));
            return new CompileResult { Success = false, Diagnostics = diagnostics };
        }

        return new CompileResult
        {
            Success = true,
            Diagnostics = diagnostics,
            Assembly = pe.ToArray(),
            TypeName = MetadataName(candidate!),
        };
    }

    private static string MetadataName(INamedTypeSymbol type)
    {
        var name = type.MetadataName;

        for(var outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
            name = outer.MetadataName + "+" + name;

        var ns = type.ContainingNamespace;
        return ns is null || ns.IsGlobalNamespace ? name : ns.ToDisplayString() + "." + name;
    }

    private static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns)
    {
        foreach(var member in ns.GetMembers())
        {
            if(member is INamespaceSymbol child)
                foreach(var t in AllTypes(child)) yield return t;
            else if(member is INamedTypeSymbol type)
                foreach(var t in WithNested(type)) yield return t;
        }

        static IEnumerable<INamedTypeSymbol> WithNested(INamedTypeSymbol type)
        {
            yield return type;

            foreach(var nested in type.GetTypeMembers())
                foreach(var t in WithNested(nested)) yield return t;
        }
    }

    private static CompileDiagnostic ToDiagnostic(Diagnostic d, SyntaxTree userTree)
    {
        int line = 0, col = 0;

        if(d.Location.IsInSource && d.Location.SourceTree == userTree)
        {
            var pos = d.Location.GetLineSpan().StartLinePosition;
            line = pos.Line + 1;
            col = pos.Character + 1;
        }

        return new CompileDiagnostic(d.Severity == DiagnosticSeverity.Error, line, col, d.Id, d.GetMessage());
    }

    private static List<MetadataReference> EnsureReferences()
    {
        if(_references is not null) return _references;

        var paths = ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Append(typeof(IOrbitFeature).Assembly.Location)
            .Where(p => !string.IsNullOrEmpty(p) && File.Exists(p))
            .Where(p => !AppPaths.IsPrivateAssembly(Path.GetFileName(p)))
            .DistinctBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase);

        var metadata = new List<AssemblyMetadata>();
        var references = new List<MetadataReference>();

        foreach(var p in paths)
        {
            try
            {
                var m = AssemblyMetadata.CreateFromFile(p);
                metadata.Add(m);
                references.Add(m.GetReference(filePath: p));
            }
            catch(Exception ex)
            {
                AppPaths.Log(ex, $"Skipping reference {p}");
            }
        }

        _metadata = metadata;
        _references = references;
        return references;
    }

    private static void ScheduleRelease()
    {
        _releaseTimer ??= new Timer(_ => Release(), null, Timeout.Infinite, Timeout.Infinite);
        _releaseTimer.Change(IdleRelease, Timeout.InfiniteTimeSpan);
    }

    internal static void Release()
    {
        lock(Gate)
        {
            if(_metadata is null) return;

            foreach(var m in _metadata) m.Dispose();

            _metadata = null;
            _references = null;
            ReleaseExtras();
        }

        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
    }
}
