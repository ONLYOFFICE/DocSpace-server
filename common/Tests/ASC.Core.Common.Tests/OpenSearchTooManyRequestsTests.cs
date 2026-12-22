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
/// How the OpenSearch client of the services answers a 429, and the retry of one entry built on it
/// (<see cref="ASC.ElasticSearch.TooManyRequestsRetry"/>). The client runs with the settings of
/// <c>ASC.ElasticSearch.Client</c> over a connection that answers from a list instead of a server.
/// </summary>
public class OpenSearchTooManyRequestsTests
{
    private const string TooManyRequestsBody = """
        {"error":{"type":"circuit_breaking_exception","reason":"[parent] Data too large"},"status":429}
        """;

    private const string IndexedBody = """
        {"_index":"probe","_id":"1","_version":1,"result":"created","_shards":{"total":1,"successful":1,"failed":0}}
        """;

    [Fact]
    public async Task Client_AnswersA429_WithAnExceptionAfterOneRequest()
    {
        var connection = new ListedConnection(429);
        var client = Client(connection);

        var act = () => IndexAsync(client);

        var thrown = await act.Should().ThrowAsync<OpenSearch.Net.OpenSearchClientException>();
        thrown.Which.Response!.HttpStatusCode.Should().Be(429);
        connection.Requests.Should().Be(1, "the client does not ask again itself, MaximumRetries(10) notwithstanding");
    }

    [Fact]
    public void Pauses_AreOneAndThenTwoSeconds()
    {
        ASC.ElasticSearch.TooManyRequestsRetry.Pauses.Should().Equal(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(4_999, true)]
    [InlineData(5_000, false)]
    [InlineData(29_999, false)]
    [InlineData(30_000, true)]
    public async Task Retry_AfterAnother429_PausesInTheFirstFiveSecondsOfEachThirty(int millisecondsLater, bool pauses)
    {
        var time = new ManualTime();
        var waited = new List<TimeSpan>();
        var retry = Retry(time, pause =>
        {
            waited.Add(pause);

            return Task.CompletedTask;
        });
        var first = Client(new ListedConnection(429, 200));
        await retry.RunAsync(() => IndexAsync(first));
        waited.Clear();
        time.Advance(TimeSpan.FromMilliseconds(millisecondsLater));
        var connection = new ListedConnection(429, 200);
        var client = Client(connection);

        var write = () => retry.RunAsync(() => IndexAsync(client));

        if (pauses)
        {
            await write();
            waited.Should().Equal(TimeSpan.FromSeconds(1));
        }
        else
        {
            (await write.Should().ThrowAsync<OpenSearch.Net.OpenSearchClientException>()).Which.Response!.HttpStatusCode.Should().Be(429);
            connection.Requests.Should().Be(1);
            waited.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Retry_ManyWritesOneAfterAnother_WaitSixSecondsInAll()
    {
        // the writes of one lane while OpenSearch refuses all of them: two wait 1 + 2 s each, the others not at all
        var time = new ManualTime();
        var waited = TimeSpan.Zero;
        var retry = Retry(time, pause =>
        {
            waited += pause;
            time.Advance(pause);

            return Task.CompletedTask;
        });
        var connection = new ListedConnection(429);
        var client = Client(connection);

        for (var i = 0; i < 100; i++)
        {
            await FluentActions.Awaiting(() => retry.RunAsync(() => IndexAsync(client))).Should().ThrowAsync<OpenSearch.Net.OpenSearchClientException>();
        }

        waited.Should().Be(TimeSpan.FromSeconds(6));
        connection.Requests.Should().Be(100 + 4);
    }

    [Fact]
    public async Task Retry_TwoAnswers429ThenSuccess_WritesTheEntryAtTheThirdRequest()
    {
        var connection = new ListedConnection(429, 429, 200);
        var client = Client(connection);
        var waited = new List<TimeSpan>();

        await RunAsync(client, waited);

        connection.Requests.Should().Be(3);
        waited.Should().Equal(ASC.ElasticSearch.TooManyRequestsRetry.Pauses);
    }

    [Fact]
    public async Task Retry_ThreeAnswers429_GivesTheLastOneBackAfterThreeRequests()
    {
        var connection = new ListedConnection(429, 429, 429, 200);
        var client = Client(connection);
        var waited = new List<TimeSpan>();

        var act = () => RunAsync(client, waited);

        (await act.Should().ThrowAsync<OpenSearch.Net.OpenSearchClientException>()).Which.Response!.HttpStatusCode.Should().Be(429);
        connection.Requests.Should().Be(3);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(409)]
    [InlineData(503)]
    public async Task Retry_AnotherError_IsNotAskedAgain(int status)
    {
        var connection = new ListedConnection(status, 200);
        var client = Client(connection);
        var waited = new List<TimeSpan>();

        var act = () => RunAsync(client, waited);

        await act.Should().ThrowAsync<OpenSearch.Net.OpenSearchClientException>();
        connection.Requests.Should().Be(1);
        waited.Should().BeEmpty();
    }

    private static Task RunAsync(OpenSearch.Client.OpenSearchClient client, List<TimeSpan> waited)
    {
        var retry = Retry(new ManualTime(), pause =>
        {
            waited.Add(pause);

            return Task.CompletedTask;
        });

        return retry.RunAsync(() => IndexAsync(client));
    }

    private static ASC.ElasticSearch.TooManyRequestsRetry Retry(TimeProvider time, Func<TimeSpan, Task> delay)
    {
        return new ASC.ElasticSearch.TooManyRequestsRetry(NullLogger<ASC.ElasticSearch.TooManyRequestsRetry>.Instance, time, delay);
    }

    private static Task IndexAsync(OpenSearch.Client.OpenSearchClient client)
    {
        return client.IndexAsync(new Probe { Id = 1 }, i => i.Index("probe"), TestContext.Current.CancellationToken);
    }

    // The settings of ASC.ElasticSearch.Client.Instance that decide what a request does.
    private static OpenSearch.Client.OpenSearchClient Client(OpenSearch.Net.IConnection connection)
    {
        var settings = new OpenSearch.Client.ConnectionSettings(new OpenSearch.Net.SingleNodeConnectionPool(new Uri("http://opensearch.test:9200")), connection)
            .TransferEncodingChunked()
            .RequestTimeout(TimeSpan.FromMinutes(5))
            .MaximumRetries(10)
            .ThrowExceptions();

        return new OpenSearch.Client.OpenSearchClient(settings);
    }

    // A clock that moves only when the test moves it.
    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan time) => _ticks += time.Ticks;
    }

    private sealed class Probe
    {
        public int Id { get; init; }
    }

    // Answers each request with the next status of the list, the last one for the requests after it.
    private sealed class ListedConnection(params int[] statuses) : OpenSearch.Net.InMemoryConnection
    {
        private int _requests;

        public int Requests => _requests;

        public override Task<TResponse> RequestAsync<TResponse>(OpenSearch.Net.RequestData requestData, CancellationToken cancellationToken)
        {
            var index = Interlocked.Increment(ref _requests) - 1;
            var status = statuses[Math.Min(index, statuses.Length - 1)];
            var body = System.Text.Encoding.UTF8.GetBytes(status == 200 ? IndexedBody : TooManyRequestsBody);

            return ReturnConnectionStatusAsync<TResponse>(requestData, cancellationToken, body, status, "application/json");
        }

        public override TResponse Request<TResponse>(OpenSearch.Net.RequestData requestData)
        {
            throw new NotSupportedException("the services use the asynchronous calls");
        }
    }
}
