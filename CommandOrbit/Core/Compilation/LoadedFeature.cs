using System.Runtime.Loader;

namespace CommandOrbit.Core;

public sealed class LoadedFeature : IDisposable
{
    private AssemblyLoadContext? _context;

    internal LoadedFeature(AssemblyLoadContext context, Type type)
    {
        _context = context;
        Type = type;
    }

    public Type Type { get; private set; }

    public void Dispose()
    {
        Type = typeof(void);
        _context?.Unload();
        _context = null;
    }
}
