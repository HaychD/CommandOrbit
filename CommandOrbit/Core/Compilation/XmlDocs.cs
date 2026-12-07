using Microsoft.CodeAnalysis;

namespace CommandOrbit.Core;

internal sealed class XmlDocs(string path) : DocumentationProvider
{
    private Dictionary<string, string>? _members;

    protected override string? GetDocumentationForSymbol(string documentationMemberID, System.Globalization.CultureInfo preferredCulture, CancellationToken cancellationToken = default)
    {
        if(_members is null)
        {
            var members = new Dictionary<string, string>(StringComparer.Ordinal);

            try
            {
                using var reader = System.Xml.XmlReader.Create(path, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore });

                while(!reader.EOF)
                {
                    if(reader is { NodeType: System.Xml.XmlNodeType.Element, Name: "member" } && reader.GetAttribute("name") is { } name)
                        members.TryAdd(name, reader.ReadOuterXml());
                    else
                        reader.Read();
                }
            }
            catch(Exception ex) when(ex is IOException or System.Xml.XmlException or UnauthorizedAccessException)
            {
                AppPaths.Log(ex, $"Reading docs {path}");
            }

            _members = members;
        }

        return _members.TryGetValue(documentationMemberID, out var xml) ? xml : null;
    }

    public override bool Equals(object? obj) => obj is XmlDocs other && string.Equals(other.Path, Path, StringComparison.OrdinalIgnoreCase);
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Path);
    private string Path => path;
}
