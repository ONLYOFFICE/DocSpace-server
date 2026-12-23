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
/// How the AWS SDK client of the table behaves with the configuration the service gives it
/// (<see cref="DynamoDbSettings.CreateConfig"/>), which <see cref="DynamoClients"/> and the settings rest on.
/// </summary>
public class DynamoDbClientCharacterizationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The SDK sends a conditional write again when the answer to it is lost, and the caller gets the refusal of the
    /// second send although the first one was applied: why <see cref="DynamoClients"/> reads the item back.
    /// </summary>
    [Fact]
    public async Task AConditionalWrite_WhoseAnswerIsLost_IsSentAgain_AndTheCallerGetsTheRefusalOfTheSecondSend()
    {
        // Arrange
        var stub = new StubDynamoDb
        {
            Answer = (_, _, send) => send == 1 ? throw StubDynamoDb.LostAnswer() : StubDynamoDb.ConditionRefused()
        };
        using var client = stub.CreateClient();

        // Act
        var write = () => client.PutItemAsync(new PutItemRequest
        {
            TableName = "clients",
            Item = new() { ["client_id"] = new() { S = "a" } },
            ConditionExpression = "attribute_not_exists(client_id)"
        }, Ct);

        // Assert
        await write.Should().ThrowAsync<ConditionalCheckFailedException>();
        stub.Sends.Select(s => s.Operation).Should().Equal("PutItem", "PutItem");
    }

    /// <summary>identity:dynamodb:maxRetries bounds the sends of one request: one, and that many more.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    public async Task ARequest_ThatKeepsFailing_IsSentOnceAndThenAsOftenAsTheRetriesAllow(int maxRetries, int sends)
    {
        // Arrange
        var stub = new StubDynamoDb { Answer = (_, _, _) => StubDynamoDb.ServerError() };
        using var client = stub.CreateClient(maxRetries);

        // Act
        var read = () => client.GetItemAsync("clients", new() { ["client_id"] = new() { S = "a" } }, Ct);

        // Assert
        await read.Should().ThrowAsync<AmazonDynamoDBException>();
        stub.Sends.Should().HaveCount(sends);
    }

    /// <summary>A refused condition is an answer, not a failure: it is not sent again.</summary>
    [Fact]
    public async Task ARefusedCondition_IsNotSentAgain()
    {
        // Arrange
        var stub = new StubDynamoDb { Answer = (_, _, _) => StubDynamoDb.ConditionRefused() };
        using var client = stub.CreateClient();

        // Act
        var write = () => client.PutItemAsync("clients", new() { ["client_id"] = new() { S = "a" } }, Ct);

        // Assert
        await write.Should().ThrowAsync<ConditionalCheckFailedException>();
        stub.Sends.Should().HaveCount(1);
    }

    /// <summary>
    /// identity:dynamodb:timeout ends a request the table does not answer: the client's own sockets against a listener
    /// that accepts and stays silent, with no retry. A timeout of one second ends it after that second and well before 20.
    /// </summary>
    [Fact]
    public async Task ARequest_TheTableDoesNotAnswer_EndsAfterTheTimeout()
    {
        // Arrange
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var accepted = new List<System.Net.Sockets.TcpClient>();
        var accepting = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    accepted.Add(await listener.AcceptTcpClientAsync(Ct));
                }
            }
            catch (Exception e) when (e is OperationCanceledException or System.Net.Sockets.SocketException or ObjectDisposedException)
            {
                // The test is over.
            }
        }, Ct);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["identity:dynamodb:serviceUrl"] = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}",
                ["identity:dynamodb:accessKey"] = "local",
                ["identity:dynamodb:secretKey"] = "local",
                ["identity:dynamodb:timeout"] = "0.00:00:01",
                ["identity:dynamodb:maxRetries"] = "0"
            })
            .Build();
        using var client = IdentitySettings.Read(configuration, NullLogger.Instance).DynamoDb.CreateClient();
        var started = System.Diagnostics.Stopwatch.StartNew();

        // Act
        var read = () => client.GetItemAsync("clients", new() { ["client_id"] = new() { S = "a" } }, Ct);

        // Assert
        await read.Should().ThrowAsync<TimeoutException>();
        started.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.9)).And.BeLessThan(TimeSpan.FromSeconds(20));
        listener.Stop();
        await accepting;
        accepted.ForEach(c => c.Dispose());
    }
}
