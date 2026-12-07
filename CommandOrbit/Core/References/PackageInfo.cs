namespace CommandOrbit.Core;

public sealed record PackageInfo(string Id, string Version, string Description, long Downloads, string Authors)
{
    public string DownloadsText => Downloads switch
    {
        >= 1_000_000_000 => $"{Downloads / 1_000_000_000.0:0.#}B downloads",
        >= 1_000_000 => $"{Downloads / 1_000_000.0:0.#}M downloads",
        >= 1_000 => $"{Downloads / 1_000.0:0.#}K downloads",
        _ => $"{Downloads} downloads",
    };
}
