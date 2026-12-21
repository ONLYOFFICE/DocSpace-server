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
/// <c>CacheNotifyExtensions.SubscribeWithRetryAsync</c>, which <c>DistributedTaskQueueService</c> uses to subscribe to task
/// cancellations when the worker starts: a Redis timeout there used to fault the service and stop the whole host.
/// </summary>
[Trait("Category", "Caching")]
public class CacheNotifySubscribeRetryTests
{
    [Fact]
    public async Task SubscribeWithRetryAsync_TwoAttemptsFail_SubscribesOnTheThird()
    {
        var notify = new FlakyCacheNotify(failures: 2);

        await notify.SubscribeWithRetryAsync(_ => { }, CacheNotifyAction.Remove, NullLogger.Instance, TimeSpan.Zero, TestContext.Current.CancellationToken);

        notify.Attempts.Should().Be(3);
        notify.Subscribed.Should().BeTrue();
    }

    [Fact]
    public async Task SubscribeWithRetryAsync_EveryAttemptFails_ThrowsTheLastErrorAfterAllAttempts()
    {
        var notify = new FlakyCacheNotify(failures: int.MaxValue);

        var subscribe = () => notify.SubscribeWithRetryAsync(_ => { }, CacheNotifyAction.Remove, NullLogger.Instance, TimeSpan.Zero,
            TestContext.Current.CancellationToken);

        (await subscribe.Should().ThrowAsync<TimeoutException>()).WithMessage("attempt 5");
        notify.Attempts.Should().Be(5);
        notify.Subscribed.Should().BeFalse();
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 15)]
    [InlineData(4, 20)]
    public void GetSubscribeRetryDelay_AfterEachFailedAttempt_WaitsFiveSecondsMoreThanBefore(int failedAttempt, int seconds)
    {
        CacheNotifyExtensions.GetSubscribeRetryDelay(CacheNotifyExtensions.SubscribeRetryDelay, failedAttempt)
            .Should().Be(TimeSpan.FromSeconds(seconds));
    }

    [Fact]
    public async Task SubscribeWithRetryAsync_RedisConnectionFails_IsRetried()
    {
        var notify = new FlakyCacheNotify(failures: 1,
            error: attempt => new StackExchange.Redis.RedisConnectionException(StackExchange.Redis.ConnectionFailureType.UnableToConnect, StackExchange.Redis.CommandFlags.None, $"attempt {attempt}"));

        await notify.SubscribeWithRetryAsync(_ => { }, CacheNotifyAction.Remove, NullLogger.Instance, TimeSpan.Zero, TestContext.Current.CancellationToken);

        notify.Attempts.Should().Be(2);
        notify.Subscribed.Should().BeTrue();
    }

    [Fact]
    public async Task SubscribeWithRetryAsync_RedisTimeout_IsRetried()
    {
        // the exception of the reported failure; StackExchange.Redis derives it from TimeoutException, not from RedisException
        var notify = new FlakyCacheNotify(failures: 1,
            error: attempt => new StackExchange.Redis.RedisTimeoutException(StackExchange.Redis.CommandFlags.None, $"attempt {attempt}", StackExchange.Redis.CommandStatus.Sent));

        await notify.SubscribeWithRetryAsync(_ => { }, CacheNotifyAction.Remove, NullLogger.Instance, TimeSpan.Zero, TestContext.Current.CancellationToken);

        notify.Attempts.Should().Be(2);
        notify.Subscribed.Should().BeTrue();
        new StackExchange.Redis.RedisTimeoutException(StackExchange.Redis.CommandFlags.None, "timeout", StackExchange.Redis.CommandStatus.Sent).Should().BeAssignableTo<TimeoutException>()
            .And.NotBeAssignableTo<StackExchange.Redis.RedisException>();
    }

    [Fact]
    public async Task SubscribeWithRetryAsync_ErrorThatIsNotTransient_IsNotRetried()
    {
        var notify = new FlakyCacheNotify(failures: int.MaxValue, error: attempt => new InvalidOperationException($"attempt {attempt}"));

        var subscribe = () => notify.SubscribeWithRetryAsync(_ => { }, CacheNotifyAction.Remove, NullLogger.Instance, TimeSpan.Zero,
            TestContext.Current.CancellationToken);

        (await subscribe.Should().ThrowAsync<InvalidOperationException>()).WithMessage("attempt 1");
        notify.Attempts.Should().Be(1);
    }

    [Fact]
    public async Task SubscribeWithRetryAsync_CancelledWhileWaitingToRetry_StopsRetrying()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var notify = new FlakyCacheNotify(failures: int.MaxValue, onAttempt: cancellation.Cancel);

        var subscribe = () => notify.SubscribeWithRetryAsync(_ => { }, CacheNotifyAction.Remove, NullLogger.Instance, TimeSpan.FromMinutes(1),
            cancellation.Token);

        await subscribe.Should().ThrowAsync<OperationCanceledException>();
        notify.Attempts.Should().Be(1);
    }

    [Fact]
    public async Task SubscribeAsync_ImplementationWithoutItsOwn_SubscribesThroughSubscribe()
    {
        ICacheNotify<FlakyItem> notify = new MemoryCacheNotify<FlakyItem>();
        FlakyItem? received = null;

        await notify.SubscribeAsync(item => received = item, CacheNotifyAction.Remove);
        var published = new FlakyItem();
        await notify.PublishAsync(published, CacheNotifyAction.Remove);

        received.Should().BeSameAs(published);
    }

    [Fact]
    public async Task SubscribeWithRetryAsync_RedisAttemptFailed_HandlerOfTheFailedAttemptDeliversNothing()
    {
        var database = DispatchProxy.Create<IRedisDatabase, FakeRedisDatabase>();
        var fake = (FakeRedisDatabase)database;
        fake.FailingSubscribes = 1;
        var client = DispatchProxy.Create<IRedisClient, FakeRedisClient>();
        ((FakeRedisClient)client).Database = database;
        var notify = new RedisCacheNotify<FlakyItem>(client, NullLogger<RedisCacheNotify<FlakyItem>>.Instance);
        var received = 0;

        await notify.SubscribeWithRetryAsync(_ => received++, CacheNotifyAction.Remove, NullLogger.Instance, TimeSpan.Zero,
            TestContext.Current.CancellationToken);
        await fake.DeliverAsync(new RedisCacheNotify<FlakyItem>.RedisCachePubSubItem<FlakyItem>
        {
            Id = Guid.NewGuid(), Object = new FlakyItem(), Action = CacheNotifyAction.Remove
        });

        fake.Handlers.Should().HaveCount(2);
        received.Should().Be(1);
    }

    [Fact]
    public async Task Subscribe_TaskHandlerAfterAFailedCall_HandlerOfTheFailedCallDeliversNothing()
    {
        var database = DispatchProxy.Create<IRedisDatabase, FakeRedisDatabase>();
        var fake = (FakeRedisDatabase)database;
        fake.FailingSubscribes = 1;
        var client = DispatchProxy.Create<IRedisClient, FakeRedisClient>();
        ((FakeRedisClient)client).Database = database;
        var notify = new RedisCacheNotify<FlakyItem>(client, NullLogger<RedisCacheNotify<FlakyItem>>.Instance);
        var received = 0;
        Func<FlakyItem, Task> onChange = _ =>
        {
            received++;

            return Task.CompletedTask;
        };

        var firstCall = () => notify.Subscribe(onChange, CacheNotifyAction.Remove);
        firstCall.Should().Throw<StackExchange.Redis.RedisTimeoutException>();
        notify.Subscribe(onChange, CacheNotifyAction.Remove);
        await fake.DeliverAsync(new RedisCacheNotify<FlakyItem>.RedisCachePubSubItem<FlakyItem>
        {
            Id = Guid.NewGuid(), Object = new FlakyItem(), Action = CacheNotifyAction.Remove
        });

        fake.Handlers.Should().HaveCount(2);
        received.Should().Be(1);
    }

    public sealed class FlakyItem;

    // keeps the handler of a failed subscribe, as StackExchange.Redis does (RedisSubscribeAfterFailureTests)
    public class FakeRedisDatabase : DispatchProxy
    {
        public List<Delegate> Handlers { get; } = [];

        public int FailingSubscribes { get; set; }

        public async Task DeliverAsync(object message)
        {
            foreach (var handler in Handlers)
            {
                await (Task)handler.DynamicInvoke(message)!;
            }
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name != nameof(IRedisDatabase.SubscribeAsync))
            {
                throw new NotSupportedException(targetMethod?.Name);
            }

            Handlers.Add((Delegate)args![1]!);

            return FailingSubscribes-- > 0
                ? Task.FromException(new StackExchange.Redis.RedisTimeoutException(StackExchange.Redis.CommandFlags.None, "subscribe timed out", StackExchange.Redis.CommandStatus.WaitingToBeSent))
                : Task.CompletedTask;
        }
    }

    public class FakeRedisClient : DispatchProxy
    {
        public IRedisDatabase? Database { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(IRedisClient.GetDefaultDatabase) ? Database : throw new NotSupportedException(targetMethod?.Name);
    }

    private sealed class FlakyCacheNotify(int failures, Action? onAttempt = null, Func<int, Exception>? error = null) : ICacheNotify<FlakyItem>
    {
        public int Attempts { get; private set; }

        public bool Subscribed { get; private set; }

        public Task SubscribeAsync(Action<FlakyItem> onchange, CacheNotifyAction action)
        {
            Attempts++;
            onAttempt?.Invoke();

            if (Attempts <= failures)
            {
                throw error?.Invoke(Attempts) ?? new TimeoutException($"attempt {Attempts}");
            }

            Subscribed = true;

            return Task.CompletedTask;
        }

        public Task PublishAsync(FlakyItem obj, CacheNotifyAction action) => throw new NotSupportedException();

        public void Subscribe(Action<FlakyItem> onchange, CacheNotifyAction action) => throw new NotSupportedException();

        public void Subscribe(Func<FlakyItem, Task> onchange, CacheNotifyAction action) => throw new NotSupportedException();

        public void Unsubscribe(CacheNotifyAction action) => throw new NotSupportedException();
    }
}
