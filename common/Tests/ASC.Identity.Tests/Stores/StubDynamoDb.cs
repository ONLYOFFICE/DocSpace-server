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
namespace ASC.Identity.Tests.Stores;

/// <summary>
/// Answers the requests of a real <see cref="AmazonDynamoDBClient"/> without a DynamoDB: the client is built from the
/// configuration the service uses (<see cref="DynamoDbSettings.CreateConfig"/>), so its retries are the service's.
/// </summary>
public sealed class StubDynamoDb : HttpMessageHandler
{
    private const string TargetPrefix = "DynamoDB_20120810.";

    /// <summary>The operation and the body of every send, in order.</summary>
    public List<(string Operation, JsonElement Body)> Sends { get; } = [];

    /// <summary>Answers a send by its operation, its body and its number from 1; throwing loses the answer.</summary>
    public required Func<string, JsonElement, int, HttpResponseMessage> Answer { get; init; }

    public IAmazonDynamoDB CreateClient(int maxRetries = DynamoDbSettings.DefaultMaxRetries)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["identity:dynamodb:serviceUrl"] = "http://dynamodb.invalid:8000",
                ["identity:dynamodb:maxRetries"] = maxRetries.ToString(CultureInfo.InvariantCulture)
            })
            .Build();
        var config = IdentitySettings.Read(configuration, NullLogger.Instance).DynamoDb.CreateConfig();
        config.HttpClientFactory = new Factory(this);

        return new AmazonDynamoDBClient(new BasicAWSCredentials("local", "local"), config);
    }

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK)
    {
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/x-amz-json-1.0")
        };
    }

    public static HttpResponseMessage ConditionRefused()
    {
        return Json("""{"__type":"com.amazonaws.dynamodb.v20120810#ConditionalCheckFailedException","message":"The conditional request failed"}""", HttpStatusCode.BadRequest);
    }

    public static HttpResponseMessage ServerError()
    {
        return Json("""{"__type":"com.amazonaws.dynamodb.v20120810#InternalServerError","message":"down"}""", HttpStatusCode.InternalServerError);
    }

    /// <summary>The answer to a GetItem that found <paramref name="item"/>, in the JSON a PutItem sent it in; none when null.</summary>
    public static HttpResponseMessage Item(JsonElement? item)
    {
        return Json(item == null ? "{}" : $$"""{"Item":{{item.Value.GetRawText()}}}""");
    }

    public static HttpRequestException LostAnswer()
    {
        return new HttpRequestException("The connection was closed before the answer.", new IOException("connection reset"));
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var operation = request.Headers.GetValues("X-Amz-Target").Single()[TargetPrefix.Length..];
        using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        var body = document.RootElement.Clone();
        int send;
        lock (Sends)
        {
            Sends.Add((operation, body));
            send = Sends.Count;
        }

        return Answer(operation, body, send);
    }

    private sealed class Factory(HttpMessageHandler handler) : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig)
        {
            return new HttpClient(handler, disposeHandler: false);
        }

        // One stub per test: no client of another test is handed out.
        public override bool UseSDKHttpClientCaching(IClientConfig clientConfig)
        {
            return false;
        }

        public override bool DisposeHttpClientsAfterUse(IClientConfig clientConfig)
        {
            return true;
        }
    }
}
