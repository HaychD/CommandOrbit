using System.Diagnostics;

namespace CommandOrbit.Sdk;

/// <summary>
/// What a feature can do with the launcher. Features run on a background STA thread, so blocking calls
/// like <see cref="Ask"/> are fine.
/// </summary>
public sealed class OrbitContext
{
    private readonly IOrbitHost _host;

    internal OrbitContext(IOrbitHost host, string query, string dataFolder, CancellationToken cancellation)
    {
        _host = host;
        Query = query;
        DataFolder = dataFolder;
        Cancellation = cancellation;
    }

    /// <summary>The text that was in the search bar when the feature was launched.</summary>
    public string Query { get; }

    /// <summary>The feature's own folder, for any files it wants to keep.</summary>
    public string DataFolder { get; }

    /// <summary>Cancelled when the user presses Esc while the feature runs.</summary>
    public CancellationToken Cancellation { get; }

    /// <summary>Asks for a line of text in the search bar. Returns null on Esc.</summary>
    public string? Ask(string prompt, string? defaultValue = null) => _host.Ask(prompt, defaultValue, Cancellation);

    /// <summary>Lets the user pick one of the options. Returns null on Esc.</summary>
    public string? Choose(string prompt, params string[] options) => _host.Choose(prompt, options, Cancellation);

    /// <summary>Shows text in the launcher's result panel.</summary>
    public void Show(string text, string? title = null) => _host.Show(text, title);

    /// <summary>Shows a short message in the launcher's status line, or as a Windows notification if the launcher is hidden.</summary>
    public void Notify(string message) => _host.Notify(message);

    /// <summary>Gets or sets the clipboard text.</summary>
    public string Clipboard
    {
        get => _host.GetClipboard();
        set => _host.SetClipboard(value);
    }

    /// <summary>
    /// Shows an image (PNG, JPEG, GIF, BMP, TIFF or ICO; WebP and HEIC with the Windows codecs) in the result
    /// panel. Returns false if the bytes aren't an image.
    /// </summary>
    public bool ShowImage(byte[] image, string? title = null) =>
        image is { Length: > 0 } && _host.ShowImage((byte[])image.Clone(), title);

    /// <summary>
    /// Copies an image to the clipboard, as PNG and as a bitmap. Returns false if the bytes aren't an image.
    /// </summary>
    public bool SetClipboardImage(byte[] image) =>
        image is { Length: > 0 } && _host.SetClipboardImage((byte[])image.Clone());

    /// <summary>Opens a URL, file, folder or program with the shell.</summary>
    public void Open(string target, string? arguments = null)
    {
        var psi = new ProcessStartInfo(target) { UseShellExecute = true };

        if(!string.IsNullOrEmpty(arguments)) psi.Arguments = arguments;

        Process.Start(psi)?.Dispose();
    }

    /// <summary>Throws <see cref="OperationCanceledException"/> if the user pressed Esc.</summary>
    public void ThrowIfCancelled() => Cancellation.ThrowIfCancellationRequested();
}
