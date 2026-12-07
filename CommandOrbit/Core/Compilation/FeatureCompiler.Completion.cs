using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommandOrbit.Core;

internal static partial class FeatureCompiler
{
    private static readonly Dictionary<string, (string Stamp, AssemblyMetadata Metadata, MetadataReference Reference)> Extras =
        new(StringComparer.OrdinalIgnoreCase);

    private static CSharpCompilation? _assist;
    private static SyntaxTree? _assistTree;
    private static string _assistKey = "";

    private static int _generation;

    private static HashSet<string>? _frameworkFiles;

    private static readonly SymbolDisplayFormat DetailFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeVariance,
        memberOptions: SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeType
                       | SymbolDisplayMemberOptions.IncludeContainingType | SymbolDisplayMemberOptions.IncludeRef
                       | SymbolDisplayMemberOptions.IncludeConstantValue,
        kindOptions: SymbolDisplayKindOptions.IncludeTypeKeyword | SymbolDisplayKindOptions.IncludeNamespaceKeyword,
        propertyStyle: SymbolDisplayPropertyStyle.ShowReadWriteDescriptor,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName
                          | SymbolDisplayParameterOptions.IncludeDefaultValue | SymbolDisplayParameterOptions.IncludeParamsRefOut
                          | SymbolDisplayParameterOptions.IncludeExtensionThis,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes
                              | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier
                              | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

    private static readonly string[] StatementKeywords =
    [
        "abstract", "as", "async", "await", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
        "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "dynamic", "else", "enum",
        "event", "explicit", "false", "finally", "float", "for", "foreach", "get", "goto", "if", "implicit", "in",
        "init", "int", "interface", "internal", "is", "lock", "long", "nameof", "namespace", "new", "not", "null",
        "object", "operator", "or", "and", "out", "override", "params", "partial", "private", "protected", "public",
        "readonly", "record", "ref", "required", "return", "sbyte", "sealed", "set", "short", "sizeof", "static",
        "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked",
        "ushort", "using", "var", "virtual", "void", "when", "where", "while", "with", "yield",
    ];

