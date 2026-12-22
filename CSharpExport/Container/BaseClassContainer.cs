using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CSharpExport.Container;

internal abstract class BaseClassContainer(
    INamedTypeSymbol type, ClassDeclarationSyntax declaration,
    CompilationUnitSyntax root, SemanticModel model, INamedTypeSymbol? noExport)
    : BaseContainer(type, declaration, root, model, noExport)
{
    public override string Usings
    {
        get
        {
            var namespaces = new HashSet<string>();
            foreach (var property in PropertySymbols())
            {
                AddTypeNamespaces(property.Property.Type, namespaces);
                AddAttributeNamespaces(property.Property, namespaces);
            }
            AddAttributeNamespaces(Type, namespaces);
            return string.Join("\n", Root.Usings
                .Where(u => u.Name != null && namespaces.Contains(u.Name.ToString()))
                .Select(u => u.ToFullString().Trim())
                .Concat(namespaces.Select(ns => "using " + ns + ";"))
                .Distinct());
        }
    }

    private static void AddAttributeNamespaces(ISymbol symbol, HashSet<string> namespaces)
    {
        foreach (var attribute in symbol.GetAttributes())
            if (IsExportedAttribute(attribute.AttributeClass) && attribute.AttributeClass != null)
                AddTypeNamespaces(attribute.AttributeClass, namespaces);
    }

    private static void AddTypeNamespaces(ITypeSymbol type, HashSet<string> namespaces)
    {
        if (type is IArrayTypeSymbol array)
        {
            AddTypeNamespaces(array.ElementType, namespaces);
            return;
        }
        if (type is not INamedTypeSymbol named) return;
        var ns = named.ContainingNamespace.ToDisplayString();
        if (!string.IsNullOrEmpty(ns) && ns != "<global namespace>" &&
            !ns.StartsWith("AventusSharp", StringComparison.Ordinal)) namespaces.Add(ns);
        foreach (var argument in named.TypeArguments) AddTypeNamespaces(argument, namespaces);
    }

    private static bool IsAventusType(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => IsAventusType(array.ElementType),
        INamedTypeSymbol named => named.ToDisplayString() != "AventusSharp.Routes.Request.HttpFile" &&
            named.ContainingNamespace.ToDisplayString().StartsWith("AventusSharp", StringComparison.Ordinal) ||
            named.TypeArguments.Any(IsAventusType),
        _ => false
    };
    private static bool ContainsHttpFile(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => ContainsHttpFile(array.ElementType),
        INamedTypeSymbol named => named.ToDisplayString() == "AventusSharp.Routes.Request.HttpFile" ||
            named.TypeArguments.Any(ContainsHttpFile),
        _ => false
    };

    private IEnumerable<(IPropertySymbol Property, INamedTypeSymbol Owner)> PropertySymbols()
    {
        var seen = new HashSet<string>();
        for (INamedTypeSymbol? current = Type; current != null; current = current.BaseType)
        {
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (property.IsStatic || property.IsIndexer || property.DeclaredAccessibility != Accessibility.Public ||
                    HasAttribute(property, NoExport) || !seen.Add(property.Name)) continue;
                yield return (property, current);
            }
        }
    }

    public override string Write()
    {
        var containers = new List<INamedTypeSymbol>();
        for (var current = Type.ContainingType; current != null; current = current.ContainingType)
        {
            if (current.TypeKind != TypeKind.Class)
                throw new NotSupportedException($"Classe englobante SSE non prise en charge : {current}");
            containers.Add(current);
        }
        var properties = PropertySymbols().Select(entry =>
        {
            var (property, owner) = entry;
            if (IsAventusType(property.Type))
                throw new NotSupportedException($"{Type}.{property.Name} utilise le type AventusSharp {property.Type}. Un contrat indépendant est nécessaire.");
            var p = property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as PropertyDeclarationSyntax;
            if (p?.AccessorList == null) return null;
            bool keepStringKeyInitializer = property.Name == "Id"
                && property.Type.SpecialType == SpecialType.System_String
                && owner.OriginalDefinition.MetadataName == "StorableString`1"
                && owner.ContainingNamespace.ToDisplayString() == "AventusSharp.Data"
                && p.Initializer?.Value.IsKind(SyntaxKind.StringLiteralExpression) == true;
            return p.WithInitializer(keepStringKeyInitializer ? p.Initializer : null).WithExpressionBody(null)
                .WithSemicolonToken(keepStringKeyInitializer ? SyntaxFactory.Token(SyntaxKind.SemicolonToken) : default)
                .WithType(UsesOwnerTypeParameter(p.Type, owner) || ContainsHttpFile(property.Type)
                    ? SyntaxFactory.ParseTypeName(RenderType(property.Type, owner)) : p.Type)
                .WithAccessorList(SyntaxFactory.AccessorList(SyntaxFactory.List(
                    (p.AccessorList?.Accessors ?? default).Select(a => a.WithBody(null).WithExpressionBody(null)
                        .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken))))))
                .WithAttributeLists(property.ContainingAssembly.Name.StartsWith("AventusSharp", StringComparison.Ordinal)
                    ? default : PublicAttributes(property, p.AttributeLists))
                .WithModifiers(SyntaxFactory.TokenList(p.Modifiers.Where(m =>
                    !m.IsKind(SyntaxKind.OverrideKeyword) && !m.IsKind(SyntaxKind.AbstractKeyword) &&
                    !m.IsKind(SyntaxKind.VirtualKeyword))));
        }).Where(p => p != null).Select(p => p!)
            .ToArray();
        var exportedClass = declaration.WithBaseList(null).WithConstraintClauses(default)
            .WithAttributeLists(PublicAttributes(Type, Declaration.AttributeLists))
            .WithMembers(SyntaxFactory.List<MemberDeclarationSyntax>(properties))
            .WithModifiers(SyntaxFactory.TokenList(Declaration.Modifiers
                .Where(m => !m.IsKind(SyntaxKind.PartialKeyword))
                .Concat([SyntaxFactory.Token(SyntaxKind.PartialKeyword)])));
        AddTxt("namespace " + Namespace);
        AddTxtOpen("{");
        foreach (var parent in containers.AsEnumerable().Reverse())
        {
            var parameters = parent.TypeParameters.Length == 0 ? "" :
                "<" + string.Join(", ", parent.TypeParameters.Select(p => p.Name)) + ">";
            AddTxt("public partial class " + parent.Name + parameters);
            AddTxtOpen("{");
        }
        foreach (var line in exportedClass.NormalizeWhitespace(indentation: "\t").ToFullString().Split('\n'))
            AddTxt(line.TrimEnd('\r'));
        foreach (var _ in containers) AddTxtClose("}");
        AddTxtClose("}");
        return fileWriter.GetContent();
    }

    private string RenderType(ITypeSymbol type, INamedTypeSymbol owner)
    {
        if (type.ToDisplayString() == "AventusSharp.Routes.Request.HttpFile")
            return "global::" + RuntimeNamespace + ".Http.HttpUpload";
        if (type is ITypeParameterSymbol parameter)
        {
            for (var i = 0; i < owner.TypeParameters.Length; i++)
                if (SymbolEqualityComparer.Default.Equals(owner.TypeParameters[i], parameter))
                    return RenderType(owner.TypeArguments[i], owner);
        }
        if (type is IArrayTypeSymbol array)
            return RenderType(array.ElementType, owner) + "[" + new string(',', array.Rank - 1) + "]";
        if (type is INamedTypeSymbol named && named.IsGenericType)
            return named.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                .Split('<')[0] + "<" +
                string.Join(", ", named.TypeArguments.Select(arg => RenderType(arg, owner))) + ">";
        return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    private static bool UsesOwnerTypeParameter(TypeSyntax type, INamedTypeSymbol owner) =>
        type.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
            .Any(name => owner.TypeParameters.Any(parameter => parameter.Name == name.Identifier.ValueText));
}
