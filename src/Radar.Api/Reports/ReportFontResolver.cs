using System.Reflection;
using PdfSharp.Fonts;

namespace Radar.Api.Reports;

/// <summary>Gives PDFsharp the Liberation Sans faces embedded in the assembly (SIL OFL, metric-compatible with Arial), so the PDF renders the same on Windows and Linux without _installed fonts.</summary>
public sealed class ReportFontResolver : IFontResolver
{
    public const string Family = "Liberation Sans";

    private static readonly Lock Gate = new();
    private static bool _installed;

    /// <summary>Registers the resolver once per process.</summary>
    public static void Install()
    {
        lock (Gate)
        {
            if (!_installed)
            {
                GlobalFontSettings.FontResolver = new ReportFontResolver();
                _installed = true;
            }
        }
    }

    /// <inheritdoc />
    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
        new(isBold ? "LiberationSans-Bold" : isItalic ? "LiberationSans-Italic" : "LiberationSans-Regular");

    /// <inheritdoc />
    public byte[]? GetFont(string faceName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().Single(name => name.EndsWith($"{faceName}.ttf", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