    public static CompletionSet Complete(string code, int position, IReadOnlyList<string>? extraReferences, bool explicitRequest, CancellationToken ct)
    {
        lock(Gate)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                return CompleteCore(code, position, extraReferences, explicitRequest, ct);
            }
            finally
            {
                ScheduleRelease();
            }
        }
    }

    public static void EndAssist()
    {
        lock(Gate)
        {
            _assist = null;
            _assistTree = null;
            _assistKey = "";
        }
    }

    private static CompletionSet CompleteCore(string code, int position, IReadOnlyList<string>? extraReferences, bool explicitRequest, CancellationToken ct)
    {
        position = Math.Clamp(position, 0, code.Length);
        int start = position;

        while(start > 0 && IsIdentifierChar(code[start - 1])) start--;

        if(start < position && char.IsDigit(code[start])) return CompletionSet.Empty;

        var parse = new CSharpParseOptions(ScriptLanguage);
        var tree = CSharpSyntaxTree.ParseText(code, parse, path: "Feature.cs", cancellationToken: ct);
        var root = tree.GetRoot(ct);

        if(InCommentOrString(root, position)) return CompletionSet.Empty;

        var compilation = AssistCompilation(tree, parse, extraReferences);
        var model = compilation.GetSemanticModel(tree);

        IEnumerable<ISymbol> symbols;
        bool keywords = false;

        if(start > 0 && code[start - 1] == '.')
        {
            var dot = root.FindToken(start - 1);

            if(!dot.IsKind(SyntaxKind.DotToken)) return CompletionSet.Empty;

            symbols = MembersAfterDot(model, dot, position, ct);

            if(dot.Parent?.FirstAncestorOrSelf<UsingDirectiveSyntax>() is { } inUsing && NamespacesOnly(inUsing))
                symbols = symbols.OfType<INamespaceSymbol>();
        }
        else if(root.FindToken(Math.Max(0, start - 1)).Parent?.FirstAncestorOrSelf<UsingDirectiveSyntax>() is { } usingDirective)
        {
            bool namespacesOnly = NamespacesOnly(usingDirective);
            symbols = model.LookupNamespacesAndTypes(position).Where(s => !namespacesOnly || s is INamespaceSymbol);
        }
        else
        {
            if(!explicitRequest && start < position && IsDeclarationName(root.FindToken(start))) return CompletionSet.Empty;

            symbols = model.LookupSymbols(position);
            keywords = true;
        }

        ct.ThrowIfCancellationRequested();
        int generation = _generation;
        var items = new List<CompletionEntry>();

        foreach(var group in symbols.Where(Visible).GroupBy(s => s.Name, StringComparer.Ordinal))
        {
            var all = group.ToArray();
            var first = all[0];
            items.Add(new CompletionEntry(first.Name, KindOf(first), () => DescribeSafely(first, all.Length, generation)));
        }

        if(keywords)
        {
            var names = new HashSet<string>(items.Select(i => i.Text), StringComparer.Ordinal);
            items.AddRange(StatementKeywords.Where(names.Add).Select(k => new CompletionEntry(k, CompletionKind.Keyword)));
        }

        items.Sort((a, b) =>
        {
            int c = string.Compare(a.Text, b.Text, StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.CompareOrdinal(a.Text, b.Text);
        });

        return new CompletionSet(start, items);
    }

    private static IEnumerable<ISymbol> MembersAfterDot(SemanticModel model, SyntaxToken dot, int position, CancellationToken ct)
    {
        ExpressionSyntax? left = dot.Parent switch
        {
            MemberAccessExpressionSyntax ma => ma.Expression,
            QualifiedNameSyntax qn => qn.Left,
            MemberBindingExpressionSyntax mb => mb.Ancestors().OfType<ConditionalAccessExpressionSyntax>()
                .FirstOrDefault(c => c.WhenNotNull.Span.Contains(mb.Span))?.Expression,
            _ => null,
        };

        if(left is null) return [];

        var symbol = model.GetSymbolInfo(left, ct) is { Symbol: { } s } ? s : model.GetSymbolInfo(left, ct).CandidateSymbols.FirstOrDefault();

        switch(symbol)
        {
            case INamespaceSymbol ns:
                return model.LookupNamespacesAndTypes(position, ns);
            case INamedTypeSymbol type:
                return model.LookupStaticMembers(position, type);
        }

        var leftType = model.GetTypeInfo(left, ct).Type;

        if(leftType is null || leftType.TypeKind == TypeKind.Error) return [];

        if(dot.Parent is MemberBindingExpressionSyntax && leftType is INamedTypeSymbol { IsValueType: true, TypeArguments: [var inner] }
            && leftType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            leftType = inner;

        return model.LookupSymbols(position, leftType, includeReducedExtensionMethods: true)
            .Where(s => !s.IsStatic || s is IMethodSymbol { ReducedFrom: not null } or IMethodSymbol { IsExtensionMethod: true });
    }

    private static bool Visible(ISymbol s) => s switch
    {
        { CanBeReferencedByName: false } => false,
        IMethodSymbol m => m.MethodKind is MethodKind.Ordinary or MethodKind.ReducedExtension or MethodKind.LocalFunction,
        INamedTypeSymbol t => !t.Name.StartsWith('<'),
        _ => true,
    };

    private static CompletionKind KindOf(ISymbol s) => s switch
    {
        INamespaceSymbol => CompletionKind.Namespace,
        INamedTypeSymbol t => t.TypeKind switch
        {
            TypeKind.Struct => CompletionKind.Struct,
            TypeKind.Interface => CompletionKind.Interface,
            TypeKind.Enum => CompletionKind.Enum,
            TypeKind.Delegate => CompletionKind.Delegate,
            _ => CompletionKind.Class,
        },
        IMethodSymbol m => m.ReducedFrom is not null || m.IsExtensionMethod ? CompletionKind.ExtensionMethod : CompletionKind.Method,
        IPropertySymbol => CompletionKind.Property,
        IFieldSymbol { ContainingType.TypeKind: TypeKind.Enum } => CompletionKind.EnumMember,
        IFieldSymbol f => f.IsConst ? CompletionKind.Constant : CompletionKind.Field,
        IEventSymbol => CompletionKind.Event,
        ILocalSymbol or IRangeVariableSymbol => CompletionKind.Local,
        IParameterSymbol => CompletionKind.Parameter,
        ITypeParameterSymbol => CompletionKind.TypeParameter,
        _ => CompletionKind.Field,
    };

    private static string DescribeSafely(ISymbol s, int overloads, int generation)
    {
        if(!Monitor.TryEnter(Gate, 100)) return s.Name;

        try
        {
            return generation == _generation && _metadata is not null ? Describe(s, overloads) : s.Name;
        }
        finally
        {
            Monitor.Exit(Gate);
        }
    }

    private static string Describe(ISymbol s, int overloads)
    {
        try
        {
            string text = s is ILocalSymbol or IParameterSymbol or IRangeVariableSymbol
                ? $"({(s is IParameterSymbol ? "parameter" : "local")}) {s.ToDisplayString(DetailFormat)}"
                : s.ToDisplayString(DetailFormat);

            if(overloads > 1) text += $"   (+{overloads - 1} overload{(overloads > 2 ? "s" : "")})";

            if(Summary(s) is { Length: > 0 } summary) text += "\n" + summary;

            return text;
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Completion description");
            return s.Name;
        }
    }

    private static string? Summary(ISymbol s)
    {
        var xml = s.GetDocumentationCommentXml(expandIncludes: false);

        if(string.IsNullOrWhiteSpace(xml)) return null;

        try
        {
            var doc = System.Xml.Linq.XElement.Parse(xml);
            var summary = doc.Element("summary");

            if(summary is null) return null;

            foreach(var cref in summary.Descendants().Where(e => e.Attribute("cref") is not null || e.Attribute("name") is not null).ToList())
            {
                var target = (string?)cref.Attribute("cref") ?? (string?)cref.Attribute("name") ?? "";
                int colon = target.IndexOf(':');
                cref.ReplaceWith(target[(colon + 1)..].Split('.').Last());
            }

            var text = string.Join(' ', summary.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return text.Length > 400 ? text[..400] + "…" : text;
        }
        catch(System.Xml.XmlException)
        {
            return null;
        }
    }

    private static bool InCommentOrString(SyntaxNode root, int position)
    {
        if(position == 0) return false;

        var trivia = root.FindTrivia(position - 1);

        if(trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia
                or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia
                or SyntaxKind.DisabledTextTrivia
            && trivia.Span.Start < position)
            return true;

        var token = root.FindToken(position - 1);

        if(token.Kind() is not (SyntaxKind.StringLiteralToken or SyntaxKind.CharacterLiteralToken
                or SyntaxKind.InterpolatedStringTextToken or SyntaxKind.Utf8StringLiteralToken
                or SyntaxKind.SingleLineRawStringLiteralToken or SyntaxKind.MultiLineRawStringLiteralToken
                or SyntaxKind.Utf8SingleLineRawStringLiteralToken or SyntaxKind.Utf8MultiLineRawStringLiteralToken))
            return false;

        return token.Span.Start < position && (position < token.Span.End || token.ContainsDiagnostics);
    }

    private static bool IsDeclarationName(SyntaxToken token)
    {
        if(!token.IsKind(SyntaxKind.IdentifierToken)) return false;

        return token.Parent switch
        {
            VariableDeclaratorSyntax v => v.Identifier == token,
            ParameterSyntax p => p.Identifier == token,
            SingleVariableDesignationSyntax d => d.Identifier == token,
            ForEachStatementSyntax f => f.Identifier == token,
            CatchDeclarationSyntax c => c.Identifier == token,
            BaseTypeDeclarationSyntax t => t.Identifier == token,
            MethodDeclarationSyntax m => m.Identifier == token,
            PropertyDeclarationSyntax p => p.Identifier == token,
            LocalFunctionStatementSyntax l => l.Identifier == token,
            TypeParameterSyntax t => t.Identifier == token,
            _ => false,
        };
    }

    private static bool NamespacesOnly(UsingDirectiveSyntax u) =>
        !u.StaticKeyword.IsKind(SyntaxKind.StaticKeyword) && u.Alias is null;

    private static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static CSharpCompilation AssistCompilation(SyntaxTree tree, CSharpParseOptions parse, IReadOnlyList<string>? extraReferences)
    {
        var references = WithExtras(extraReferences);
        string key = string.Join("\n", extraReferences ?? []) + "\n" + Extras.Count;

        if(_assist is not null && _assistTree is not null && key == _assistKey)
            _assist = _assist.ReplaceSyntaxTree(_assistTree, tree);
        else
        {
            var usings = CSharpSyntaxTree.ParseText(GlobalUsings, parse, path: "GlobalUsings.g.cs");

            _assist = CSharpCompilation.Create("OrbitAssist", [usings, tree], references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                    allowUnsafe: false, nullableContextOptions: NullableContextOptions.Annotations, concurrentBuild: false));

            _assistKey = key;
        }

        _assistTree = tree;
        return _assist;
    }

    private static List<MetadataReference> WithExtras(IReadOnlyList<string>? extraReferences)
    {
        var framework = EnsureReferences();

        if(extraReferences is null || extraReferences.Count == 0) return framework;

        _frameworkFiles ??= framework.Select(r => Path.GetFileName(r.Display ?? "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var list = new List<MetadataReference>(framework.Count + extraReferences.Count);
        list.AddRange(framework);

        foreach(var path in extraReferences)
        {
            if(_frameworkFiles.Contains(Path.GetFileName(path))) continue;

            try
            {
                var info = new FileInfo(path);
                string stamp = $"{info.Length}|{info.LastWriteTimeUtc.Ticks}";

                if(!Extras.TryGetValue(path, out var cached) || cached.Stamp != stamp)
                {
                    if(cached.Metadata is not null)
                    {
                        cached.Metadata.Dispose();
                        _generation++;
                        _assist = null;
                    }

                    var metadata = AssemblyMetadata.CreateFromImage(File.ReadAllBytes(path));
                    var xml = Path.ChangeExtension(path, ".xml");
                    var docs = File.Exists(xml) ? new XmlDocs(xml) : null;
                    cached = (stamp, metadata, metadata.GetReference(docs, filePath: path));
                    Extras[path] = cached;
                }

                list.Add(cached.Reference);
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or BadImageFormatException)
            {
                AppPaths.Log(ex, $"Reference {path}");
            }
        }

        return list;
    }

    private static void ReleaseExtras()
    {
        foreach(var (_, (_, metadata, _)) in Extras) metadata.Dispose();
        _generation++;
        Extras.Clear();
        _frameworkFiles = null;
        _assist = null;
        _assistTree = null;
        _assistKey = "";
    }
}
