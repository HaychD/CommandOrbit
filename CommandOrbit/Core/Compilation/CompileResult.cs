namespace CommandOrbit.Core;

public sealed record CompileDiagnostic(bool IsError, int Line, int Column, string Id, string Message)
{
    public string Where => Line > 0 ? $"Ln {Line}, Col {Column}" : "";
    public override string ToString() => Line > 0 ? $"Ln {Line}, Col {Column}  {Id}: {Message}" : $"{Id}: {Message}";
}

public sealed class CompileResult
{
    public required bool Success { get; init; }
    public required IReadOnlyList<CompileDiagnostic> Diagnostics { get; init; }

    public byte[]? Assembly { get; init; }

    public string? TypeName { get; init; }

    public ResolvedReferences References { get; internal set; } = ResolvedReferences.None;

    public int ErrorCount => Diagnostics.Count(d => d.IsError);
    public int WarningCount => Diagnostics.Count(d => !d.IsError);
}
