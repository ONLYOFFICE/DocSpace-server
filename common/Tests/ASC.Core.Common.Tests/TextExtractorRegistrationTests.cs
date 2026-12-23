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


namespace ASC.Core.Common.Tests;

/// <summary>
/// Which <see cref="ITextExtractor"/> <see cref="TextExtractorServiceExtensions.AddTextExtractor"/> gives a process under
/// each <see cref="ExtractionPriority"/>: the one OpenSearch extractor when <c>elastic:Scheme</c>, <c>elastic:Host</c>
/// and <c>elastic:Port</c> are all set, otherwise a built-in extractor per priority on the one pool. The container is
/// built by Autofac, as in the hosts.
/// </summary>
public sealed class TextExtractorRegistrationTests
{
    [Fact]
    public void AddTextExtractor_OpenSearchConfigured_GivesTheOpenSearchExtractorForBothPriorities()
    {
        var provider = BuildProvider(new()
        {
            ["elastic:Scheme"] = "http",
            ["elastic:Host"] = "localhost",
            ["elastic:Port"] = "9200"
        });

        var interactive = provider.GetRequiredKeyedService<ITextExtractor>(ExtractionPriority.Interactive);
        var background = provider.GetRequiredKeyedService<ITextExtractor>(ExtractionPriority.Background);

        interactive.Should().BeOfType<OpenSearchTextExtractor>();
        background.Should().BeSameAs(interactive);
    }

    [Theory]
    [InlineData(null, "localhost", "9200")]
    [InlineData("http", null, "9200")]
    [InlineData("http", "localhost", null)]
    [InlineData(null, null, null)]
    public void AddTextExtractor_OpenSearchNotFullyConfigured_GivesABuiltinExtractorPerPriority(string? scheme, string? host, string? port)
    {
        var provider = BuildProvider(new()
        {
            ["elastic:Scheme"] = scheme,
            ["elastic:Host"] = host,
            ["elastic:Port"] = port
        });

        provider.GetRequiredKeyedService<ITextExtractor>(ExtractionPriority.Interactive)
            .Should().BeOfType<BuiltinTextExtractor>().Which.Priority.Should().Be(ExtractionPriority.Interactive);
        provider.GetRequiredKeyedService<ITextExtractor>(ExtractionPriority.Background)
            .Should().BeOfType<BuiltinTextExtractor>().Which.Priority.Should().Be(ExtractionPriority.Background);
    }

    [Fact]
    public void AddTextExtractor_DocumentTextExtractor_IsRegisteredPerPriority()
    {
        var provider = BuildProvider([]);

        var interactive = provider.GetRequiredKeyedService<DocumentTextExtractor>(ExtractionPriority.Interactive);
        var background = provider.GetRequiredKeyedService<DocumentTextExtractor>(ExtractionPriority.Background);

        background.Should().NotBeSameAs(interactive);
    }

    [Theory]
    [InlineData(ExtractionPriority.Interactive)]
    [InlineData(ExtractionPriority.Background)]
    public async Task AddTextExtractor_DocumentTextExtractor_PassesADocumentToTheExtractorOfItsOwnPriority(ExtractionPriority priority)
    {
        var provider = BuildProvider([], services =>
        {
            services.AddKeyedSingleton<ITextExtractor>(ExtractionPriority.Interactive, new NamingExtractor(nameof(ExtractionPriority.Interactive)));
            services.AddKeyedSingleton<ITextExtractor>(ExtractionPriority.Background, new NamingExtractor(nameof(ExtractionPriority.Background)));
        });

        var extracted = await provider.GetRequiredKeyedService<DocumentTextExtractor>(priority)
            .ExtractAsync(new DocumentContent(_ => Task.FromResult<Stream>(new MemoryStream()), 1, ".docx"), TestContext.Current.CancellationToken);

        extracted.Should().Be(priority.ToString());
    }

    public static TheoryData<Type, ExtractionPriority> DocumentTextExtractorConsumers => new()
    {
        { typeof(AttachmentsStorageService), ExtractionPriority.Interactive },
        { typeof(GenericDocumentProcessingStrategy), ExtractionPriority.Background },
        { typeof(MarkdownDocumentProcessingStrategy), ExtractionPriority.Background }
    };

    [Theory]
    [MemberData(nameof(DocumentTextExtractorConsumers))]
    public void DocumentTextExtractorConsumer_TakesTheExtractorOfItsPriority(Type consumer, ExtractionPriority priority)
    {
        var parameter = consumer.GetConstructors().Single().GetParameters().Single(parameter => parameter.ParameterType == typeof(DocumentTextExtractor));

        parameter.GetCustomAttribute<FromKeyedServicesAttribute>()!.Key.Should().Be(priority);
    }

