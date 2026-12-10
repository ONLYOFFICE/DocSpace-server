// Copyright (C) Ascensio System SIA, 2009-2026
// 
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
// 
// This program is distributed WITHOUT ANY WARRANTY, without even the implied
// warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. For
// details, see the GNU AGPL at: https://www.gnu.org/licenses/agpl-3.0.html
// 
// You can contact Ascensio System SIA by email at info@onlyoffice.com
// or by postal mail at 20A-6 Ernesta Birznieka-Upisha Street, Riga,
// LV-1050, Latvia, European Union.
// 
// The interactive user interfaces in modified versions of the Program
// are required to display Appropriate Legal Notices in accordance with
// Section 5 of the GNU AGPL version 3.
// 
// No trademark rights are granted under this License.
// 
// All non-code elements of the Product, including illustrations,
// icon sets, and technical writing content, are licensed under the
// Creative Commons Attribution-ShareAlike 4.0 International License:
// https://creativecommons.org/licenses/by-sa/4.0/legalcode
// 
// This license applies only to such non-code elements and does not
// modify or replace the licensing terms applicable to the Program's
// source code, which remains licensed under the GNU Affero General
// Public License v3.
// 
// SPDX-License-Identifier: AGPL-3.0-only

namespace ASC.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class ApiControllerXmlDocumentationAnalyzer : DiagnosticAnalyzer
{
    public const string ModelDiagnosticId = "API001";
    public const string ActionDiagnosticId = "API002";
    public const string SummaryDiagnosticId = "API003";
    public const string RemarksDiagnosticId = "API004";
    public const string ModelDtoSummaryDiagnosticId = "API005";
    public const string ModelDtoExampleDiagnosticId = "API006";
    public const string ModelDtoXmlNotFoundDiagnosticId = "API007";

    private static readonly LocalizableString _modelTitle = "API DTO model missing XML documentation";
    private static readonly LocalizableString _actionTitle = "API Action method missing XML documentation";
    private static readonly LocalizableString _summaryTitle = "API Action method missing summary";
    private static readonly LocalizableString _remarksTitle = "API Action method missing remarks";
    private static readonly LocalizableString _modelDtoSummaryTitle = "API DTO model's property missing summary";
    private static readonly LocalizableString _modelDtoExampleTitle = "API DTO model's property missing example";

    private static readonly LocalizableString _modelMessageFormat = "API DTO model '{0}' should have XML documentation";
    private static readonly LocalizableString _actionMessageFormat = "API Action method '{0}' should have XML documentation";
    private static readonly LocalizableString _summaryMessageFormat = "API Action method '{0}' should have summary";
    private static readonly LocalizableString _remarksMessageFormat = "API Action method '{0}' should have remarks";
    private static readonly LocalizableString _modelDtoSummaryMessageFormat = "API DTO model's '{0}' property '{1}' should have summary";
    private static readonly LocalizableString _modelDtoExampleMessageFormat = "API DTO model's '{0}' property '{1}' should have example";
    private static readonly LocalizableString _modelDtoXmlNotFoundTitle = "XML documentation file of a referenced assembly not found or not readable";
    private static readonly LocalizableString _modelDtoXmlNotFoundMessageFormat = "XML documentation file of assembly '{0}' was not found or could not be read (looked in: {1}), so none of its API DTO models were checked (first met: '{2}')";

    private static readonly LocalizableString _description = "API controllers and their methods should have XML documentation for Swagger/OpenAPI generation.";

    private const string Category = "Documentation";

    private static readonly DiagnosticDescriptor _modelRule = new(
        ModelDiagnosticId,
        _modelTitle,
        _modelMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: _description);

    private static readonly DiagnosticDescriptor _actionRule = new(
        ActionDiagnosticId,
        _actionTitle,
        _actionMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: _description);

    private static readonly DiagnosticDescriptor _summaryRule = new(
        SummaryDiagnosticId,
        _summaryTitle,
        _summaryMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: _description);

