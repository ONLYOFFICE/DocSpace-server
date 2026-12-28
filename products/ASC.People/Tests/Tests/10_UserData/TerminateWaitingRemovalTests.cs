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

namespace ASC.People.Tests.Tests._10_UserData;

/// <summary>
/// Not run in parallel: a test that takes every thread of the data removal queue would hold up the removals of every
/// other class, and theirs would take the threads it counts on.
/// </summary>
[CollectionDefinition(nameof(FullRemovalQueueCollection), DisableParallelization = true)]
public class FullRemovalQueueCollection;

/// <summary>
/// <c>PUT /people/remove/terminate</c> while the data removal of an account waits for a thread of the queue: the account
/// is already deleted, is being deleted, or exists.
/// </summary>
[Collection(nameof(FullRemovalQueueCollection))]
public class TerminateWaitingRemovalTests(AspireAppFixture fixture) : UserDataTestBase(fixture)
{
    /// <summary>
    /// The threads of the removal queue in the test stack: <c>RemoveProgressItem</c> in <c>_integrationTestQueueThreads</c>
    /// of the AppHost's <c>ProjectConfigurator</c>.
    /// </summary>
    private const int RemovalThreads = 8;

    /// <remarks>
    /// The account row is gone, so no other call can queue the removal of its data again: a removal that is dropped here
    /// leaves the room without a living owner for good.
    /// </remarks>
    [Fact]
    public async Task TerminateRemove_AccountIsDeletedAndItsRemovalWaits_TheRoomStillPassesToTheOwner()
    {
        var ct = TestContext.Current.CancellationToken;
        var blocking = await CreateBlockingActorsAsync();

        var (target, targetRoom) = await CreateActorWithRoomAndFileAsync(EmployeeType.RoomAdmin, "Autotest Waiting Room", "Autotest Waiting File");

        foreach (var actor in blocking.Select(b => b.Actor).Append(target))
        {
            await TerminateUser(actor);
        }

        await _peopleClient.Authenticate(Owner);

        // No API call can hold a removal at work: a transaction keeps the rows of the blocking rooms, and the removals
        // that hand those rooms over wait for it, each on a thread of its own.
        await using (var connection = await Fixture.OpenDatabaseAsync(ct))
        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            await HoldEveryRemovalThreadAsync(connection, transaction, blocking);

            await _profilesApi.DeleteMemberAsync(target.Id.ToString(), ct);

            var waiting = await ProgressAsync(target);
            waiting.Should().NotBeNull("premise: the removal of the deleted account is queued");
            waiting.Percentage.Should().Be(0, "premise: the removal of the deleted account waits");
            waiting.IsCompleted.Should().BeFalse();

            await _userDataApi.TerminateRemoveAsync(new TerminateRequestDto(target.Id), ct);

            await transaction.RollbackAsync(ct);
        }

