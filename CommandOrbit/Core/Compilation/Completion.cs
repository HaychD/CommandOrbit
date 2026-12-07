namespace CommandOrbit.Core;

public enum CompletionKind
{
    Keyword, Namespace, Class, Struct, Interface, Enum, Delegate, Method, ExtensionMethod,
    Property, Field, Constant, EnumMember, Event, Local, Parameter, TypeParameter,
}

public sealed class CompletionEntry(string text, CompletionKind kind, Func<string>? describe = null)
{
    private string? _description;

    public string Text { get; } = text;
    public CompletionKind Kind { get; } = kind;

    public string Description => _description ??= describe?.Invoke() ?? (Kind == CompletionKind.Keyword ? "keyword" : Text);
}

public sealed record CompletionSet(int Start, IReadOnlyList<CompletionEntry> Items)
{
    public static readonly CompletionSet Empty = new(0, []);
}
