namespace CommandOrbit.Core;

public sealed record ResolvedReferences(IReadOnlyList<string> Dlls, IReadOnlyList<string> NativeDlls, IReadOnlyList<string> Problems)
{
    public static readonly ResolvedReferences None = new([], [], []);
}