        var ownerId = await RoomCreatorAsync(targetRoom.Id);
        ownerId.Should().Be(Owner.Id, "the account is deleted, so its rooms have to pass to whoever deleted it");
    }

    /// <remarks>
    /// The deletion of an account queues the removal of its data first and deletes the account row after that. A terminate
    /// between the two finds an account that exists, and the removal it dropped could not be queued again either.
    /// </remarks>
    [Fact]
    public async Task TerminateRemove_AccountIsBeingDeletedAndItsRemovalWaits_TheRoomStillPassesToTheOwner()
    {
        await TerminateWhileTheAccountIsBeingDeletedAsync(removalWaitsBefore: false);
    }

    /// <remarks>
    /// The deletion finds a removal that <c>remove/start</c> queued and queues no other one: that removal is now the only
    /// one the data of the account gets.
    /// </remarks>
    [Fact]
    public async Task TerminateRemove_TheDeletionTookOverAWaitingRemoval_TheRoomStillPassesToTheOwner()
    {
        await TerminateWhileTheAccountIsBeingDeletedAsync(removalWaitsBefore: true);
    }

    /// <remarks>
    /// The other side of the rule: the account still exists, so its removal can be cancelled and queued again.
    /// </remarks>
    [Fact]
    public async Task TerminateRemove_AccountExistsAndItsRemovalWaits_TheRoomStaysWithTheAccount()
    {
        var ct = TestContext.Current.CancellationToken;
        var blocking = await CreateBlockingActorsAsync();

        var (target, targetRoom) = await CreateActorWithRoomAndFileAsync(EmployeeType.RoomAdmin, "Autotest Waiting Room", "Autotest Waiting File");

        foreach (var actor in blocking.Select(b => b.Actor).Append(target))
        {
            await TerminateUser(actor);
        }

        await _peopleClient.Authenticate(Owner);

        await using (var connection = await Fixture.OpenDatabaseAsync(ct))
        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            await HoldEveryRemovalThreadAsync(connection, transaction, blocking);

            await _userDataApi.StartRemoveAsync(new TerminateRequestDto(target.Id), ct);

            var waiting = await ProgressAsync(target);
            waiting.Should().NotBeNull("premise: the removal of the disabled account is queued");
            waiting.Percentage.Should().Be(0, "premise: the removal of the disabled account waits");
            waiting.IsCompleted.Should().BeFalse();

            await _userDataApi.TerminateRemoveAsync(new TerminateRequestDto(target.Id), ct);

            (await ProgressAsync(target)).Should().BeNull("the removal is cancelled");

            await transaction.RollbackAsync(ct);
        }

        var ownerId = await RoomCreatorAsync(targetRoom.Id);
        ownerId.Should().Be(target.Id, "the removal was cancelled before it started, so the room stays with its owner");
    }

    private async Task TerminateWhileTheAccountIsBeingDeletedAsync(bool removalWaitsBefore)
    {
        var ct = TestContext.Current.CancellationToken;
        var blocking = await CreateBlockingActorsAsync();

        var (target, targetRoom) = await CreateActorWithRoomAndFileAsync(EmployeeType.RoomAdmin, "Autotest Waiting Room", "Autotest Waiting File");

        foreach (var actor in blocking.Select(b => b.Actor).Append(target))
        {
            await TerminateUser(actor);
        }

        await _peopleClient.Authenticate(Owner);

        Task deletion;

        await using (var connection = await Fixture.OpenDatabaseAsync(ct))
        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            await HoldEveryRemovalThreadAsync(connection, transaction, blocking);

            if (removalWaitsBefore)
            {
                await _userDataApi.StartRemoveAsync(new TerminateRequestDto(target.Id), ct);
                (await ProgressAsync(target)).Should().NotBeNull("premise: a removal waits before the account is deleted");
            }

            await HoldAccountRowAsync(connection, transaction, target);

            deletion = _profilesApi.DeleteMemberAsync(target.Id.ToString(), ct);

            (await WaitForDeletionAtTheAccountRowAsync()).Should().BeTrue("premise: the deletion has its removal and waits for the account row");

            var waiting = await ProgressAsync(target);
            waiting.Should().NotBeNull("premise: the removal of the account that is being deleted is queued");
            waiting.Percentage.Should().Be(0, "premise: the removal of the account that is being deleted waits");
            waiting.IsCompleted.Should().BeFalse();

            await _userDataApi.TerminateRemoveAsync(new TerminateRequestDto(target.Id), ct);

            deletion.IsCompleted.Should().BeFalse("premise: the account row was still there when the terminate was answered");

            await transaction.RollbackAsync(ct);
        }

        await deletion;

        var ownerId = await RoomCreatorAsync(targetRoom.Id);
        ownerId.Should().Be(Owner.Id, "the account is deleted, so its rooms have to pass to whoever deleted it");
    }

    private async Task<List<(User Actor, FolderDto Room)>> CreateBlockingActorsAsync()
    {
        var blocking = new List<(User Actor, FolderDto Room)>();

        for (var i = 0; i < RemovalThreads; i++)
        {
            blocking.Add(await CreateActorWithRoomAndFileAsync(EmployeeType.RoomAdmin, $"Autotest Blocking Room {i}", "Autotest Blocking File"));
        }

        return blocking;
    }

    /// <summary>
    /// Starts the removals of the blocking accounts and returns once each has a thread. They hold it until
    /// <paramref name="transaction"/>, which keeps the rows of their rooms, ends.
    /// </summary>
    private async Task HoldEveryRemovalThreadAsync(MySqlConnection connection, MySqlTransaction transaction, List<(User Actor, FolderDto Room)> blocking)
    {
        var ct = TestContext.Current.CancellationToken;

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = $"SELECT id FROM files_folder WHERE id IN ({string.Join(',', blocking.Select(b => b.Room.Id))}) FOR UPDATE";
            await command.ExecuteNonQueryAsync(ct);
        }

        foreach (var (actor, _) in blocking)
        {
            await _userDataApi.StartRemoveAsync(new TerminateRequestDto(actor.Id), ct);
        }

        foreach (var (actor, _) in blocking)
        {
            var held = await PollUntilAsync(() => ProgressAsync(actor), p => p is { Percentage: > 0 });
            held.IsCompleted.Should().BeFalse("premise: the removal holds its thread");
            held.Percentage.Should().BeGreaterThan(0, "premise: the removal has its thread");
        }
    }

    /// <summary>Keeps the row of the account until <paramref name="transaction"/> ends: it can be read, not changed.</summary>
    private static async Task HoldAccountRowAsync(MySqlConnection connection, MySqlTransaction transaction, User user)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT id FROM core_user WHERE id = @id FOR UPDATE";
        command.Parameters.AddWithValue("@id", user.Id.ToString());

        (await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)).Should().NotBeNull("premise: the account has a row to hold");
    }

    /// <summary>
    /// Polls until a statement on <c>core_user</c> waits for a row lock or 30 seconds pass; returns whether one does. The
    /// deletion changes that table after it has queued the removal, and no call tells how far it has got.
    /// </summary>
    private async Task<bool> WaitForDeletionAtTheAccountRowAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var deadline = DateTime.UtcNow.AddSeconds(30);

        await using var connection = await Fixture.OpenDatabaseAsync(ct);

        while (true)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM information_schema.innodb_trx WHERE trx_state = 'LOCK WAIT' AND trx_query LIKE '%core_user%'";
            var waits = Convert.ToInt64(await command.ExecuteScalarAsync(ct)) > 0;

            if (waits || DateTime.UtcNow >= deadline)
            {
                return waits;
            }

            await Task.Delay(200, ct);
        }
    }

    private async Task<TaskProgressResponseDto> ProgressAsync(User user)
    {
        return (await _userDataApi.GetRemoveProgressAsync(user.Id, TestContext.Current.CancellationToken)).Response;
    }

    /// <summary>Polls the owner of the room until it is the portal owner or 30 seconds pass; returns the last one read.</summary>
    private async Task<Guid> RoomCreatorAsync(int roomId)
    {
        var ct = TestContext.Current.CancellationToken;
        var deadline = DateTime.UtcNow.AddSeconds(30);

        // The API resolves a deleted account to a placeholder, so the stored owner is read.
        await using var connection = await Fixture.OpenDatabaseAsync(ct);

        while (true)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT create_by FROM files_folder WHERE id = {roomId}";
            var creator = Guid.Parse((await command.ExecuteScalarAsync(ct))!.ToString()!);

            if (creator == Owner.Id || DateTime.UtcNow >= deadline)
            {
                return creator;
            }

            await Task.Delay(500, ct);
        }
    }
}
