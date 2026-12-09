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

namespace ASC.Analyzers.Tests;

/// <summary>
/// <see cref="ApiControllerXmlDocumentationAnalyzer"/> on a DTO that comes from another project: the analyzer reads
/// its texts from the project's XML documentation file, which lies next to the DLL in <c>bin</c>, and one folder above
/// it when the reference is a reference assembly in <c>obj/.../ref</c> or <c>obj/.../refint</c>.
/// </summary>
public sealed class ReferencedDtoDocumentationTests : IDisposable
{
    // Written out rather than taken from the analyzer, so the tests also build against the analyzer before API007.
    private const string XmlNotFoundId = "API007";

    private const string DocumentedNameOnly = """
        namespace {0};

        public class ItemDto
        {{
            /// <summary>The value.</summary>
            public int Value {{ get; set; }}

            /// <summary>The name.</summary>
            /// <example>name</example>
            public string Name {{ get; set; }} = "";
        }}
        """;

    private const string DocumentedValueOnly = """
        namespace {0};

        public class ItemDto
        {{
            /// <summary>The value.</summary>
            /// <example>1</example>
            public int Value {{ get; set; }}

            /// <summary>The name.</summary>
            public string Name {{ get; set; }} = "";
        }}
        """;

    private const string DocumentedBoth = """
        namespace {0};

        public class ItemDto
        {{
            /// <summary>The value.</summary>
            /// <example>1</example>
            public int Value {{ get; set; }}

            /// <summary>The name.</summary>
            /// <example>name</example>
            public string Name {{ get; set; }} = "";
        }}
        """;

    private const string ValueUndocumented = """
        namespace {0};

        public class ItemDto
        {{
            public int Value {{ get; set; }}

            /// <summary>The name.</summary>
            /// <example>name</example>
            public string Name {{ get; set; }} = "";
        }}
        """;

    private const string Nested = """
        namespace {0};

        public class ItemDto
        {{
            /// <summary>The child.</summary>
            public ChildDto Child {{ get; set; }} = new();
        }}

        public class ChildDto
        {{
            /// <summary>The value.</summary>
            public int Value {{ get; set; }}
        }}
        """;

    private const string GenericPair = """
        namespace {0};

        public class Pair<TKey, TValue>
        {{
            /// <summary>The key.</summary>
            public TKey Key {{ get; init; }} = default!;

            /// <summary>The value.</summary>
            public TValue Value {{ get; init; }} = default!;
        }}
        """;

    private const string GenericPairValueUndocumented = """
        namespace {0};

        public class Pair<TKey, TValue>
        {{
            /// <summary>The key.</summary>
            public TKey Key {{ get; init; }} = default!;

            public TValue Value {{ get; init; }} = default!;
        }}
        """;

    private const string DocumentedDtoAndUndocumentedService = """
        namespace {0};

        public class ItemDto
        {{
            /// <summary>The value.</summary>
            /// <example>1</example>
            public int Value {{ get; set; }}
        }}

        public class QuotaService
        {{
            public string Pattern {{ get; set; }} = "";
        }}
        """;

    private const string StructNameOnly = """
        namespace {0};

        public struct ItemDto
        {{
            /// <summary>The value.</summary>
            public int Value {{ get; set; }}
        }}
        """;

    private const string HostSource = """
        namespace Fake.Mvc
        {{
            public class ControllerBase {{ }}

            public sealed class HttpGetAttribute : System.Attribute {{ }}

            public sealed class FromServicesAttribute : System.Attribute {{ }}

            public sealed class FromKeyedServicesAttribute : System.Attribute {{ }}
        }}

        namespace Host
        {{
            public class ItemController : Fake.Mvc.ControllerBase
            {{
                /// <summary>Gets the item.</summary>
                /// <remarks>Returns the item.</remarks>
                [Fake.Mvc.HttpGet]
                {1}
            }}
        }}
        """;