    private static readonly DiagnosticDescriptor _remarksRule = new(
        RemarksDiagnosticId,
        _remarksTitle,
        _remarksMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: _description);

    private static readonly DiagnosticDescriptor _modelDtoSummaryRule = new(
        ModelDtoSummaryDiagnosticId,
        _modelDtoSummaryTitle,
        _modelDtoSummaryMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: _description);

    private static readonly DiagnosticDescriptor _modelDtoExampleRule = new(
        ModelDtoExampleDiagnosticId,
        _modelDtoExampleTitle,
        _modelDtoExampleMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: _description);

    private static readonly DiagnosticDescriptor _modelDtoXmlNotFoundRule = new(
        ModelDtoXmlNotFoundDiagnosticId,
        _modelDtoXmlNotFoundTitle,
        _modelDtoXmlNotFoundMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: _description);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [_modelRule, _actionRule, _remarksRule, _summaryRule, _modelDtoSummaryRule, _modelDtoExampleRule, _modelDtoXmlNotFoundRule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(compilationContext =>
        {
            // Everything the analysis remembers lives for one compilation only. The compiler server and the IDE keep
            // the analyzer loaded across builds, and the XML files of the referenced projects are rewritten by every
            // build, so a static cache kept a missing or an outdated file for the life of the process.
            var state = new CompilationState();
            compilationContext.RegisterSyntaxNodeAction(ctx => AnalyzeMethod(ctx, state), SyntaxKind.MethodDeclaration);
        });
    }

    private sealed class CompilationState
    {
        public ConcurrentDictionary<string, bool> ReportedTypes { get; } = new();
        public ConcurrentDictionary<string, bool> CheckedMetadataTypes { get; } = new();
        public ConcurrentDictionary<string, XDocument?> XmlDocs { get; } = new();
        public ConcurrentDictionary<string, bool> AssembliesWithoutXml { get; } = new();
    }

    private static void AnalyzeMethod(SyntaxNodeAnalysisContext context, CompilationState state)
    {
        var methodDeclaration = (MethodDeclarationSyntax)context.Node;

        if (!IsApiActionMethod(context, methodDeclaration))
        {
            return;
        }

        if (!HasXmlDocumentation(methodDeclaration))
        {
            var diagnostic = Diagnostic.Create(
                _actionRule,
                methodDeclaration.Identifier.GetLocation(),
                methodDeclaration.Identifier.Text);

            context.ReportDiagnostic(diagnostic);
            return;
        }

        CheckDocumentation(context, methodDeclaration, state);
    }

