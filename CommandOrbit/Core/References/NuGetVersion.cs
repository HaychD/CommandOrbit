namespace CommandOrbit.Core;

internal static class NuGetVersion
{
    public static int Compare(string a, string b)
    {
        Split(a, out var na, out var pa);
        Split(b, out var nb, out var pb);

        for(int i = 0; i < Math.Max(na.Length, nb.Length); i++)
        {
            long x = i < na.Length ? na[i] : 0, y = i < nb.Length ? nb[i] : 0;

            if(x != y) return x.CompareTo(y);
        }

        if(pa.Length == 0 || pb.Length == 0) return pb.Length.CompareTo(pa.Length);

        return string.Compare(pa, pb, StringComparison.OrdinalIgnoreCase);
    }

    public static string Normalize(string v)
    {
        v = v.Trim();
        int plus = v.IndexOf('+');

        if(plus >= 0) v = v[..plus];

        int dash = v.IndexOf('-');
        string core = dash >= 0 ? v[..dash] : v, pre = dash >= 0 ? v[dash..] : "";
        var parts = core.Split('.').Select(p => long.TryParse(p, out var n) ? n.ToString() : p).ToList();

        while(parts.Count < 3) parts.Add("0");

        if(parts.Count == 4 && parts[3] == "0") parts.RemoveAt(3);

        return string.Join('.', parts) + pre;
    }

    private static void Split(string v, out long[] numbers, out string pre)
    {
        v = Normalize(v);
        int dash = v.IndexOf('-');
        pre = dash >= 0 ? v[(dash + 1)..] : "";
        numbers = (dash >= 0 ? v[..dash] : v).Split('.').Select(p => long.TryParse(p, out var n) ? n : 0).ToArray();
    }
}
