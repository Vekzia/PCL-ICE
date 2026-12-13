using PCL.Core.App.Localization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PCL.Xaml;

/// <summary>
///     AXAML 主页的受限校验器。AXAML 通过 Avalonia 运行时加载器实例化控件，
///     因此命名空间、类型与标记扩展必须比 WPF 兼容渲染器更严格。
/// </summary>
public static partial class AvaloniaXamlValidator
{
    private const int MaxLength = 2 * 1024 * 1024;

    private static readonly HashSet<string> ForbiddenElementNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "Window",
            "TopLevel",
            "Application",
            "WebView",
            "NativeWebView",
            "ObjectDataProvider",
            "XmlDataProvider",
            "XamlReader"
        };

    private static readonly HashSet<string> ForbiddenAttributes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "Click",
            "DoubleClick",
            "RightClick",
            "MouseDown",
            "MouseUp",
            "PointerPressed",
            "PointerReleased",
            "PointerMoved",
            "Tapped",
            "DoubleTapped",
            "KeyDown",
            "KeyUp",
            "TextInput",
            "Loaded",
            "Unloaded",
            "TextChanged",
            "SelectionChanged",
            "Checked",
            "Unchecked",
            "Command",
            "CommandParameter",
            "DataContext",
            "DataContextChanged"
        };

    public static XamlSecurityResult Validate(string? fragment)
    {
        var result = new XamlSecurityResult();
        if (string.IsNullOrWhiteSpace(fragment))
            return result;

        if (fragment.Length > MaxLength)
        {
            result.Fail(Lang.Text("Homepage.Validation.ContentTooLong", fragment.Length, MaxLength));
            return result;
        }

        if (fragment.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase)
            || fragment.Contains("<!ENTITY", StringComparison.OrdinalIgnoreCase))
        {
            result.Fail(Lang.Text("Homepage.Validation.DocumentType"));
            return result;
        }

        XDocument document;
        try
        {
            var wrapped = "<Root xmlns=\""
                + XamlSecurityValidator.AvaloniaNamespace
                + "\""
                + " xmlns:x=\""
                + XamlSecurityValidator.XamlNamespace
                + "\""
                + " xmlns:pclhome=\"using:PCL\">"
                + StripXmlDeclaration(fragment)
                + "</Root>";
            document = XDocument.Parse(wrapped, LoadOptions.PreserveWhitespace);
        }
        catch (Exception ex)
        {
            result.Fail(Lang.Text("Homepage.Validation.ParseFailed", "AXAML", ex.Message));
            return result;
        }

        if (document.Root is null)
        {
            result.Fail(Lang.Text("Homepage.Validation.EmptyContent"));
            return result;
        }

        result.ElementCount = document.Root.Elements().Count();
        foreach (var element in document.Root.DescendantsAndSelf())
            ValidateElement(element, result);

        return result;
    }

    private static void ValidateElement(XElement element, XamlSecurityResult result)
    {
        if (element.Name == XName.Get("Root", XamlSecurityValidator.AvaloniaNamespace))
            return;

        var localName = element.Name.LocalName;
        var namespaceName = element.Name.NamespaceName;

        if (localName.Contains('.'))
        {
            ValidateAttributes(element, result);
            return;
        }

        if (namespaceName == XamlSecurityValidator.XamlNamespace)
        {
            if (!localName.Equals("Array", StringComparison.Ordinal))
                result.Fail(Lang.Text("Homepage.Validation.XamlType", localName));
            return;
        }

        if (IsSystemString(namespaceName, localName))
        {
            ValidateAttributes(element, result);
            return;
        }

        if (ForbiddenElementNames.Contains(localName))
        {
            result.Fail(Lang.Text("Homepage.Validation.ElementType", localName));
            return;
        }

        if (!IsAllowedNamespace(namespaceName))
        {
            result.Fail(Lang.Text("Homepage.Validation.Namespace", namespaceName, localName));
            return;
        }

        if (localName.Equals("ResourceDictionary", StringComparison.OrdinalIgnoreCase)
            && element
                .Attributes()
                .Any(attribute =>
                    attribute.Name.LocalName.Equals("Source", StringComparison.OrdinalIgnoreCase)))
        {
            result.Fail(Lang.Text("Homepage.Validation.ExternalDictionary"));
            return;
        }

        ValidateAttributes(element, result);
    }

    private static void ValidateAttributes(XElement element, XamlSecurityResult result)
    {
        foreach (var attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration)
                continue;

            var attributeNamespace = attribute.Name.NamespaceName;
            var localName = attribute.Name.LocalName;

            if (attributeNamespace == XamlSecurityValidator.XamlNamespace)
            {
                if (localName is "Class" or "Static" or "DataType")
                    result.Fail(Lang.Text("Homepage.Validation.XamlAttribute", localName));
                continue;
            }

            if (attributeNamespace.Length > 0
                && attributeNamespace != XamlSecurityValidator.AvaloniaNamespace)
            {
                if (IsCustomEventAttribute(localName)
                    && attributeNamespace.StartsWith("using:PCL", StringComparison.Ordinal))
                    continue;

                result.Fail(Lang.Text("Homepage.Validation.AttributeNamespace", attribute.Name));
                continue;
            }

            if (ForbiddenAttributes.Contains(localName)
                || localName.StartsWith("On", StringComparison.Ordinal)
                || localName.EndsWith("Click", StringComparison.OrdinalIgnoreCase)
                || localName.EndsWith("Changed", StringComparison.OrdinalIgnoreCase))
                if (!IsCustomEventAttribute(localName))
                    result.Fail(Lang.Text("Homepage.Validation.EventAttribute", localName));

            if (localName is "Source"
                or "ImageSource"
                or "BaseUri"
                or "UriSource"
                or "FallbackSource"
                or "LoadingSource"
                or "Logo")
                ValidateSource(attribute.Value, localName, result);

            ValidateMarkupExtension(attribute.Value, localName, result);
        }
    }

    private static void ValidateMarkupExtension(
        string value,
        string attributeName,
        XamlSecurityResult result)
    {
        var trimmed = value.Trim();
        if (!trimmed.StartsWith('{'))
            return;

        var match = MarkupExtensionPattern().Match(trimmed);
        if (!match.Success)
        {
            result.Fail(Lang.Text("Homepage.Validation.MarkupAttribute", attributeName, value));
            return;
        }

        var extension = match.Groups[1].Value;
        if (extension is not ("DynamicResource" or "StaticResource" or "TemplateBinding"))
            result.Fail(Lang.Text("Homepage.Validation.MarkupExtension", extension));
    }

    private static void ValidateSource(
        string value,
        string attributeName,
        XamlSecurityResult result)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith("{DynamicResource", StringComparison.Ordinal)
            || trimmed.StartsWith("{StaticResource", StringComparison.Ordinal))
            return;

        if (XamlSecurityValidator.IsSafeSource(value))
            return;

        result.Fail(
            value.Contains("..", StringComparison.Ordinal)
                ? Lang.Text("Homepage.Validation.PathTraversal", attributeName, value)
                : Lang.Text("Homepage.Validation.ResourceAddress", attributeName, value));
    }

    private static bool IsAllowedNamespace(string namespaceName)
    {
        return namespaceName is "" or XamlSecurityValidator.AvaloniaNamespace
            || namespaceName.StartsWith("using:PCL", StringComparison.Ordinal)
            || namespaceName.StartsWith("using:Avalonia", StringComparison.Ordinal)
            || namespaceName.StartsWith("clr-namespace:PCL", StringComparison.Ordinal)
            || namespaceName.StartsWith("clr-namespace:Avalonia", StringComparison.Ordinal);
    }

    private static bool IsSystemString(string namespaceName, string localName)
    {
        return localName.Equals("String", StringComparison.OrdinalIgnoreCase)
            && (namespaceName.StartsWith("clr-namespace:System", StringComparison.Ordinal)
                || namespaceName.StartsWith("using:System", StringComparison.Ordinal));
    }

    private static bool IsCustomEventAttribute(string localName)
    {
        return localName is "EventType" or "EventData"
            || localName.EndsWith(".EventType", StringComparison.OrdinalIgnoreCase)
            || localName.EndsWith(".EventData", StringComparison.OrdinalIgnoreCase);
    }

    private static string StripXmlDeclaration(string xaml)
    {
        var trimmed = xaml.TrimStart();
        if (!trimmed.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
            return xaml;

        var end = trimmed.IndexOf("?>", StringComparison.Ordinal);
        return end < 0 ? xaml : trimmed[(end + 2)..];
    }

    [GeneratedRegex(@"^\{([A-Za-z_][\w.:]*)\s*([^{}]*)\}$", RegexOptions.Compiled)]
    private static partial Regex MarkupExtensionPattern();
}