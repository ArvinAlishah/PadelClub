using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PadelClub.Services;

public static class SvgSanitizer
{
    private static readonly HashSet<string> ForbiddenElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "foreignObject", "iframe", "object", "embed", "audio", "video", "canvas",
        "handler", "animate", "set", "discard", "image"
    };

    private static readonly Regex UnsafeCssUrl = new(
        @"url\s*\(\s*(?!['""]?#)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static byte[] Sanitize(string svgText, int maxBytes)
    {
        if (string.IsNullOrWhiteSpace(svgText) || svgText.Contains('\0'))
            throw new ArgumentException("فایل SVG معتبر نیست");

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            MaxCharactersInDocument = maxBytes
        };

        XDocument document;
        try
        {
            using var stringReader = new StringReader(svgText);
            using var reader = XmlReader.Create(stringReader, settings);
            document = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException)
        {
            throw new ArgumentException("فایل SVG معتبر نیست");
        }

        var root = document.Root;
        if (root is null || !root.Name.LocalName.Equals("svg", StringComparison.Ordinal))
            throw new ArgumentException("فایل SVG معتبر نیست");

        foreach (var element in document.Descendants().Prepend(root))
        {
            if (ForbiddenElements.Contains(element.Name.LocalName))
                throw new ArgumentException("فایل SVG حاوی محتوای ناایمن است");

            if (element.Name.LocalName.Equals("style", StringComparison.OrdinalIgnoreCase))
            {
                var css = element.Value;
                if (UnsafeCssUrl.IsMatch(css) ||
                    css.Contains("@import", StringComparison.OrdinalIgnoreCase) ||
                    css.Contains("expression(", StringComparison.OrdinalIgnoreCase) ||
                    css.Contains("javascript:", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("فایل SVG حاوی محتوای ناایمن است");
            }

            foreach (var attribute in element.Attributes())
            {
                var name = attribute.Name.LocalName;
                var value = attribute.Value.Trim();

                if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("فایل SVG حاوی محتوای ناایمن است");

                if (name.Equals("href", StringComparison.OrdinalIgnoreCase) &&
                    !value.StartsWith('#'))
                    throw new ArgumentException("فایل SVG حاوی ارجاع خارجی است");

                if (name.Equals("style", StringComparison.OrdinalIgnoreCase) &&
                    UnsafeCssUrl.IsMatch(value))
                    throw new ArgumentException("فایل SVG حاوی محتوای ناایمن است");

                if (ContainsUnsafeValue(value))
                    throw new ArgumentException("فایل SVG حاوی محتوای ناایمن است");
            }
        }

        var outputSettings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = false,
            OmitXmlDeclaration = true
        };

        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, outputSettings))
        {
            document.Save(writer);
        }

        if (stream.Length > maxBytes)
            throw new ArgumentException("حجم فایل آیکون بیش از حد مجاز است");

        return stream.ToArray();
    }

    private static bool ContainsUnsafeValue(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        if (value.Contains("javascript:", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("vbscript:", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("data:text/html", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("data:image/svg+xml", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("expression(", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("-moz-binding", StringComparison.OrdinalIgnoreCase))
            return true;

        return UnsafeCssUrl.IsMatch(value) &&
            !value.StartsWith("url(#", StringComparison.OrdinalIgnoreCase);
    }
}
