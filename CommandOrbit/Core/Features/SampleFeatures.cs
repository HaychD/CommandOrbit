namespace CommandOrbit.Core;

public static class SampleFeatures
{
    public const string NewFeatureTemplate = """
        // A CommandOrbit feature. Run() is called every time you launch it.
        //
        //   ctx.Ask("prompt", "default")        -> string? (null if Esc)
        //   ctx.Choose("prompt", "A", "B")      -> string? (null if Esc)
        //   ctx.Clipboard                       get / set clipboard text
        //   ctx.Show(text, "title")             result panel in the launcher
        //   ctx.ShowImage(bytes, "title")       image in the result panel (copyable)
        //   ctx.SetClipboardImage(bytes)        copy an image (png, jpg, gif, bmp...)
        //   ctx.Notify("message")               short status message
        //   ctx.Open("https://... or a path")   open url / file / folder / program
        //   ctx.Query                           what was typed in the search bar
        //   ctx.DataFolder                      this feature's folder (save files here)
        //   ctx.Cancellation                    signalled when you press Esc
        //
        // System, System.IO, System.Linq, System.Text, System.Collections.Generic,
        // System.Threading.Tasks and CommandOrbit.Sdk are imported automatically.
        //
        // Written in C# 14 on .NET 10: the same language version and runtime that
        // CommandOrbit itself is built with, so any C# 14 feature works here.
        // (Unsafe code is not allowed.)

        public class Feature : IOrbitFeature
        {
            public void Run(OrbitContext ctx)
            {
                string? name = ctx.Ask("What's your name?");
                if(name is null) return;

                ctx.Show($"Hello, {name}! Greetings from orbit.", "New feature");
            }
        }
        """;

    public static readonly (string Name, string Description, string[] Keywords, string Code)[] All =
    [
        ("Base64", "Encode or decode Base64 (decodes images too)", ["encode", "decode", "b64", "url", "image"], """
            public class Feature : IOrbitFeature
            {
                public void Run(OrbitContext ctx)
                {
                    string? mode = ctx.Choose("Base64", "Encode", "Decode", "Encode (URL-safe)");
                    if(mode is null) return;

                    bool encode = mode.StartsWith("Encode");
                    string? input = ctx.Ask(encode ? "Text to encode" : "Base64 to decode", ctx.Clipboard);
                    if(string.IsNullOrEmpty(input)) return;

                    if(encode)
                    {
                        string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(input));
                        if(mode != "Encode")   // URL-safe: - and _ instead of + and /, no = padding
                            encoded = encoded.TrimEnd('=').Replace('+', '-').Replace('/', '_');
                        Done(ctx, encoded, mode == "Encode" ? "Base64 encoded" : "Base64 encoded (URL-safe)");
                        return;
                    }

                    byte[]? bytes = Decode(input);
                    if(bytes is null)
                    {
                        ctx.Notify("That isn't valid Base64.");
                        return;
                    }

                    // An image (png, jpg, gif, bmp, ico...): show it and copy it as a picture.
                    if(ctx.SetClipboardImage(bytes))
                    {
                        ctx.ShowImage(bytes, "Base64 image · copied to clipboard");
                        return;
                    }

                    // Strict UTF-8, so other binary data shows as hex instead of garbled text.
                    try
                    {
                        Done(ctx, new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes), "Base64 decoded");
                    }
                    catch(DecoderFallbackException)
                    {
                        Done(ctx, Convert.ToHexString(bytes).ToLowerInvariant(), $"Base64 decoded · not text, {bytes.Length} bytes as hex");
                    }
                }

                /// <summary>
                /// Lenient decoding: missing or extra = padding, URL-safe characters (- and _),
                /// line breaks and spaces, and a "data:...;base64," prefix are all accepted.
                /// </summary>
                static byte[]? Decode(string text)
                {
                    int start = text.IndexOf(";base64,", StringComparison.OrdinalIgnoreCase);
                    if(start >= 0) text = text[(start + 8)..];

                    var sb = new StringBuilder(text.Length + 3);
                    foreach(char c in text)
                    {
                        if(char.IsWhiteSpace(c) || c == '=') continue;   // padding is re-added below
                        sb.Append(c switch { '-' => '+', '_' => '/', _ => c });
                    }

                    if(sb.Length % 4 == 1) return null;   // one leftover character can never be valid
                    while(sb.Length % 4 != 0) sb.Append('=');

                    var bytes = new byte[sb.Length / 4 * 3];
                    return Convert.TryFromBase64String(sb.ToString(), bytes, out int written) ? bytes[..written] : null;
                }

                static void Done(OrbitContext ctx, string result, string title)
                {
                    ctx.Clipboard = result;
                    ctx.Show(result, $"{title} · copied to clipboard");
                }
            }
            """),

        ("New GUID", "Generate a GUID and copy it", ["uuid", "id", "guid"], """
            public class Feature : IOrbitFeature
            {
                public void Run(OrbitContext ctx)
                {
                    string id = Guid.NewGuid().ToString();
                    ctx.Clipboard = id;
                    ctx.Show(id, "GUID · copied to clipboard");
                }
            }
            """),

        ("SHA-256 Hash", "Hash text with SHA-256", ["hash", "checksum", "sha"], """
            using System.Security.Cryptography;

            public class Feature : IOrbitFeature
            {
                public void Run(OrbitContext ctx)
                {
                    string? text = ctx.Ask("Text to hash");
                    if(text is null) return;

                    byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
                    string hex = Convert.ToHexString(hash).ToLowerInvariant();

                    ctx.Clipboard = hex;
                    ctx.Show(hex, "SHA-256 · copied to clipboard");
                }
            }
            """),

        ("Unix Time", "Convert between dates and Unix timestamps", ["epoch", "timestamp", "date"], """
            public class Feature : IOrbitFeature
            {
                public void Run(OrbitContext ctx)
                {
                    string? mode = ctx.Choose("Unix time", "Now → timestamp", "Timestamp → date");
                    if(mode is null) return;

                    if(mode.StartsWith("Now"))
                    {
                        string now = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
                        ctx.Clipboard = now;
                        ctx.Show(now, "Unix timestamp · copied to clipboard");
                        return;
                    }

                    string? input = ctx.Ask("Unix timestamp (seconds or milliseconds)");
                    if(!long.TryParse(input?.Trim(), out long value))
                    {
                        ctx.Notify("That isn't a number.");
                        return;
                    }

                    var date = value > 99_999_999_999
                        ? DateTimeOffset.FromUnixTimeMilliseconds(value)
                        : DateTimeOffset.FromUnixTimeSeconds(value);

                    ctx.Show($"UTC:   {date.UtcDateTime:yyyy-MM-dd HH:mm:ss}\nLocal: {date.LocalDateTime:yyyy-MM-dd HH:mm:ss}", "Timestamp → date");
                }
            }
            """),

        ("Open Features Folder", "Browse where your feature scripts live", ["folder", "scripts", "explorer"], """
            public class Feature : IOrbitFeature
            {
                public void Run(OrbitContext ctx)
                {
                    // DataFolder is Features/<this feature>; its parent holds every feature.
                    ctx.Open(Path.GetDirectoryName(ctx.DataFolder)!);
                }
            }
            """),
    ];
}