    private static bool IsApiActionMethod(SyntaxNodeAnalysisContext context, MethodDeclarationSyntax methodDeclaration)
    {
        if (!methodDeclaration.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword)))
        {
            return false;
        }

        var methodSymbol = context.SemanticModel.GetDeclaredSymbol(methodDeclaration);
        if (methodSymbol == null)
        {
            return false;
        }

        var containingClass = methodDeclaration.FirstAncestorOrSelf<ClassDeclarationSyntax>();
        if (containingClass == null || !IsApiController(context, containingClass))
        {
            return false;
        }

        var httpAttributes = new[] { "HttpGetAttribute", "HttpPostAttribute", "HttpPutAttribute", "HttpDeleteAttribute", "HttpPatchAttribute", "HttpHeadAttribute", "HttpOptionsAttribute" };
        return methodSymbol.GetAttributes()
            .Any(attr => httpAttributes.Contains(attr.AttributeClass?.Name));
    }

    private static bool IsApiController(SyntaxNodeAnalysisContext context, ClassDeclarationSyntax classDeclaration)
    {
        var semanticModel = context.SemanticModel;
        var classSymbol = semanticModel.GetDeclaredSymbol(classDeclaration);

        if (classSymbol == null)
        {
            return false;
        }

        var attributes = classSymbol.GetAttributes();

        var apiExplorerSettings = attributes
            .FirstOrDefault(attr => attr.AttributeClass?.Name == "ApiExplorerSettingsAttribute");

        var ignoreApiArg = apiExplorerSettings?.NamedArguments
            .FirstOrDefault(arg => arg.Key == "IgnoreApi");

        if (ignoreApiArg?.Value.Value is true)
        {
            return false;
        }

        var hasApiControllerAttribute = attributes
            .Any(attr => attr.AttributeClass?.Name == "ApiControllerAttribute");

        if (hasApiControllerAttribute)
        {
            return true;
        }

        var baseType = classSymbol.BaseType;
        while (baseType != null)
        {
            if (baseType.Name is "ControllerBase" or "Controller")
            {
                return true;
            }

            baseType = baseType.BaseType;
        }

        return false;
    }

    private static bool HasXmlDocumentation(SyntaxNode node)
    {
        var trivia = node.GetLeadingTrivia();

        return trivia.Any(t => t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) ||
                               t.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia));
    }

    private static bool IsSystemNamespace(ITypeSymbol typeSymbol)
    {
        var ns = typeSymbol.ContainingNamespace;
        while (ns is { IsGlobalNamespace: false })
        {
            if (ns.Name.StartsWith("System") || ns.Name.StartsWith("Microsoft"))
            {
                return true;
            }
            ns = ns.ContainingNamespace;
        }
        return false;
    }

    /// <summary>
    /// Determines whether a property of the given type should have an <c>&lt;example&gt;</c> XML tag.
    /// Examples are required for leaf types (primitives, strings, dates, GUIDs, enums) and generic system
    /// collections (List, Dictionary, etc.), but NOT for properties whose type is a custom complex object —
    /// Swagger generates the example for those from the inner properties recursively.
    /// </summary>
    private static bool RequiresExample(ITypeSymbol? typeSymbol)
    {
        if (typeSymbol is null)
        {
            return false;
        }

        // Unwrap Nullable<T>
        if (typeSymbol is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            typeSymbol = nullable.TypeArguments[0];
        }

        // System / Microsoft types (int, string, bool, DateTime, Guid, List<>, Dictionary<>, ...) — leaf
        if (IsSystemNamespace(typeSymbol))
        {
            return true;
        }

        // Enums — leaf
        if (typeSymbol.TypeKind == TypeKind.Enum)
        {
            return true;
        }

        // Custom complex object — Swagger composes the example from the inner properties
        return false;
    }

    private static void CheckDocumentation(SyntaxNodeAnalysisContext context, MethodDeclarationSyntax methodDeclaration, CompilationState state)
    {
        var xmlTrivia = methodDeclaration.GetLeadingTrivia()
            .FirstOrDefault(t => t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) ||
                                 t.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia));

        if (xmlTrivia == default)
        {
            return;
        }

        if (xmlTrivia.GetStructure() is not DocumentationCommentTriviaSyntax xmlStructure)
        {
            return;
        }

        var xmlElementSyntaxes = xmlStructure.Content.OfType<XmlElementSyntax>().ToList();

        var remarkExists = xmlElementSyntaxes
            .Any(e => e.StartTag.Name.ToString() == "remarks");

        if (!remarkExists)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                _remarksRule,
                methodDeclaration.Identifier.GetLocation(),
                methodDeclaration.Identifier.Text));
        }

        var summaryExists = xmlElementSyntaxes
            .Any(e => e.StartTag.Name.ToString() == "summary");

        if (!summaryExists)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                _summaryRule,
                methodDeclaration.Identifier.GetLocation(),
                methodDeclaration.Identifier.Text));
        }
        var returnTypeToCheck = methodDeclaration.ReturnType;

        if (context.SemanticModel.GetTypeInfo(returnTypeToCheck).Type is { } returnTypeSymbol)
        {
            if (returnTypeSymbol is INamedTypeSymbol { IsGenericType: true } namedTypeSymbol && IsSystemNamespace(namedTypeSymbol))
            {
                var typeArgument = namedTypeSymbol.TypeArguments.FirstOrDefault();
                if (typeArgument != null && !IsSystemNamespace(typeArgument))
                {
                    ReportMissingXmlDocumentation(context, methodDeclaration, typeArgument, state);
                }
            }
            else if (!IsSystemNamespace(returnTypeSymbol))
            {
                ReportMissingXmlDocumentation(context, methodDeclaration, returnTypeSymbol, state);
            }
        }

        foreach (var parameter in methodDeclaration.ParameterList.Parameters)
        {
            var parameterType = parameter.Type;

            if (parameterType == null || context.SemanticModel.GetSymbolInfo(parameterType).Symbol is not ITypeSymbol typeSymbol)
            {
                continue;
            }

            // A service the action takes from the container is not part of the request: its type is no API model.
            if (context.SemanticModel.GetDeclaredSymbol(parameter) is { } parameterSymbol &&
                parameterSymbol.GetAttributes().Any(attr => attr.AttributeClass?.Name is "FromServicesAttribute" or "FromKeyedServicesAttribute"))
            {
                continue;
            }

            // A nullable struct model (ItemDto?) is checked as the model itself.
            if (typeSymbol is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            {
                typeSymbol = nullable.TypeArguments[0];
            }

            // A System/Microsoft type (string, CancellationToken, IFormFile) is no API model either, as for the return
            // type. Unlike the return type, another generic one (List<ItemDto>) is not unwrapped to its type argument here.
            if (IsSystemNamespace(typeSymbol))
            {
                continue;
            }

            ReportMissingXmlDocumentation(context, methodDeclaration, typeSymbol, state);
        }
    }

    private static void ReportMissingXmlDocumentation(SyntaxNodeAnalysisContext context, MethodDeclarationSyntax methodDeclaration, ITypeSymbol returnTypeSymbol, CompilationState state)
    {
        var typeKey = returnTypeSymbol.ToDisplayString();

        // Skip if already reported
        if (!state.ReportedTypes.TryAdd(typeKey, true))
        {
            return;
        }

        if (returnTypeSymbol.DeclaringSyntaxReferences.Length > 0)
        {
            CheckPropertiesFromSyntax(context, returnTypeSymbol);
        }
        else
        {
            if (!IsList(returnTypeSymbol))
            {
                CheckPropertiesFromMetadata(context, methodDeclaration, returnTypeSymbol, state);
            }
        }
    }

    private static void CheckPropertiesFromSyntax(SyntaxNodeAnalysisContext context, ITypeSymbol typeSymbol)
    {
        foreach (var member in typeSymbol.GetMembers())
        {
            if (member is not IPropertySymbol propertySymbol ||
                propertySymbol.IsStatic ||
                propertySymbol.IsImplicitlyDeclared ||
                propertySymbol.DeclaredAccessibility != Accessibility.Public)
            {
                continue;
            }

            if (propertySymbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not PropertyDeclarationSyntax prop)
            {
                continue;
            }

            if (!HasXmlDocumentation(prop))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    _modelDtoSummaryRule,
                    prop.Identifier.GetLocation(),
                    typeSymbol.Name,
                    propertySymbol.Name));
            }

            var xmlTrivia = prop.GetLeadingTrivia()
                .FirstOrDefault(t => t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) ||
                                     t.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia));

            if (xmlTrivia == default || xmlTrivia.GetStructure() is not DocumentationCommentTriviaSyntax xmlStructure)
            {
                continue;
            }

            var xmlElementSyntaxes = xmlStructure.Content.OfType<XmlElementSyntax>().ToList();

            var summaryExists = xmlElementSyntaxes.Any(e => e.StartTag.Name.ToString() == "summary");
            if (!summaryExists)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    _modelDtoSummaryRule,
                    prop.Identifier.GetLocation(),
                    typeSymbol.Name,
                    propertySymbol.Name));
            }

            if (!RequiresExample(propertySymbol.OriginalDefinition.Type))
            {
                continue;
            }

            var exampleExists = xmlElementSyntaxes.Any(e => e.StartTag.Name.ToString() == "example");
            if (!exampleExists)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    _modelDtoExampleRule,
                    prop.Identifier.GetLocation(),
                    typeSymbol.Name,
                    propertySymbol.Name));
            }
        }
    }

    private static void CheckPropertiesFromMetadata(SyntaxNodeAnalysisContext context, MethodDeclarationSyntax methodDeclaration, ITypeSymbol typeSymbol, CompilationState state)
    {
        if (!IsSystemNamespace(typeSymbol))
        {
            state.CheckedMetadataTypes.TryAdd(typeSymbol.ToDisplayString(), true);
        }

        var members = typeSymbol.GetMembers();
        foreach (var member in members)
        {
            if (member is not IPropertySymbol propertySymbol ||
                propertySymbol.IsStatic ||
                propertySymbol.GetAttributes().Any(attr => attr.AttributeClass?.Name is "JsonIgnoreAttribute") ||
                propertySymbol.IsImplicitlyDeclared ||
                propertySymbol.DeclaredAccessibility != Accessibility.Public)
            {
                continue;
            }

            CheckPropertyXmlDocFromMetadata(context, methodDeclaration, typeSymbol, propertySymbol, state);

            if (propertySymbol.Type is INamedTypeSymbol { IsGenericType: true } namedTypeSymbol && IsSystemNamespace(namedTypeSymbol))
            {
                var typeArgument = namedTypeSymbol.TypeArguments.FirstOrDefault();
                if (typeArgument != null && !IsSystemNamespace(typeArgument) && state.CheckedMetadataTypes.TryAdd(typeArgument.ToDisplayString(), true))
                {
                    CheckPropertiesFromMetadata(context, methodDeclaration, typeArgument, state);
                }
                continue;
            }

            if (propertySymbol.GetAttributes().Any(attr => attr.AttributeClass?.Name is "FromBodyAttribute") ||
                !IsSystemNamespace(propertySymbol.Type))
            {
                if (!IsList(propertySymbol.Type) && state.CheckedMetadataTypes.TryAdd(propertySymbol.Type.ToDisplayString(), true))
                {
                    CheckPropertiesFromMetadata(context, methodDeclaration, propertySymbol.Type, state);
                }
            }
        }
    }

    private static void CheckPropertyXmlDocFromMetadata(SyntaxNodeAnalysisContext context, MethodDeclarationSyntax methodDeclaration, ITypeSymbol typeSymbol, IPropertySymbol propertySymbol, CompilationState state)
    {
        var xmlDoc = propertySymbol.GetDocumentationCommentXml();

        if (string.IsNullOrWhiteSpace(xmlDoc))
        {
            var lookup = TryLoadXmlDocFromAssemblyFile(context, propertySymbol, state, out xmlDoc);

            if (lookup == XmlLookup.FileNotFound)
            {
                // Without the file nothing can be said about the property; say that instead of passing it silently,
                // once per assembly and compilation.
                var assemblyName = propertySymbol.ContainingAssembly?.Name ?? "?";
                if (state.AssembliesWithoutXml.TryAdd(assemblyName, true))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        _modelDtoXmlNotFoundRule,
                        methodDeclaration.Identifier.GetLocation(),
                        assemblyName,
                        string.Join(", ", EnumerateXmlPathCandidates(GetAssemblyPath(context, propertySymbol))),
                        typeSymbol.Name));
                }

                return;
            }

            if (lookup == XmlLookup.MemberNotFound)
            {
                // The file is there and has no entry for the property: the property has no doc comment at all.
                context.ReportDiagnostic(Diagnostic.Create(
                    _modelDtoSummaryRule,
                    methodDeclaration.Identifier.GetLocation(),
                    typeSymbol.Name,
                    propertySymbol.Name));

                return;
            }
        }

        if (xmlDoc is null || string.IsNullOrWhiteSpace(xmlDoc))
        {
            return;
        }

        if (!xmlDoc.Contains("<summary>"))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                _modelDtoSummaryRule,
                methodDeclaration.Identifier.GetLocation(),
                typeSymbol.Name,
                propertySymbol.Name));
        }

        // The example is written where the property is declared, so a property typed by a type parameter of a generic
        // model (ItemKeyValuePair<TKey, TValue>.Key) needs none, whatever type argument the action closes it with.
        if (RequiresExample(propertySymbol.OriginalDefinition.Type) && !xmlDoc.Contains("<example>"))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                _modelDtoExampleRule,
                methodDeclaration.Identifier.GetLocation(),
                typeSymbol.Name,
                propertySymbol.Name));
        }
    }

    private enum XmlLookup
    {
        Found,
        MemberNotFound,
        FileNotFound
    }

    private static string GetAssemblyPath(SyntaxNodeAnalysisContext context, IPropertySymbol propertySymbol)
    {
        return context.Compilation.GetMetadataReference(propertySymbol.ContainingAssembly) is PortableExecutableReference { FilePath: { Length: > 0 } path }
            ? path
            : "";
    }

    private static XmlLookup TryLoadXmlDocFromAssemblyFile(SyntaxNodeAnalysisContext context, IPropertySymbol propertySymbol, CompilationState state, out string? xmlDoc)
    {
        xmlDoc = null;

        var assemblyPath = GetAssemblyPath(context, propertySymbol);
        var fileFound = false;

        foreach (var xmlPath in EnumerateXmlPathCandidates(assemblyPath))
        {
            var doc = state.XmlDocs.GetOrAdd(xmlPath, LoadXmlDoc);

            if (doc is null)
            {
                continue;
            }

            fileFound = true;

            // The XML file names the member of the generic definition (ItemKeyValuePair`2.Key), not of the type the
            // action closes it with (ItemKeyValuePair{System.Boolean,System.String}.Key).
            var docId = propertySymbol.OriginalDefinition.GetDocumentationCommentId();
            if (docId is null)
            {
                return XmlLookup.MemberNotFound;
            }

            var member = doc.Descendants("member").FirstOrDefault(e =>
            {
                return e.Attribute("name")?.Value == docId;
            });

            if (member is not null)
            {
                xmlDoc = member.ToString();
                return XmlLookup.Found;
            }
        }

        return fileFound ? XmlLookup.MemberNotFound : XmlLookup.FileNotFound;
    }

    private static XDocument? LoadXmlDoc(string path)
    {
        try
        {
            return XDocument.Load(path);
        }
        catch (Exception)
        {
            // A candidate path that does not exist or cannot be read is not the documentation file; the caller tries
            // the next candidate and reports API007 when none of them is readable.
            return null;
        }
    }

    /// <summary>
    /// The places where the XML documentation of a referenced assembly can be. Next to the DLL itself (a package, a
    /// project built without a reference assembly), and, for a reference assembly in <c>obj/.../ref/</c> or
    /// <c>obj/.../refint/</c>, in the folder above it, where the compiler writes the XML of the project.
    /// </summary>
    private static IEnumerable<string> EnumerateXmlPathCandidates(string assemblyPath)
    {
        if (string.IsNullOrEmpty(assemblyPath))
        {
            yield break;
        }

        var primary = Path.ChangeExtension(assemblyPath, ".xml");
        yield return primary;

        var dir = Path.GetDirectoryName(assemblyPath);
        var name = Path.GetFileNameWithoutExtension(assemblyPath);
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(name))
        {
            yield break;
        }

        var folder = Path.GetFileName(dir);
        if (!string.Equals(folder, "ref", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(folder, "refint", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        var implDir = Path.GetDirectoryName(dir);
        if (string.IsNullOrEmpty(implDir))
        {
            yield break;
        }

        var candidate = Path.Combine(implDir, name + ".xml");
        if (candidate != primary)
        {
            yield return candidate;
        }
    }

    private static bool IsList(ITypeSymbol typeSymbol)
    {
        if (typeSymbol is not INamedTypeSymbol namedType)
        {
            return false;
        }

        return namedType.IsGenericType
               && namedType.ConstructedFrom.ToString() == "System.Collections.Generic.List<T>";
    }
}
