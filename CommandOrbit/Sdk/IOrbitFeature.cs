namespace CommandOrbit.Sdk;

/// <summary>A feature. A new instance is created each time it runs.</summary>
public interface IOrbitFeature
{
    void Run(OrbitContext ctx);
}
