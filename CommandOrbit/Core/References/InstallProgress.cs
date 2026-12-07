namespace CommandOrbit.Core;

public sealed record InstallProgress(string Id, string Version, int Done, int Queued);