    [Theory]
    [InlineData(true, ExtractionPriority.Interactive)]
    [InlineData(true, ExtractionPriority.Background)]
    [InlineData(false, ExtractionPriority.Interactive)]
    [InlineData(false, ExtractionPriority.Background)]
    public async Task AddTextExtractor_DocumentTextExtractor_RefusesAPlainTextFileOverTheConfiguredSizeLimit(bool openSearch, ExtractionPriority priority)
    {
        const int limit = 1024 * 1024;
        var values = new Dictionary<string, string?> { [TextExtractionSettings.MaxInputBytesKey] = limit.ToString(CultureInfo.InvariantCulture) };
        if (openSearch)
        {
            values["elastic:Scheme"] = "http";
            values["elastic:Host"] = "localhost";
            values["elastic:Port"] = "9200";
        }

        var extractor = BuildProvider(values).GetRequiredKeyedService<DocumentTextExtractor>(priority);

        (await ExtractAsync(extractor, limit)).Should().HaveLength(limit);
        (await ExtractAsync(extractor, limit + 1)).Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AddTextExtractor_DocumentTextExtractor_ReadsAsManyPlainTextFilesPerPriorityAsThreads(bool openSearch)
    {
        const int threads = 2;
        var values = new Dictionary<string, string?> { [TextExtractionSettings.ThreadsKey] = threads.ToString(CultureInfo.InvariantCulture) };
        if (openSearch)
        {
            values["elastic:Scheme"] = "http";
            values["elastic:Host"] = "localhost";
            values["elastic:Port"] = "9200";
        }

        var provider = BuildProvider(values);
        var files = new List<PendingFile>();
        var reads = new List<Task<string?>>();

        foreach (var priority in new[] { ExtractionPriority.Interactive, ExtractionPriority.Background })
        {
            var extractor = provider.GetRequiredKeyedService<DocumentTextExtractor>(priority);

            for (var i = 0; i <= threads; i++)
            {
                var file = new PendingFile();
                files.Add(file);
                reads.Add(extractor.ExtractAsync(file.Content, TestContext.Current.CancellationToken));
            }
        }

        files.Select(file => file.Opened).Should().Equal(true, true, false, true, true, false);

        files.ForEach(file => file.Send("text"));
        await Task.WhenAll(reads).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void AddTextExtractor_VectorizationStrategies_ResolveWithTheBackgroundExtractor()
    {
        var provider = BuildProvider([]);

        provider.GetRequiredService<GenericDocumentProcessingStrategy>().Should().NotBeNull();
        provider.GetRequiredService<MarkdownDocumentProcessingStrategy>().Should().NotBeNull();
    }

    [Fact]
    public void AddTextExtractor_CalledTwice_RegistersOneExtractorPerPriority()
    {
        var services = new ServiceCollection();

        services.AddTextExtractor();
        services.AddTextExtractor();

        services.Where(descriptor => descriptor.ServiceType == typeof(ITextExtractor))
            .Select(descriptor => descriptor.ServiceKey)
            .Should().BeEquivalentTo(new object[] { ExtractionPriority.Interactive, ExtractionPriority.Background });
    }

    private static async Task<string?> ExtractAsync(DocumentTextExtractor extractor, int length)
    {
        var content = new byte[length];
        content.AsSpan().Fill((byte)'a');

        return await extractor.ExtractAsync(new DocumentContent(_ => Task.FromResult<Stream>(new MemoryStream(content)), length, ".txt"), TestContext.Current.CancellationToken);
    }

    private static IServiceProvider BuildProvider(Dictionary<string, string?> values, Action<IServiceCollection>? configure = null)
    {
        values["ConnectionStrings:0:name"] = "default";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton<ConfigurationExtension>()
            .AddSingleton<ElasticSettings>()
            .AddSingleton<ElasticClient>()
            .AddSingleton<OpenSearchTextExtractor>()
            .AddSingleton<TextExtractionSettings>()
            .AddSingleton<TextExtractionPool>()
            .AddSingleton<GenericDocumentProcessingStrategy>()
            .AddSingleton<MarkdownDocumentProcessingStrategy>();

        configure?.Invoke(services);
        services.AddTextExtractor();

        var factory = new AutofacServiceProviderFactory();

        return factory.CreateServiceProvider(factory.CreateBuilder(services));
    }

    private sealed class NamingExtractor(string name) : ITextExtractor
    {
        public Task<string?> ExtractAsync(DocumentContent document, CancellationToken cancellationToken)
        {
            return Task.FromResult<string?>(name);
        }
    }
}