    private static readonly MetadataReference[] _platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Where(path => Path.GetFileName(path) is "System.Runtime.dll" or "System.Private.CoreLib.dll" or "netstandard.dll")
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToArray();

    private static readonly Regex _propertyMessage = new("'([^']+)' property '([^']+)'", RegexOptions.Compiled);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "asc-analyzers-tests", Guid.NewGuid().ToString("N"));

    // A namespace per test: nothing the analyzer might remember about a type of one test can reach another. The tests
    // of what is remembered between compilations use the bin layout, so they fail on the memory alone, not on the
    // search for the XML of a reference assembly.
    private readonly string _namespace = "Lib" + Guid.NewGuid().ToString("N");

    [Theory]
    [InlineData("ref")]
    [InlineData("refint")]
    public async Task ReferenceAssembly_XmlInTheFolderAbove_PropertyWithoutExampleIsReported(string folder)
    {
        var intermediate = Path.Combine(_root, "obj", "Debug", "net10.0");
        var dll = EmitLibrary(DocumentedNameOnly, Path.Combine(intermediate, folder), intermediate, metadataOnly: true);

        var diagnostics = await AnalyzeAsync(dll);

        diagnostics.Select(Describe).Should().BeEquivalentTo(["API006 ItemDto.Value"]);
    }

    [Fact]
    public async Task ImplementationAssembly_XmlNextToIt_PropertyWithoutExampleIsReported()
    {
        var bin = Path.Combine(_root, "bin", "Debug", "net10.0");
        var dll = EmitLibrary(DocumentedNameOnly, bin, bin, metadataOnly: false);

        var diagnostics = await AnalyzeAsync(dll);

        diagnostics.Select(Describe).Should().BeEquivalentTo(["API006 ItemDto.Value"]);
    }

    [Fact]
    public async Task XmlFound_PropertyWithoutAnyDocComment_MissingSummaryIsReported()
    {
        var intermediate = Path.Combine(_root, "obj", "Debug", "net10.0");
        var dll = EmitLibrary(ValueUndocumented, Path.Combine(intermediate, "ref"), intermediate, metadataOnly: true);

        var diagnostics = await AnalyzeAsync(dll);

        diagnostics.Select(Describe).Should().BeEquivalentTo(["API005 ItemDto.Value"]);
    }

    [Fact]
    public async Task NoXmlAnywhere_ReportedOnceInsteadOfPassingSilently()
    {
        var intermediate = Path.Combine(_root, "obj", "Debug", "net10.0");
        var dll = EmitLibrary(DocumentedNameOnly, Path.Combine(intermediate, "ref"), xmlDir: null, metadataOnly: true);

        var diagnostics = await AnalyzeAsync(dll);

        diagnostics.Should().ContainSingle().Which.Id.Should().Be(XmlNotFoundId);
        diagnostics[0].GetMessage().Should().Contain(Path.Combine(intermediate, "Lib.xml"));
    }

    [Fact]
    public async Task XmlThatCannotBeRead_ReportedOnceInsteadOfPassingSilently()
    {
        var bin = Path.Combine(_root, "bin", "Debug", "net10.0");
        var dll = EmitLibrary(DocumentedNameOnly, bin, bin, metadataOnly: false);
        var xmlPath = Path.Combine(bin, "Lib.xml");
        var xml = File.ReadAllBytes(xmlPath);
        File.WriteAllBytes(xmlPath, xml[..(xml.Length / 2)]);

        var diagnostics = await AnalyzeAsync(dll);

        diagnostics.Should().ContainSingle().Which.Id.Should().Be(XmlNotFoundId);
        diagnostics[0].GetMessage().Should().Contain(xmlPath);
    }

    [Fact]
    public async Task XmlWrittenAfterAnEarlierCompilation_IsReadByTheNextOne()
    {
        var bin = Path.Combine(_root, "bin", "Debug", "net10.0");
        var dll = EmitLibrary(DocumentedNameOnly, bin, xmlDir: null, metadataOnly: false);
        (await AnalyzeAsync(dll)).Select(d => d.Id).Should().Equal(XmlNotFoundId);

        File.WriteAllBytes(Path.Combine(bin, "Lib.xml"), EmitXml(DocumentedNameOnly));

        (await AnalyzeAsync(dll)).Select(Describe).Should().BeEquivalentTo(["API006 ItemDto.Value"]);
    }

    [Fact]
    public async Task XmlRewrittenBetweenCompilations_TheNewTextsAreRead()
    {
        var bin = Path.Combine(_root, "bin", "Debug", "net10.0");
        var dll = EmitLibrary(DocumentedNameOnly, bin, bin, metadataOnly: false);
        (await AnalyzeAsync(dll)).Select(Describe).Should().BeEquivalentTo(["API006 ItemDto.Value"]);

        // The new file moves the missing example from Value to Name: an empty result could also mean the type
        // was not checked at all, a report on Name can only come from the new texts.
        File.WriteAllBytes(Path.Combine(bin, "Lib.xml"), EmitXml(DocumentedValueOnly));

        (await AnalyzeAsync(dll)).Select(Describe).Should().BeEquivalentTo(["API006 ItemDto.Name"]);
    }

    [Fact]
    public async Task NestedDto_IsCheckedInEveryCompilation()
    {
        var bin = Path.Combine(_root, "bin", "Debug", "net10.0");
        var dll = EmitLibrary(Nested, bin, bin, metadataOnly: false);

        (await AnalyzeAsync(dll)).Select(Describe).Should().BeEquivalentTo(["API006 ChildDto.Value"]);
        (await AnalyzeAsync(dll)).Select(Describe).Should().BeEquivalentTo(["API006 ChildDto.Value"]);
    }

    [Fact]
    public async Task GenericModel_DocumentedOnItsDefinition_NothingIsReported()
    {
        var intermediate = Path.Combine(_root, "obj", "Debug", "net10.0");
        var dll = EmitLibrary(GenericPair, Path.Combine(intermediate, "ref"), intermediate, metadataOnly: true);

        var diagnostics = await AnalyzeAsync(dll, $"public {_namespace}.Pair<bool, string> Get() => null!;");

        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public async Task GenericModel_PropertyWithoutSummary_IsReported()
    {
        var intermediate = Path.Combine(_root, "obj", "Debug", "net10.0");
        var dll = EmitLibrary(GenericPairValueUndocumented, Path.Combine(intermediate, "ref"), intermediate, metadataOnly: true);

        var diagnostics = await AnalyzeAsync(dll, $"public {_namespace}.Pair<bool, string> Get() => null!;");

        diagnostics.Select(Describe).Should().BeEquivalentTo(["API005 Pair.Value"]);
    }

    [Theory]
    [InlineData("FromServices")]
    [InlineData("FromKeyedServices")]
    public async Task ServiceFromTheContainer_IsNotCheckedAsAModel(string attribute)
    {
        var intermediate = Path.Combine(_root, "obj", "Debug", "net10.0");
        var dll = EmitLibrary(DocumentedDtoAndUndocumentedService, Path.Combine(intermediate, "ref"), intermediate, metadataOnly: true);

        var diagnostics = await AnalyzeAsync(dll, $"public {_namespace}.ItemDto Get([Fake.Mvc.{attribute}] {_namespace}.QuotaService service) => null!;");

        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public async Task SystemTypeParameters_AreNotCheckedAsModels()
    {
        var bin = Path.Combine(_root, "bin", "Debug", "net10.0");
        var dll = EmitLibrary(DocumentedBoth, bin, bin, metadataOnly: false);

        var diagnostics = await AnalyzeAsync(dll, $"public {_namespace}.ItemDto Get(string name, System.Threading.CancellationToken cancellationToken) => null!;");

        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public async Task ModelParameter_IsStillChecked()
    {
        var bin = Path.Combine(_root, "bin", "Debug", "net10.0");
        var dll = EmitLibrary(DocumentedNameOnly, bin, bin, metadataOnly: false);

        var diagnostics = await AnalyzeAsync(dll, $"public void Put({_namespace}.ItemDto item, string name) {{ }}");

        diagnostics.Select(Describe).Should().BeEquivalentTo(["API006 ItemDto.Value"]);
    }

    [Fact]
    public async Task NullableStructModelParameter_IsCheckedAsTheModel()
    {
        var bin = Path.Combine(_root, "bin", "Debug", "net10.0");
        var dll = EmitLibrary(StructNameOnly, bin, bin, metadataOnly: false);

        var diagnostics = await AnalyzeAsync(dll, $"public void Put({_namespace}.ItemDto? item) {{ }}");

        diagnostics.Select(Describe).Should().BeEquivalentTo(["API006 ItemDto.Value"]);
    }

    [Fact]
    public async Task GenericModelDeclaredInTheControllerProject_PropertyOfATypeParameter_NeedsNoExample()
    {
        var bin = Path.Combine(_root, "bin", "Debug", "net10.0");
        var dll = EmitLibrary(DocumentedBoth, bin, bin, metadataOnly: false);

        var diagnostics = await AnalyzeAsync(dll, """
            public class LocalPair<T>
            {
                /// <summary>The value.</summary>
                public T Value { get; set; } = default!;
            }

            /// <summary>Gets the pair.</summary>
            /// <remarks>Returns the pair.</remarks>
            [Fake.Mvc.HttpGet]
            public LocalPair<int> GetPair() => null!;
            """);

        diagnostics.Should().BeEmpty();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best-effort cleanup: the folder is under the temp path and carries a unique name, so leaving it does
            // not affect another run.
        }
    }

    private static string Describe(Diagnostic diagnostic)
    {
        // API005/API006 messages: "API DTO model's '{type}' property '{property}' should have ..."
        var match = _propertyMessage.Match(diagnostic.GetMessage());
        return match.Success ? $"{diagnostic.Id} {match.Groups[1].Value}.{match.Groups[2].Value}" : $"{diagnostic.Id} {diagnostic.GetMessage()}";
    }

    private CSharpCompilation CreateLibrary(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(
            string.Format(source, _namespace),
            new CSharpParseOptions(documentationMode: DocumentationMode.Diagnose));

        return CSharpCompilation.Create("Lib", [tree], _platform, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    private byte[] EmitXml(string source)
    {
        using var dll = new MemoryStream();
        using var xml = new MemoryStream();
        var result = CreateLibrary(source).Emit(dll, xmlDocumentationStream: xml);
        result.Success.Should().BeTrue(string.Join(Environment.NewLine, result.Diagnostics));

        return xml.ToArray();
    }

    private string EmitLibrary(string source, string dllDir, string? xmlDir, bool metadataOnly)
    {
        Directory.CreateDirectory(dllDir);
        var dllPath = Path.Combine(dllDir, "Lib.dll");

        using (var dll = File.Create(dllPath))
        using (var xml = new MemoryStream())
        {
            var result = CreateLibrary(source).Emit(dll, xmlDocumentationStream: xml, options: new EmitOptions(metadataOnly: metadataOnly));
            result.Success.Should().BeTrue(string.Join(Environment.NewLine, result.Diagnostics));

            if (xmlDir is not null)
            {
                Directory.CreateDirectory(xmlDir);
                File.WriteAllBytes(Path.Combine(xmlDir, "Lib.xml"), xml.ToArray());
            }
        }

        return dllPath;
    }

    private async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string libraryPath, string? action = null)
    {
        action ??= $"public {_namespace}.ItemDto Get() => null!;";

        var host = CSharpCompilation.Create(
            "Host",
            [CSharpSyntaxTree.ParseText(string.Format(HostSource, _namespace, action))],
            [.. _platform, MetadataReference.CreateFromFile(libraryPath)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        host.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();

        return await host
            .WithAnalyzers([new ApiControllerXmlDocumentationAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
    }
}
