namespace CommandOrbit.Sdk;

internal interface IOrbitHost
{
    string? Ask(string prompt, string? defaultValue, CancellationToken ct);
    string? Choose(string prompt, IReadOnlyList<string> options, CancellationToken ct);
    void Show(string text, string? title);
    void Notify(string message);
    string GetClipboard();
    void SetClipboard(string text);
    bool ShowImage(byte[] image, string? title);
    bool SetClipboardImage(byte[] image);
}
