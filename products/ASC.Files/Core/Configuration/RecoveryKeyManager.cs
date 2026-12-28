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


namespace ASC.Web.Files.Classes;

/// <summary>
/// Creates the recovery key of the portal and reads it. The key exists on a self-hosted installation only.
/// </summary>
[Scope]
public class RecoveryKeyManager(
    SettingsManager settingsManager,
    TenantManager tenantManager,
    AuthContext authContext,
    CoreBaseSettings coreBaseSettings,
    UserManager userManager,
    EFUserService storedUserService,
    DbTenantService storedTenantService,
    IDaoFactory daoFactory,
    IDistributedLockProvider distributedLockProvider,
    QuotaSocketManager quotaSocketManager,
    MessageService messageService,
    PrivateRoomsGate privateRoomsGate,
    FileSecurity fileSecurity,
    EncryptionLoginProvider encryptionLoginProvider,
    BruteForceLoginManager bruteForceLoginManager,
    NotifyClient notifyClient,
    RecoveryKeyDeletionDelay deletionDelay,
    ILogger<RecoveryKeyManager> logger)
{
    /// <summary>The size of the public key in bytes.</summary>
    public const int PublicKeySize = 32;

    /// <summary>The size of a wrap for the key in bytes: format version 3.</summary>
    public const int WrapSize = 102;

    /// <summary>The format version of a wrap for the key, its fifth byte.</summary>
    public const byte WrapVersion = 3;

    /// <summary>Where the maker's id starts in a wrap, 16 bytes in the byte order of the UUID's text form.</summary>
    public const int WrapMakerOffset = 38;

    /// <summary>Where the text of <see cref="SenderTextOf"/> starts in the base64 of a file key.</summary>
    public const int SenderTextStart = 52;

    /// <summary>The length of the text of <see cref="SenderTextOf"/>.</summary>
    public const int SenderTextLength = 20;

    /// <summary>The largest pin record of a user in bytes.</summary>
    public const int PinMaxSize = 1024;

    private static readonly BigInteger _fieldPrime = BigInteger.Pow(2, 255) - 19;

    /// <summary>
    /// The u-coordinates of the points of small order of Curve25519 and its twist: 0, 1, p - 1 and the two points of
    /// order 8.
    /// </summary>
    private static readonly FrozenSet<BigInteger> _smallOrderPoints = new[]
    {
        BigInteger.Zero,
        BigInteger.One,
        _fieldPrime - 1,
        BigInteger.Parse("325606250916557431795983626356110631294008115727848805560023387167927233504", CultureInfo.InvariantCulture),
        BigInteger.Parse("39382357235489614581723060781553021112529911719440698176882885853963445705823", CultureInfo.InvariantCulture)
    }.ToFrozenSet();

    /// <summary>
    /// The recovery key of the portal, or null when it has none or the installation is not self-hosted.
    /// </summary>
    public async Task<RecoveryKeySettings> GetAsync()
    {
        if (!coreBaseSettings.Standalone)
        {
            return null;
        }

        var key = await settingsManager.LoadAsync<RecoveryKeySettings>();

        return key.Id == Guid.Empty ? null : key;
    }

    /// <summary>
    /// The recovery key as stored, read past the cache, or null as with <see cref="GetAsync"/>: for the decisions that
    /// must see a key another instance stored a moment ago.
    /// </summary>
    public Task<RecoveryKeySettings> ReadAsync() => RecoveryKeySettings.ReadStoredAsync(settingsManager, coreBaseSettings);

    /// <summary>The ids of the recovery key and of the former ones, see <see cref="RecoveryKeySettings.ReadReservedIdsAsync"/>.</summary>
    public Task<HashSet<Guid>> ReadReservedIdsAsync() => RecoveryKeySettings.ReadReservedIdsAsync(settingsManager, coreBaseSettings);

    public async Task<RecoveryKeySettings> CreateAsync(string publicKey, string passwordHash)
    {
        await DemandManagerAsync();
        DemandPublicKey(publicKey);
        await DemandPasswordAsync(passwordHash);

        return await RunLockedAsync(async () =>
        {
            await DemandManagerAsync();

            // Read past the cache: another instance may have created the key a moment ago, and the settings store has
            // no conditional save, so this read under the lock is what keeps a portal at one key.
            var stored = await RecoveryKeySettings.ReadRecordAsync(settingsManager, coreBaseSettings);
            if (stored.Id != Guid.Empty)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The portal already has a recovery key");
            }

            return (await SaveNewAsync(publicKey, stored.FormerKeys), true);
        }, async key =>
        {
            await RecordAsync(MessageAction.RecoveryKeyCreated, MessageTarget.Create(key.Id), [key.Id.ToString()]);
            await QueueLettersAsync(notifyClient.SendRecoveryKeyChangedAsync<RecoveryKeyCreatedNotifyAction>);
            await AnnounceAsync(key);
        });
    }

    /// <summary>
    /// Replaces the key <paramref name="keyId"/> with one made from <paramref name="publicKey"/> under a new id. No
    /// <paramref name="keyId"/> is 400 before the password. One that is not the key stored under the lock is 409, so a caller
    /// who saw an older key does not replace the one that came after it. The wraps of the current key stay
    /// under its id until <see cref="DeleteFormerWrapsAsync"/>; while one is stored for the key replaced before, the call is
    /// refused with 409, so at most two keys have wraps. The same public key returns the current key and changes nothing,
    /// whatever key <paramref name="keyId"/> names: in a repeated call it is the former one. A
    /// disabled key is never replaced. The check and the save hold the lock under which
    /// <see cref="StoreWrapIfCurrentAsync"/> stores a wrap, so none is stored under the former id afterwards.
    /// <paramref name="phraseMayBeKnown"/> is kept with the former key.
    /// </summary>
    public async Task<RecoveryKeySettings> ReplaceAsync(Guid? keyId, string publicKey, string passwordHash, bool phraseMayBeKnown)
    {
        await DemandManagerAsync();

        if (keyId is not { } id || id == Guid.Empty)
        {
            throw new ArgumentException(null, nameof(keyId));
        }

        DemandPublicKey(publicKey);
        await DemandPasswordAsync(passwordHash);

        RecoveryKeySettings former = null;

        return await RunLockedAsync(async () =>
        {
            await DemandManagerAsync();

            var current = await ReadAsync() ?? throw new ItemNotFoundException("The portal has no recovery key");

            if (current.State != RecoveryKeyState.Active)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The recovery key is disabled");
            }

            // A caller whose first answer was lost repeats the call: it gets the key it made, not a refusal.
            if (current.PublicKey == publicKey)
            {
                return (current, false);
            }

            if (current.Id != id)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The id is not the id of the current recovery key");
            }

            await DemandNoOpenChangeAsync(current);
            former = current;

            return (await SaveNewAsync(publicKey, current.FormerKeysWithThis(RecoveryKeyRetirement.Replaced, phraseMayBeKnown)), true);
        }, async key =>
        {
            await RecordAsync(MessageAction.RecoveryKeyReplaced, MessageTarget.Create(key.Id), [former.Id.ToString(), key.Id.ToString(), phraseMayBeKnown ? "true" : "false"]);
            await QueueLettersAsync(notifyClient.SendRecoveryKeyChangedAsync<RecoveryKeyReplacedNotifyAction>);
            await AnnounceAsync(key);
        });
    }

    /// <summary>
    /// The former key of a change that is not finished: the last one of <paramref name="key"/> while a wrap for it is
    /// stored, also of a file outside the private rooms; otherwise null.
    /// </summary>
    public async Task<FormerRecoveryKey> GetOpenChangeAsync(RecoveryKeySettings key)
    {
        return key.FormerKeys is [.., var former] && await daoFactory.GetFileDao<int>().HasFileKeysAsync(former.Id) ? former : null;
    }

    /// <summary>The id of the last former key, with or without wraps; empty, which no wrap has, on a portal without one.</summary>
    private static Guid FormerIdOf(RecoveryKeySettings key)
    {
        return key.FormerKeys is [.., var former] ? former.Id : Guid.Empty;
    }

    private async Task DemandNoOpenChangeAsync(RecoveryKeySettings key)
    {
        if (await GetOpenChangeAsync(key) != null)
        {
            throw new CustomHttpException(HttpStatusCode.Conflict, "A file has a wrap for the former recovery key");
        }
    }

    /// <summary>
    /// Stores a wrap for the key <paramref name="keyId"/> with <paramref name="store"/> under the lock of the replacement,
    /// if that key is still the active key of the portal as stored. Returns what <paramref name="store"/> returned, or null
    /// when the key is another one now: a replacement comes after the wrap, or came first.
    /// </summary>
    public async Task<bool?> StoreWrapIfCurrentAsync(Guid keyId, Func<Task<bool>> store)
    {
        await using var wraps = OpenWraps();

        return await wraps.StoreAsync(keyId, store);
    }

    /// <summary>
    /// The same for several wraps of one call. The lock is kept between the wraps up to <see cref="RecoveryKeyWraps.HoldLimit"/>
    /// and is released when the result is disposed.
    /// </summary>
    public RecoveryKeyWraps OpenWraps()
    {
        return new RecoveryKeyWraps(() => distributedLockProvider.TryAcquireFairLockAsync(LockKey()), ReadAsync, logger.WarningRecoveryKeyLockReleaseFailed);
    }

    /// <summary>
    /// How many encrypted files of the private rooms of the portal have a wrap for the key, over every private room, and
    /// the page of rooms with files without one, in ascending order of the room id; after the checks of
    /// <see cref="DemandRecoveryKeyAsync"/>. It names a room the caller is not a member of by its title and opens nothing
    /// of it.
    /// </summary>
    public async Task<RecoveryKeyCoverage> GetCoverageAsync(int startIndex, int count)
    {
        var key = await DemandRecoveryKeyAsync();

        var (totals, rooms) = await daoFactory.GetFileDao<int>().GetUncoveredRoomsPageAsync(key.Id, FormerIdOf(key), key.VerifiedOn, startIndex, count);

        if (rooms.Count > 0)
        {
            var accounts = (await userManager.GetUsersAsync(EmployeeStatus.All)).Select(u => u.Id).ToHashSet();
            rooms.ForEach(r => r.OwnerRemoved = !accounts.Contains(r.OwnerId));
        }

        return new RecoveryKeyCoverage
        {
            TotalFiles = totals.TotalFiles,
            UncoveredFiles = totals.UncoveredFiles,
            UncheckedFiles = totals.UncheckedFiles,
            FormerKeyFiles = totals.FormerKeyFiles,
            Rooms = rooms,
            VerifiedOn = key.VerifiedOn
        };
    }

    /// <summary>
    /// The listed users who are recovery administrators now, read past the cache. For the portal owner and the
    /// recovery administrators, with or without a key.
    /// </summary>
    public async Task<RecoveryAdminsList> GetAdminsAsync()
    {
        DemandStandalone();

        var ownerId = await StoredOwnerIdAsync();
        var stored = await ReadAdminsAsync();
        var current = RecoveryAdmins.Current(stored, ownerId, (await StoredActiveAdminsAsync(stored)).Contains);
        var callerId = authContext.CurrentAccount.ID;

        if (callerId != ownerId && !current.Contains(callerId))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        if (current.Count != stored.Count)
        {
            try
            {
                await PruneAdminsAsync();
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.WarningRecoveryAdminsPruneFailed(exception);
            }
        }

        return new RecoveryAdminsList(ownerId, current);
    }

    /// <summary>
    /// The background pass over the stored list: takes out the ids that are no recovery administrators now, whether or not
    /// the event of the change arrived. Takes the lock only when there is such an id.
    /// </summary>
    public async Task RunAdminsPassAsync()
    {
        var ownerId = await StoredOwnerIdAsync();
        var stored = await ReadAdminsAsync();

        if (RecoveryAdmins.Current(stored, ownerId, (await StoredActiveAdminsAsync(stored)).Contains).Count != stored.Count)
        {
            await PruneAdminsAsync();
        }
    }

    /// <summary>
    /// Removal is final: an id that is no recovery administrator now leaves the stored list, so a later promotion does not
    /// bring it back. Decided under the lock on what is read there; after a failure the next read or pass tries again.
    /// </summary>
    private Task PruneAdminsAsync()
    {
        return RunLockedAsync(async () =>
        {
            var ownerId = await StoredOwnerIdAsync();
            var latest = await ReadAdminsAsync();
            var kept = RecoveryAdmins.Current(latest, ownerId, (await StoredActiveAdminsAsync(latest)).Contains);

            return ((ownerId, latest), kept.Count != latest.Count && await SaveAdminsAsync(kept));
        }, list => AnnounceAdminsAsync([list.ownerId, .. list.latest]));
    }

    /// <summary>
    /// Whether the caller is a listed active DocSpace admin on a self-hosted installation, the portal owner left out. The
    /// list is read from the cache, as for <see cref="IsRecoveryAdminAsync"/>.
    /// </summary>
    public async Task<bool> IsListedAdminAsync()
    {
        if (!coreBaseSettings.Standalone || authContext.CurrentAccount.ID == tenantManager.GetCurrentTenant().OwnerId)
        {
            return false;
        }

        return await IsRecoveryAdminAsync();
    }

    /// <summary>
    /// Whether the caller is a recovery administrator: the portal owner, or a listed active DocSpace admin. The list is
    /// read from the cache, as the key is read for the file settings.
    /// </summary>
    public async Task<bool> IsRecoveryAdminAsync()
    {
        var callerId = authContext.CurrentAccount.ID;
        var ownerId = tenantManager.GetCurrentTenant().OwnerId;
        if (callerId == ownerId)
        {
            return true;
        }

        var stored = (await settingsManager.LoadAsync<RecoveryKeyAdminsSettings>()).UserIds ?? [];

        return stored.Contains(callerId) && RecoveryAdmins.Is(callerId, ownerId, stored, (await ActiveAdminsAsync()).Contains);
    }

    /// <summary>
    /// The checks of every recovery route, in this order: self-hosted (403), the caller a recovery administrator as
    /// stored (403), the private rooms app on (404), an active recovery key (404), <paramref name="userId"/> an active
    /// account (404). With <paramref name="roomId"/>: a room (404), a private one (400), archived or not, and one
    /// the user reads (403), whatever link the request came on. The caller's own rights in the room are not asked.
    /// </summary>
    public async Task<(UserInfo User, RecoveryKeySettings Key, Folder<int> Room)> DemandRecoveryAsync(Guid userId, int? roomId = null)
    {
        var key = await DemandRecoveryKeyAsync();

        var user = await userManager.GetUsersAsync(userId);
        if (user.Id != userId || user.Removed || user.Status != EmployeeStatus.Active)
        {
            throw new ItemNotFoundException("The user is not an active user");
        }

        if (roomId == null)
        {
            return (user, key, null);
        }

        var room = await DemandRecoveryRoomAsync(roomId.Value);
        if (!await ReadsRoomAsync(room, userId))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        return (user, key, room);
    }

    private async Task<bool> ReadsRoomAsync(Folder<int> room, Guid userId)
    {
        return await fileSecurity.CanReadByOwnAccessAsync([room], userId).AnyAsync(r => r.Item2);
    }

    /// <summary>
    /// The checks of every route of the recovery key up to the key: self-hosted (403), a recovery administrator (403), the
    /// private rooms app (404) and an active key (404). The caller's own rights in a room are never asked.
    /// </summary>
    public async Task<RecoveryKeySettings> DemandRecoveryKeyAsync()
    {
        await DemandManagerAsync();

        if (!await privateRoomsGate.IsEnabledAsync())
        {
            throw new ItemNotFoundException("The end-to-end encrypted rooms app is turned off");
        }

        if (await ReadAsync() is not { State: RecoveryKeyState.Active } key)
        {
            throw new ItemNotFoundException("The portal has no active recovery key");
        }

        return key;
    }

    /// <summary>
    /// The room of a route of the recovery key: a room (404), a private one (400), and in the archive only
    /// with <paramref name="allowArchived"/> (403).
    /// </summary>
    public async Task<Folder<int>> DemandRecoveryRoomAsync(int roomId, bool allowArchived = true)
    {
        var room = await daoFactory.GetFolderDao<int>().GetFolderAsync(roomId);
        if (room is not { IsRoom: true })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!room.SettingsPrivate)
        {
            throw new ArgumentException(null, nameof(roomId));
        }

        if (room.RootFolderType == FolderType.Archive && !allowArchived)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        return room;
    }

    /// <summary>
    /// One page of every private room of the portal, archived ones and ones without files included, after
    /// <paramref name="afterRoomId"/> in ascending order of the room id, with the state of the owner's account and the
    /// files without a wrap; after the checks of <see cref="DemandRecoveryKeyAsync"/>. The caller need not be a member.
    /// </summary>
    public async Task<RecoveryKeyRoomsPage> GetRecoveryKeyRoomsAsync(int afterRoomId, int count)
    {
        var key = await DemandRecoveryKeyAsync();
        var readOn = DateTime.UtcNow;

        var (total, rooms) = await daoFactory.GetFileDao<int>().GetPrivateRoomsCoveragePageAsync(key.Id, FormerIdOf(key), key.VerifiedOn, afterRoomId, count + 1);
        var page = rooms.Count > count ? rooms[..count] : rooms;

        if (page.Count > 0)
        {
            var accounts = (await userManager.GetUsersAsync(EmployeeStatus.All)).ToDictionary(u => u.Id);
            foreach (var room in page)
            {
                room.OwnerRemoved = !accounts.TryGetValue(room.OwnerId, out var owner);
                room.OwnerDisabled = owner?.Status == EmployeeStatus.Terminated;
            }
        }

        return new RecoveryKeyRoomsPage(total, rooms.Count > count, page, key.VerifiedOn, readOn);
    }

    /// <summary>
    /// One page of the private rooms, archived ones included, that <paramref name="userId"/> reads and that have files to
    /// recover for the user, in ascending order of the room id; after the checks of <see cref="DemandRecoveryAsync"/>.
    /// </summary>
    public async Task<RecoveryRoomsPage> GetRecoveryRoomsAsync(Guid userId, int startIndex, int count)
    {
        var (_, key, _) = await DemandRecoveryAsync(userId);

        var fileDao = daoFactory.GetFileDao<int>();
        // shortcut: every private room is read with its counts and paged here; move the paging into the query when a
        // portal has far more private rooms than the stand had.
        var rooms = (await fileDao.GetRecoveryRoomsAsync(userId, await CurrentKeyIdsAsync(userId), FormerSendersOf(key), key.Id)).Where(r => r.FilesToRecover > 0).ToList();
        if (rooms.Count == 0)
        {
            return new RecoveryRoomsPage([]);
        }

        var folders = await daoFactory.GetFolderDao<int>().GetFoldersAsync(rooms.Select(r => r.RoomId)).ToListAsync();
        var readable = await fileSecurity.CanReadByOwnAccessAsync(folders, userId).Where(r => r.Item2).Select(r => r.Item1.Id).ToHashSetAsync();

        return new RecoveryRoomsPage([.. rooms.Where(r => readable.Contains(r.RoomId)).Skip(startIndex).Take(count)]);
    }

    /// <summary>
    /// One page of the files of the room that need recovery for <paramref name="userId"/> and hold a wrap for the
    /// recovery key, after <paramref name="afterFileId"/>, ascending, and whether more follow; after the checks of
    /// <see cref="DemandRecoveryAsync"/>.
    /// </summary>
    public async Task<RecoveryFilesPage> GetRecoveryFilesAsync(Guid userId, int roomId, int afterFileId, int count)
    {
        var (_, key, room) = await DemandRecoveryAsync(userId, roomId);

        var ids = await daoFactory.GetFileDao<int>().GetRecoveryFilesAsync(room.Id, userId, await CurrentKeyIdsAsync(userId), FormerSendersOf(key), key.Id, afterFileId, count + 1);

        return new RecoveryFilesPage(ids.Count > count ? ids[..count] : ids, ids.Count > count);
    }

    /// <summary>
    /// Whether the room has a file to recover for <paramref name="userId"/> that holds a wrap for <paramref name="key"/>
    /// or for its former key: the query of <see cref="GetRecoveryFilesAsync"/>, read for one row, with no check of
    /// the caller. A key issued with a former recovery key counts here: the user holds it for a current pair. A user without
    /// a key set has every such file to recover; a key set that cannot be read is 409.
    /// </summary>
    public async Task<bool> HasRecoverableFilesAsync(int roomId, Guid userId, RecoveryKeySettings key)
    {
        var keyIds = await CurrentKeyIdsAsync(userId);

        return await HasWrappedAsync(key.Id) || await HasWrappedAsync(FormerIdOf(key));

        async Task<bool> HasWrappedAsync(Guid id) =>
            (await daoFactory.GetFileDao<int>().GetRecoveryFilesAsync(roomId, userId, keyIds, [], id, 0, 1)).Count != 0;
    }

    /// <summary>
    /// The audit event of an owner assigned to <paramref name="roomId"/> by the caller, stored in the call; one that was
    /// not stored is logged.
    /// </summary>
    public Task RecordRoomOwnerAssignedAsync(int roomId, Guid formerOwnerId, Guid ownerId)
    {
        return RecordAsync(MessageAction.RecoveryKeyRoomOwnerAssigned, MessageTarget.Create(roomId),
            [roomId.ToString(CultureInfo.InvariantCulture), formerOwnerId.ToString(), ownerId.ToString()]);
    }

    /// <summary>
    /// One page of the wraps of the key <paramref name="keyId"/> names (see <see cref="ServedKeyAsync"/>) of the encrypted
    /// current files of the room, at any depth, after <paramref name="afterFileId"/>, ascending, each with its maker, and
    /// whether more follow; after the checks of <see cref="DemandRecoveryKeyAsync"/> and
    /// <see cref="DemandRecoveryRoomAsync"/>. A page that holds a wrap is recorded in the audit trail before the answer.
    /// </summary>
    public async Task<RecoveryKeyRoomWrapsPage> GetRoomWrapsAsync(int roomId, int afterFileId, int count, Guid? keyId = null)
    {
        var key = await DemandRecoveryKeyAsync();
        var (servedId, exceptId) = await ServedKeyAsync(key, keyId);
        var room = await DemandRecoveryRoomAsync(roomId);

        var wraps = daoFactory.GetFileDao<int>() is FileDao fileDao
            ? await fileDao.GetRoomRecoveryWrapsAsync(room.Id, servedId, afterFileId, count + 1, exceptId)
            : [];
        var page = wraps.Count > count ? wraps[..count] : wraps;

        var answer = new RecoveryKeyRoomWrapsPage([.. page.Select(w => new RecoveryKeyRoomWrap(w.FileId, w.PrivateKeyEnc, MakerOf(w.PrivateKeyEnc)))], wraps.Count > count);

        return await RecoveryAudit.AfterStoredAsync(() => RecordRoomFilesAsync(MessageAction.RecoveryKeyRoomWrapsRead, room.Id, page.Select(w => w.FileId), servedId), answer);
    }

    /// <summary>
    /// The id of the maker inside a stored wrap, which the write checked with <see cref="IsWrapOf"/>; empty for a value
    /// that is not a wrap of the current format.
    /// </summary>
    public static Guid MakerOf(string wrap)
    {
        return CanonicalBase64.TryDecode(wrap, WrapSize, WrapSize, out var bytes) && bytes[4] == WrapVersion
            ? new Guid(bytes.AsSpan(WrapMakerOffset, 16), bigEndian: true)
            : Guid.Empty;
    }

    /// <summary>
    /// Stores <paramref name="startedOn"/>, the UTC time a finished verification of the key <paramref name="keyId"/> began,
    /// and returns the key with it; after the checks of <see cref="DemandRecoveryKeyAsync"/>. No time, or one later than
    /// the server's, is 400. A later stored time stays, so a wrap stored after it is still unchecked.
    /// </summary>
    public async Task<RecoveryKeySettings> SetVerifiedAsync(Guid? keyId, DateTime? startedOn)
    {
        await DemandRecoveryKeyAsync();

        // A value that is no date is read as the first moment there is.
        if (startedOn is not { } began || began == DateTime.MinValue || began > DateTime.UtcNow)
        {
            throw new ArgumentException(null, nameof(startedOn));
        }

        return await SetTimeAsync(keyId, key => key.VerifiedOn >= began ? key : key with { VerifiedOn = began }, MessageAction.RecoveryKeyVerified);
    }

    /// <summary>
    /// Stores the server's UTC time as the time the recovery phrase of the active key <paramref name="keyId"/>, its 24
    /// words, was confirmed: for the portal owner or a recovery administrator. It is their word: nothing is decided by it.
    /// </summary>
    public async Task<RecoveryKeySettings> SetPhraseConfirmedAsync(Guid? keyId)
    {
        await DemandManagerAsync();

        if (await ReadAsync() is not { State: RecoveryKeyState.Active })
        {
            throw new ItemNotFoundException("The portal has no active recovery key");
        }

        return await SetTimeAsync(keyId, key => key with { PhraseConfirmedOn = DateTime.UtcNow }, MessageAction.RecoveryKeyPhraseConfirmed);
    }

    /// <summary>
    /// A time <paramref name="change"/> puts into the record of the key <paramref name="keyId"/>. No id is 400. Under the
    /// lock of the key, an id that is not the id of the active key as stored is 409 and stores nothing. A stored time is
    /// recorded once, with the id of the key, and announced as a change of the key, so open summaries read it again. A
    /// <paramref name="change"/> that returns the record it was given stores, records and announces nothing.
    /// </summary>
    private async Task<RecoveryKeySettings> SetTimeAsync(Guid? keyId, Func<RecoveryKeySettings, RecoveryKeySettings> change, MessageAction action)
    {
        if (keyId is not { } id || id == Guid.Empty)
        {
            throw new ArgumentException(null, nameof(keyId));
        }

        return await RunLockedAsync(async () =>
        {
            await DemandManagerAsync();

            if (await ReadAsync() is not { State: RecoveryKeyState.Active } current || current.Id != id)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The id is not the id of the current recovery key");
            }

            var changed = change(current);
            if (ReferenceEquals(changed, current))
            {
                return (current, false);
            }

            if (!await settingsManager.SaveAsync(changed))
            {
                throw new Exception("The time could not be saved in the recovery key.");
            }

            return (changed, true);
        }, async key =>
        {
            await RecordAsync(action, MessageTarget.Create(key.Id), [key.Id.ToString()]);
            await AnnounceAsync(key);
        });
    }

    /// <summary>
    /// Disables the active key <paramref name="keyId"/>: for the portal owner or a recovery administrator with their own
    /// password, and not while a wrap of the former key is stored. The key keeps its wraps until <see cref="RecoveryKeyDeletionDelay"/> has passed. The lock is the one under which
    /// <see cref="StoreWrapIfCurrentAsync"/> stores a wrap, so none is stored once this returned.
    /// </summary>
    public async Task<RecoveryKeySettings> DisableAsync(Guid? keyId, string passwordHash)
    {
        await DemandManagerAsync();

        return await ChangeKeyAsync(keyId, passwordHash, DemandManagerAsync, async current =>
        {
            if (current.State != RecoveryKeyState.Active)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The recovery key is already disabled");
            }

            await DemandNoOpenChangeAsync(current);

            var now = DateTime.UtcNow;

            return current with { State = RecoveryKeyState.Disabled, DisabledBy = authContext.CurrentAccount.ID, DisabledOn = now, DeletesOn = now + deletionDelay.Value, DeletionNoticeOn = null };
        }, MessageAction.RecoveryKeyDisabled,
            (key, _) => QueueLettersAsync((recipientId, callerId) => notifyClient.SendRecoveryKeyDisabledAsync(recipientId, key.DeletesOn.Value, callerId)));
    }

    /// <summary>
    /// Queues the letter to <paramref name="userId"/>, who became the owner of the portal, that it has a recovery key; none
    /// without a key, for a key whose date of deletion has come, on an installation that is not self-hosted, or to a user
    /// who is no longer the owner. The owner is read past the cache, which may hold the one from before the change.
    /// </summary>
    public async Task TellNewOwnerAsync(Guid userId)
    {
        if (await ReadAsync() is { } key && !key.IsDeletionDue(DateTime.UtcNow)
            && (await storedTenantService.GetTenantAsync(tenantManager.GetCurrentTenantId()))?.OwnerId == userId)
        {
            await notifyClient.SendRecoveryKeyExistsAsync(userId, key.DeletesOn);
        }
    }

    /// <summary>
    /// Tells the clients of the former and the new owner of the portal, and of the users on the stored list, that who may use
    /// the recovery key changed, and takes the new owner out of that list, so that they are no recovery administrator once
    /// they stop being the owner. A failure is logged. Does nothing on an installation that is not self-hosted.
    /// </summary>
    public async Task AnnounceOwnerChangedAsync(Guid formerOwnerId, Guid ownerId)
    {
        if (!coreBaseSettings.Standalone)
        {
            return;
        }

        List<Guid> admins = [];
        try
        {
            admins = await ReadAdminsAsync();
        }
        catch (Exception exception)
        {
            logger.WarningRecoveryKeyAdminsSocketFailed(exception);
        }

        await AnnounceAdminsAsync([formerOwnerId, ownerId, .. admins]);

        try
        {
            await DropAdminAsync(ownerId);
        }
        catch (Exception exception)
        {
            logger.WarningRecoveryAdminsPruneFailed(exception);
        }
    }

    /// <summary>
    /// A change of the state of the key <paramref name="keyId"/> with the checks of <see cref="RunOnKeyAsync"/>. A stored
    /// change is recorded and announced, and <paramref name="letter"/> gets it with the id of the caller.
    /// </summary>
    private Task<RecoveryKeySettings> ChangeKeyAsync(Guid? keyId, string passwordHash, Func<Task> demandRole, Func<RecoveryKeySettings, Task<RecoveryKeySettings>> change, MessageAction action, Func<RecoveryKeySettings, Guid, Task> letter = null)
    {
        return RunOnKeyAsync(keyId, passwordHash, demandRole, async current =>
        {
            var changed = await change(current);
            await SaveStateAsync(changed);

            return changed;
        }, async key =>
        {
            await RecordAsync(action, MessageTarget.Create(key.Id), [key.Id.ToString()]);
            if (letter != null)
            {
                await QueueLetterAsync(callerId => letter(key, callerId));
            }

            await AnnounceAsync(key);
        });
    }

    /// <summary>
    /// Runs <paramref name="change"/> on the key <paramref name="keyId"/> after the check of the caller's role: a missing id
    /// (400), the password (see <see cref="DemandPasswordAsync"/>), then under the lock of the key the role again, no key
    /// (404), another key (409) and the refusals of <paramref name="change"/>.
    /// </summary>
    private async Task<T> RunOnKeyAsync<T>(Guid? keyId, string passwordHash, Func<Task> demandRole, Func<RecoveryKeySettings, Task<T>> change, Func<T, Task> afterChange)
    {
        if (keyId is not { } id || id == Guid.Empty)
        {
            throw new ArgumentException(null, nameof(keyId));
        }

        await DemandPasswordAsync(passwordHash);

        return await RunLockedAsync(async () =>
        {
            await demandRole();

            var current = await ReadAsync() ?? throw new ItemNotFoundException("The portal has no recovery key");
            if (current.Id != id)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The id is not the id of the current recovery key");
            }

            return (await change(current), true);
        }, afterChange);
    }

    private async Task SaveStateAsync(RecoveryKeySettings key)
    {
        if (!await settingsManager.SaveAsync(key))
        {
            throw new Exception("The state of the recovery key could not be saved.");
        }
    }

    /// <summary>
    /// Makes the disabled key <paramref name="keyId"/> active again with the wraps it has: for the portal owner with their
    /// own password. From the date of its deletion on nobody can, so a key whose deletion broke off stays disabled.
    /// </summary>
    public async Task<RecoveryKeySettings> EnableAsync(Guid? keyId, string passwordHash)
    {
        await DemandOwnerAsync();

        return await ChangeKeyAsync(keyId, passwordHash, DemandOwnerAsync, current =>
        {
            if (current.State != RecoveryKeyState.Disabled)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The recovery key is active");
            }

            if (current.DeletesOn <= DateTime.UtcNow)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The recovery key is being deleted");
            }

            return Task.FromResult(current with { State = RecoveryKeyState.Active, DisabledBy = null, DisabledOn = null, DeletesOn = null, DeletionNoticeOn = null });
        }, MessageAction.RecoveryKeyEnabled);
    }

    /// <summary>Deletes the disabled key <paramref name="keyId"/> with its wraps: for the portal owner with their own password.</summary>
    public async Task DeleteAsync(Guid? keyId, string passwordHash)
    {
        await DemandOwnerAsync();

        await RunOnKeyAsync(keyId, passwordHash, DemandOwnerAsync, current => current.State == RecoveryKeyState.Disabled
            ? DeleteWithWrapsAsync(current)
            : throw new CustomHttpException(HttpStatusCode.Conflict, "The recovery key is active"),
        deleted => RecordDeletedAsync(deleted));
    }

    /// <summary>
    /// What the background pass owes the disabled key of the current portal, decided under the lock of the key on the record
    /// read again: from its date on it deletes the key with its wraps, whatever the state of the <c>e2e-rooms</c> app, and
    /// within <see cref="RecoveryKeySettings.DeletionNotice"/> before the date it tells the portal owner. A letter that
    /// cannot be queued fails the call and leaves the notice due, so the next pass tries again; so does a time of the
    /// notice that cannot be saved, and then each pass queues the letter once more until the time is saved.
    /// </summary>
    public Task RunDeletionPassAsync()
    {
        return RunLockedAsync<(RecoveryKeySettings Key, int Wraps)>(async () =>
        {
            var now = DateTime.UtcNow;
            var key = await ReadAsync();

            if (key?.IsDeletionDue(now) == true)
            {
                return (await DeleteWithWrapsAsync(key), true);
            }

            if (key?.IsDeletionNoticeDue(now) == true)
            {
                await notifyClient.SendRecoveryKeyDeletionNearAsync(key.DeletesOn.Value);
                await SaveStateAsync(key with { DeletionNoticeOn = now });
            }

            return (default, false);
        }, deleted => RecordDeletedAsync(deleted, MessageInitiator.AutoCleanUp));
    }

    /// <summary>
    /// Under the lock of the key. The date is stored first: a deletion that breaks off leaves a key nobody can enable, and
    /// the next call or pass finishes it. The number is that of the wraps this run deleted.
    /// </summary>
    private async Task<(RecoveryKeySettings Key, int Wraps)> DeleteWithWrapsAsync(RecoveryKeySettings key)
    {
        var now = DateTime.UtcNow;
        if (!key.IsDeletionDue(now))
        {
            key = key with { DeletesOn = now };
            await SaveStateAsync(key);
        }

        var wraps = await daoFactory.GetFileDao<int>().DeleteFileKeysAsync(key.Id);
        await SaveStateAsync(new RecoveryKeySettings { FormerKeys = key.FormerKeysWithThis(RecoveryKeyRetirement.Deleted) });

        return (key, wraps);
    }

    private async Task RecordDeletedAsync((RecoveryKeySettings Key, int Wraps) deleted, MessageInitiator? initiator = null)
    {
        var id = deleted.Key.Id;
        await RecordAsync(MessageAction.RecoveryKeyDeleted, MessageTarget.Create(id), [id.ToString(), deleted.Wraps.ToString(CultureInfo.InvariantCulture)], initiator);
        // Not a state of the key: a client that reads the settings afterwards finds no key there.
        await AnnounceAsync(id, "deleted");
    }

    /// <summary>
    /// The key whose wraps a read of a room serves. Without <paramref name="keyId"/>, or with its own id, the current key.
    /// The former key of an open change serves the files that have no wrap for the current one, whose id is then the second
    /// value. Any other id is 404.
    /// </summary>
    private async Task<(Guid ServedId, Guid ExceptId)> ServedKeyAsync(RecoveryKeySettings key, Guid? keyId)
    {
        if (keyId is not { } id || id == key.Id)
        {
            return (key.Id, Guid.Empty);
        }

        return (await GetOpenChangeAsync(key))?.Id == id ? (id, key.Id) : throw new ItemNotFoundException("The key has no wraps to read");
    }

    /// <summary>
    /// Stores wraps the caller made for the current key <paramref name="keyId"/> of files of the room; one result per item
    /// in the order sent. In this order: the checks of <see cref="DemandRecoveryKeyAsync"/> and
    /// <see cref="DemandRecoveryRoomAsync"/>, a missing id or a list <see cref="RecoveryWriteRule"/> does not take (400),
    /// then under the lock of the key a key that is gone or not active (404) and another id (409). An item is refused with
    /// 404 when the file is no encrypted file of the room with a wrap for the former key, 409 when it has one for the
    /// current key, 400 for a value <see cref="IsWrapOf"/> does not take; a failure of the store is 500 for its item alone.
    /// The wraps of the former key stay. A call that stored a wrap is recorded once and announced.
    /// </summary>
    public async Task<List<RecoveryWritten>> SetRoomWrapsAsync(int roomId, Guid? keyId, List<(int FileId, string PrivateKeyEnc)?> wraps)
    {
        await DemandRecoveryKeyAsync();
        var room = await DemandRecoveryRoomAsync(roomId);

        if (keyId is not { } id || id == Guid.Empty)
        {
            throw new ArgumentException(null, nameof(keyId));
        }

        if (!RecoveryWriteRule.IsWellFormed(wraps?.Select(w => w?.FileId).ToList()))
        {
            throw new ArgumentException(null, nameof(wraps));
        }

        return await RunLockedAsync(async () =>
        {
            await DemandManagerAsync();

            if (await ReadAsync() is not { State: RecoveryKeyState.Active } key)
            {
                throw new ItemNotFoundException("The portal has no active recovery key");
            }

            if (key.Id != id)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The id is not the id of the current recovery key");
            }

            var written = await WriteRoomWrapsAsync(room.Id, key, [.. wraps!.Select(w => w!.Value)]);

            return (written, written.Exists(w => w.Error == null));
        }, async written =>
        {
            if (await RecordRoomFilesAsync(MessageAction.RecoveryKeyRoomWrapsStored, room.Id, written.Where(w => w.Error == null).Select(w => w.FileId)) == null)
            {
                logger.ErrorRecoveryAuditNotStored(MessageAction.RecoveryKeyRoomWrapsStored);
            }

            await AnnounceCoverageAsync();
        });
    }

    /// <summary>The items of <see cref="SetRoomWrapsAsync"/>, decided and stored one by one under the lock of the key.</summary>
    private async Task<List<RecoveryWritten>> WriteRoomWrapsAsync(int roomId, RecoveryKeySettings key, List<(int FileId, string PrivateKeyEnc)> wraps)
    {
        var fileDao = daoFactory.GetFileDao<int>();
        // The current key asked as a user: a file that needs its wrap is a file to recover for it.
        var uncovered = wraps.Count == 0 ? [] : (await fileDao.GetRecoveryTargetsAsync(roomId, key.Id, [key.Id], [], FormerIdOf(key), wraps.Select(w => w.FileId)))
            .ToDictionary(t => t.FileId, t => t.NeedsRecovery);

        var callerId = authContext.CurrentAccount.ID;
        var written = new List<RecoveryWritten>(wraps.Count);
        var failureLogged = false;
        foreach (var (fileId, privateKeyEnc) in wraps)
        {
            RecoveryWriteError error =
                !uncovered.TryGetValue(fileId, out var needsWrap) ? new() { StatusCode = (int)HttpStatusCode.NotFound, Message = FilesCommonResource.ErrorMessage_FileNotFound }
                : !needsWrap ? new() { StatusCode = (int)HttpStatusCode.Conflict, Message = HasWrap }
                : !IsWrapOf(privateKeyEnc, callerId) ? new() { StatusCode = (int)HttpStatusCode.BadRequest, Message = "privateKeyEnc is no wrap for the recovery key made by the caller" }
                : null;

            if (error == null)
            {
                try
                {
                    if (!await fileDao.AddFileKeyIfAbsentAsync(fileId, new FileKeyData { UserId = key.Id, PublicKeyId = key.Id, PrivateKeyEnc = privateKeyEnc }))
                    {
                        error = new() { StatusCode = (int)HttpStatusCode.Conflict, Message = HasWrap };
                    }
                }
                catch (Exception e)
                {
                    // Also a cancellation, which no caller asks for here: the wraps stored before it are recorded. One log
                    // line per call: while the store is down, every item fails alike.
                    if (!failureLogged)
                    {
                        logger.ErrorRecoveryWriteItem(fileId, e);
                        failureLogged = true;
                    }

                    error = new() { StatusCode = (int)HttpStatusCode.InternalServerError, Message = "The wrap could not be stored. Try again later." };
                }
            }

            written.Add(new RecoveryWritten { FileId = fileId, Error = error });
        }

        return written;
    }

    private const string HasWrap = "The file has a wrap for the current recovery key";

    /// <summary>
    /// Deletes every wrap of the last former key, <paramref name="keyId"/>, which finishes the change: for the portal owner
    /// with their own password. After the role: a missing id (400), the password (see <see cref="DemandPasswordAsync"/>),
    /// then under the lock of the key no key (404) and another id (409). A deletion is recorded and announced once; a call
    /// that finds no wrap does nothing. The event comes after the deletion: when the process stops between them, no event
    /// names the deletion, and the repeated call finds no wrap.
    /// </summary>
    public async Task DeleteFormerWrapsAsync(Guid? keyId, string passwordHash)
    {
        await DemandOwnerAsync();

        if (keyId is not { } id || id == Guid.Empty)
        {
            throw new ArgumentException(null, nameof(keyId));
        }

        await DemandPasswordAsync(passwordHash);

        await RunLockedAsync(async () =>
        {
            await DemandOwnerAsync();

            var current = await ReadAsync() ?? throw new ItemNotFoundException("The portal has no recovery key");
            if (current.FormerKeys is not [.., var former] || former.Id != id)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The id is not the id of the last former recovery key");
            }

            var wraps = await daoFactory.GetFileDao<int>().DeleteFileKeysAsync(id);

            return ((Current: current, Wraps: wraps), wraps > 0);
        }, async deleted =>
        {
            await RecordAsync(MessageAction.RecoveryKeyFormerWrapsDeleted, MessageTarget.Create(id), [id.ToString(), deleted.Wraps.ToString(CultureInfo.InvariantCulture)]);
            await AnnounceAsync(deleted.Current);
        });
    }

    /// <summary>
    /// One page of the active users who hold file keys issued with a former key, after <paramref name="afterUserId"/>,
    /// ascending, each with the number of such files, and whether more follow; after the checks of
    /// <see cref="DemandRecoveryKeyAsync"/>.
    /// </summary>
    public async Task<IssuedKeysHoldersPage> GetFormerKeyUsersAsync(Guid? afterUserId, int count)
    {
        var formerSenders = FormerSendersOf(await DemandRecoveryKeyAsync());
        if (formerSenders.Count == 0 || daoFactory.GetFileDao<int>() is not FileDao fileDao)
        {
            return new IssuedKeysHoldersPage([], false);
        }

        var holders = await fileDao.GetIssuedKeysHoldersAsync(formerSenders);
        var active = (await userManager.GetUsersAsync(EmployeeStatus.Active)).Select(u => u.Id).ToHashSet();
        var after = afterUserId ?? Guid.Empty;
        var users = holders.Where(h => h.UserId.CompareTo(after) > 0 && active.Contains(h.UserId)).OrderBy(h => h.UserId).Take(count + 1).ToList();

        return new IssuedKeysHoldersPage(users.Count > count ? users[..count] : users, users.Count > count);
    }

    /// <summary>The most files one call for headers takes, an id named twice counting once.</summary>
    public const int MaxHeaders = 50;

    /// <summary>The most bytes of a file one call for headers returns.</summary>
    public const int HeaderSize = 4096;

    /// <summary>
    /// The first <see cref="HeaderSize"/> bytes of the stored content of those of <paramref name="fileIds"/> that are
    /// encrypted current files of the room with a wrap of the key <paramref name="keyId"/> names (see
    /// <see cref="ServedKeyAsync"/>), ascending; after the checks of
    /// <see cref="DemandRecoveryKeyAsync"/> and <see cref="DemandRecoveryRoomAsync"/>. No list, or more than
    /// <see cref="MaxHeaders"/> different ids, is refused before any of them is looked up. A call that serves a file is
    /// recorded in the audit trail before the answer; a storage that does not answer fails the call.
    /// </summary>
    public async Task<List<RecoveryKeyFileHeader>> GetRoomHeadersAsync(int roomId, List<int> fileIds, Guid? keyId = null)
    {
        var key = await DemandRecoveryKeyAsync();
        var (servedId, exceptId) = await ServedKeyAsync(key, keyId);
        var room = await DemandRecoveryRoomAsync(roomId);

        ArgumentNullException.ThrowIfNull(fileIds);
        var ids = fileIds.Distinct().ToList();
        if (ids.Count > MaxHeaders)
        {
            throw new ArgumentException($"At most {MaxHeaders} files are taken in one call");
        }

        if (ids.Count == 0 || daoFactory.GetFileDao<int>() is not FileDao fileDao)
        {
            return [];
        }

        var wrapped = await fileDao.GetRoomWrappedFilesAsync(room.Id, servedId, ids, exceptId);
        var headers = new List<RecoveryKeyFileHeader>();
        // read whole first: a storage that answers slowly must not hold the connection of the database
        foreach (var file in await fileDao.GetFilesAsync(wrapped).ToListAsync())
        {
            try
            {
                await using var stream = await fileDao.GetFileStreamAsync(file, 0, HeaderSize);
                headers.Add(new RecoveryKeyFileHeader(file.Id, Convert.ToBase64String(await ReadHeaderAsync(stream))));
            }
            catch (FileNotFoundException)
            {
                // A file whose stored content is gone has no header to check; it is left out as any other id is, and
                // the other files of the call are still served.
            }
        }

        headers.Sort((a, b) => a.FileId.CompareTo(b.FileId));

        return await RecoveryAudit.AfterStoredAsync(() => RecordRoomFilesAsync(MessageAction.RecoveryKeyHeadersRead, room.Id, headers.Select(h => h.FileId), servedId), headers);
    }

    /// <summary>
    /// Deletes the wraps under the current id of the key of those of <paramref name="fileIds"/> that are encrypted current
    /// files of the room, at any depth, and returns those files, ascending; no other file key is deleted. In this order:
    /// the checks of <see cref="DemandRecoveryKeyAsync"/> and <see cref="DemandRecoveryRoomAsync"/>, no
    /// <paramref name="keyId"/> and the list (no list, or more than <see cref="MaxWraps"/> different ids) are 400, then the
    /// caller's password (see <see cref="DemandPasswordAsync"/>). An empty list is answered then, with no look at the key.
    /// The files are looked up and deleted under the lock under which <see cref="ReplaceAsync"/> saves and
    /// <see cref="StoreWrapIfCurrentAsync"/> stores. There a key that was disabled or deleted meanwhile is 404, and a
    /// <paramref name="keyId"/> that is not the current key 409. A deletion is recorded once, with the room and the files.
    /// </summary>
    public async Task<List<int>> DeleteRoomWrapsAsync(int roomId, Guid? keyId, List<int> fileIds, string passwordHash)
    {
        await DemandRecoveryKeyAsync();
        var room = await DemandRecoveryRoomAsync(roomId);

        if (keyId is not { } id || id == Guid.Empty)
        {
            throw new ArgumentException(null, nameof(keyId));
        }

        ArgumentNullException.ThrowIfNull(fileIds);
        var ids = fileIds.Distinct().ToList();
        if (ids.Count > MaxWraps)
        {
            throw new ArgumentException($"At most {MaxWraps} files are taken in one call");
        }

        await DemandPasswordAsync(passwordHash);

        if (ids.Count == 0 || daoFactory.GetFileDao<int>() is not FileDao fileDao)
        {
            return [];
        }

        return await RunLockedAsync(async () =>
        {
            await DemandManagerAsync();

            if (await ReadAsync() is not { State: RecoveryKeyState.Active } key)
            {
                throw new ItemNotFoundException("The portal has no active recovery key");
            }

            if (key.Id != id)
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "The id is not the id of the current recovery key");
            }

            var wrapped = await fileDao.GetRoomWrappedFilesAsync(room.Id, key.Id, ids);
            if (wrapped.Count == 0)
            {
                return (wrapped, false);
            }

            await fileDao.DeleteFileKeysAsync(wrapped, [key.Id]);

            return (wrapped, true);
        }, async deleted =>
        {
            if (await RecordRoomFilesAsync(MessageAction.RecoveryKeyWrapsDeleted, room.Id, deleted) == null)
            {
                logger.ErrorRecoveryAuditNotStored(MessageAction.RecoveryKeyWrapsDeleted);
            }

            await QueueLetterAsync(callerId => notifyClient.SendRecoveryKeyWrapsDeletedAsync(room, callerId));
            await AnnounceCoverageAsync();
        });
    }

    /// <summary>
    /// Deletes the key the caller holds for the file and tells whether there was one. 409 when nobody else could issue it
    /// again (see <see cref="CanBeIssuedAgainAsync"/>). Under the lock of the key, so of two holders who call at the same
    /// time one keeps the key, and no wrap is deleted between the check and the deletion.
    /// </summary>
    public Task<bool> DeleteOwnFileKeyAsync(int fileId)
    {
        return RunLockedAsync(async () =>
        {
            var callerId = authContext.CurrentAccount.ID;
            var fileDao = daoFactory.GetFileDao<int>();
            var recipients = await fileDao.GetFileKeyRecipientsAsync(fileId);
            if (recipients.RemoveAll(r => r.UserId == callerId) == 0)
            {
                return (false, false);
            }

            if (!await CanBeIssuedAgainAsync(recipients))
            {
                throw new CustomHttpException(HttpStatusCode.Conflict, "Nobody else could issue this file key again");
            }

            await fileDao.DeleteFileKeysAsync([fileId], [callerId]);

            return (true, true);
        }, null);
    }

    /// <summary>
    /// Whether the key of a file can come from one of its <paramref name="recipients"/>: the active recovery key, or an active
    /// user who holds the key pair now. The role of the user is not asked: one who may only read issues the key once the role
    /// is raised. A link does not count, nor a key set that cannot be read, nor a disabled user, whose file keys are deleted
    /// only after the account is disabled.
    /// </summary>
    private async Task<bool> CanBeIssuedAgainAsync(List<FileKeys> recipients)
    {
        if (await ReadAsync() is { State: RecoveryKeyState.Active } key && recipients.Exists(r => r.UserId == key.Id))
        {
            return true;
        }

        // A link or a recovery key is no user, so it is not among the holders.
        var active = (await userManager.GetUsersAsync(EmployeeStatus.Active)).Select(u => u.Id).ToHashSet();
        var holders = recipients.FindAll(r => active.Contains(r.UserId));
        var sets = await encryptionLoginProvider.GetKeysAsync([.. holders.Select(r => r.UserId)]);

        return holders.Exists(r => sets.GetValueOrDefault(r.UserId) is { } set
                                   && EncryptionKeyPairDtoHelper.TryParseKeyIds(set, r.UserId)?.Contains(r.PublicKeyId) == true);
    }

    /// <summary>At most <see cref="HeaderSize"/> bytes from the start of the stream: a storage may give it to the end of the file.</summary>
    private static async Task<byte[]> ReadHeaderAsync(Stream stream)
    {
        var buffer = new byte[HeaderSize];
        var read = 0;
        int count;
        while (read < HeaderSize && (count = await stream.ReadAsync(buffer.AsMemory(read))) > 0)
        {
            read += count;
        }

        return read == HeaderSize ? buffer : buffer[..read];
    }

    /// <summary>The most files one call for wraps takes, an id named twice counting once.</summary>
    public const int MaxWraps = 200;

    /// <summary>
    /// The wraps for the recovery key of those of <paramref name="fileIds"/> that are files of the room to recover for
    /// <paramref name="userId"/>, ascending; after the checks of <see cref="DemandRecoveryAsync"/>. No list, or more than
    /// <see cref="MaxWraps"/> different ids, is refused before any of them is looked up; then a user without a readable
    /// key pair is refused with 409. A call that hands out a wrap is recorded in the audit trail.
    /// </summary>
    public async Task<List<RecoveryWrap>> GetRecoveryWrapsAsync(Guid userId, int roomId, List<int> fileIds)
    {
        var (_, key, room) = await DemandRecoveryAsync(userId, roomId);

        ArgumentNullException.ThrowIfNull(fileIds);
        var ids = fileIds.Distinct().ToList();
        if (ids.Count > MaxWraps)
        {
            throw new ArgumentException($"At most {MaxWraps} files are taken in one call");
        }

        var keyIds = await HeldKeyIdsAsync(userId);

        if (ids.Count == 0)
        {
            return [];
        }

        var wraps = await daoFactory.GetFileDao<int>().GetRecoveryWrapsAsync(room.Id, userId, keyIds, FormerSendersOf(key), key.Id, ids);

        return await RecoveryAudit.AfterStoredAsync(() => RecordRecoveryAsync(MessageAction.RecoveryKeyWrapsIssued, userId, room.Id, wraps.Select(w => w.FileId)), wraps);
    }

    /// <summary>
    /// One audit record of a recovery call that served files, with the user as the target, stored in the call; through
    /// the message service and not the file messages, so no history of a file or a room gets an entry. Nothing is
    /// recorded for no file, which answers 0 as nothing to store; otherwise as <see cref="MessageService.SendStoredAsync"/>.
    /// </summary>
    private async Task<int?> RecordRecoveryAsync(MessageAction action, Guid userId, int roomId, IEnumerable<int> fileIds)
    {
        var ids = fileIds.ToList();
        if (ids.Count == 0)
        {
            return 0;
        }

        return await messageService.SendStoredAsync(action, MessageTarget.Create(userId), [userId.ToString(), roomId.ToString(CultureInfo.InvariantCulture), FilesText(ids)]);
    }

    /// <summary>
    /// One audit record of a recovery call that served files of a room, with the room as the target, stored in the call;
    /// nothing for no file, as <see cref="RecordRecoveryAsync"/>. <paramref name="keyId"/> names the key that was read.
    /// </summary>
    private async Task<int?> RecordRoomFilesAsync(MessageAction action, int roomId, IEnumerable<int> fileIds, Guid? keyId = null)
    {
        var ids = fileIds.ToList();
        if (ids.Count == 0)
        {
            return 0;
        }

        string[] description = [roomId.ToString(CultureInfo.InvariantCulture), FilesText(ids)];

        return await messageService.SendStoredAsync(action, MessageTarget.Create(roomId), keyId is { } id ? [.. description, id.ToString()] : description);
    }

    /// <summary>The files of an audit description: their number, then their ids.</summary>
    private static string FilesText<T>(IReadOnlyCollection<T> ids)
    {
        return $"{ids.Count.ToString(CultureInfo.InvariantCulture)} ({string.Join(", ", ids.Select(id => Convert.ToString(id, CultureInfo.InvariantCulture)))})";
    }

    /// <summary>
    /// A letter about a change the caller made, queued after its event. One that cannot be queued is logged: the change is
    /// stored, and the call answers it.
    /// </summary>
    private async Task QueueLetterAsync(Func<Guid, Task> send)
    {
        try
        {
            await send(authContext.CurrentAccount.ID);
        }
        catch (Exception e)
        {
            logger.WarningRecoveryKeyLetterNotQueued(e);
        }
    }

    /// <summary>
    /// The letter <paramref name="send"/> makes for a recipient and the caller, to the portal owner and to each recovery
    /// administrator on the list as it is now. Each in its own catch: one that cannot be queued does not take the letters
    /// of the others, and a list that cannot be read costs the letters of the administrators alone.
    /// </summary>
    private async Task QueueLettersAsync(Func<Guid, Guid, Task> send)
    {
        var ownerId = tenantManager.GetCurrentTenant().OwnerId;
        await QueueLetterAsync(callerId => send(ownerId, callerId));

        await QueueLetterAsync(async callerId =>
        {
            foreach (var adminId in RecoveryAdmins.Current(await ReadAdminsAsync(), ownerId, (await ActiveAdminsAsync()).Contains))
            {
                await QueueLetterAsync(_ => send(adminId, callerId));
            }
        });
    }

    /// <summary>An event of a change of the key, stored in the call after the change; one that was not stored is logged.</summary>
    private async Task RecordAsync(MessageAction action, MessageTarget target, string[] description, MessageInitiator? initiator = null)
    {
        if (await messageService.SendStoredAsync(action, target, description, initiator: initiator) == null)
        {
            logger.ErrorRecoveryAuditNotStored(action);
        }
    }

    /// <summary>
    /// The key pairs <paramref name="userId"/> holds now that have a public half; after the checks of
    /// <see cref="DemandRecoveryAsync"/>. The private halves are left to the caller to drop.
    /// </summary>
    public async Task<List<EncryptionKeyDto>> GetRecoveryUserKeysAsync(Guid userId)
    {
        await DemandRecoveryAsync(userId);

        var (keys, _) = await ReadKeySetAsync(userId);

        return string.IsNullOrEmpty(keys) ? [] : [.. EncryptionKeyPairDtoHelper.ParseKeys(keys, userId).Where(k => !string.IsNullOrEmpty(k.PublicKey))];
    }

    /// <summary>
    /// Stores each file key as the key of <paramref name="userId"/> of that file, after the checks of
    /// <see cref="DemandRecoveryAsync"/>; one result per item in the order sent. A list <see cref="RecoveryWriteRule"/>
    /// does not take is refused whole before any file is looked up; then a user without a readable key pair is refused
    /// with 409. An item is refused with 404 when the file is no encrypted file of the room with a wrap for the key, 409
    /// when it needs no recovery, 400 for a key pair the user does not hold now or a key of the wrong size, 409 for a key
    /// issued with a former recovery key, as the call read them at its start; a failure of the store is 500 for its
    /// item alone. The replacement rule of other writes is not asked: this route has its own caller. A call that stores a
    /// key saves its audit event in the call, also when it stops after some files; an event that could not be saved is
    /// logged, and the stored keys stay. Before the event the user is checked again: for one whose account is not active or
    /// who does not read the room any more, the keys the call stored are deleted and their items are 403
    /// (<see cref="DropUnlessReadAsync"/>). <paramref name="announceStored"/> runs after that when the call stored a key,
    /// also one it deleted again.
    /// </summary>
    public async Task<List<RecoveryWritten>> SetRecoveryAccessAsync(Guid userId, int roomId, List<(int FileId, Guid PublicKeyId, string PrivateKeyEnc)?> items,
        Func<Task> announceStored = null)
    {
        var (_, key, room) = await DemandRecoveryAsync(userId, roomId);

        if (!RecoveryWriteRule.IsWellFormed(items?.Select(i => i?.FileId).ToList()))
        {
            throw new ArgumentException(null, nameof(items));
        }

        // The stored keys are read before the pairs: a key written after this read is for a pair the call may not know.
        var fileDao = daoFactory.GetFileDao<int>();
        var storedKeyIds = (await fileDao.GetFileKeysOfRecipientsAsync(items!.Select(i => i!.Value.FileId).ToList(), [userId])).ToDictionary(k => k.FileId, k => k.PublicKeyId);
        var keyIds = await HeldKeyIdsAsync(userId);

        if (items.Count == 0)
        {
            return [];
        }

        var formerSenders = FormerSendersOf(key);
        var targets = (await fileDao.GetRecoveryTargetsAsync(room.Id, userId, keyIds, formerSenders, key.Id, items.Select(i => i!.Value.FileId))).ToDictionary(t => t.FileId, t => t.NeedsRecovery);

        var result = new List<RecoveryWritten>(items.Count);
        try
        {
            await WriteRecoveryItemsAsync(fileDao, userId, storedKeyIds, keyIds, formerSenders, targets, items, result);
        }
        finally
        {
            var stored = result.Any(r => r.Error == null);
            var kept = await DropUnlessReadAsync(fileDao, userId, room.Id, result);

            if (await RecordRecoveryAsync(MessageAction.RecoveryKeyAccessRestored, userId, room.Id, kept) == null)
            {
                logger.ErrorRecoveryAuditNotStored(MessageAction.RecoveryKeyAccessRestored);
            }

            if (announceStored != null && stored)
            {
                await announceStored();
            }
        }

        return result;
    }

    /// <summary>
    /// Checks after a write that the account of the user is active, as stored, and still reads the room, and returns the
    /// files that keep the key the call stored. For another user the keys are deleted and the items get 403. A failure is
    /// logged and its files are returned: a check that did not answer is no refusal, and a key that was not deleted stays
    /// on record.
    /// </summary>
    private async Task<List<int>> DropUnlessReadAsync(IFileDao<int> fileDao, Guid userId, int roomId, List<RecoveryWritten> result)
    {
        var stored = result.Where(r => r.Error == null).Select(r => r.FileId).ToList();
        if (stored.Count == 0)
        {
            return stored;
        }

        try
        {
            if (await storedUserService.GetUserAsync(tenantManager.GetCurrentTenantId(), userId) is { Removed: false, Status: EmployeeStatus.Active })
            {
                // A new object: the check of rights keeps the shares it read on the one it was given.
                var room = await daoFactory.GetFolderDao<int>().GetFolderAsync(roomId);
                if (room != null && await ReadsRoomAsync(room, userId))
                {
                    return stored;
                }
            }

            // The deletion first: an item says 403 only once its key is gone.
            await fileDao.DeleteFileKeysAsync(stored, [userId]);

            for (var i = 0; i < result.Count; i++)
            {
                if (result[i].Error == null)
                {
                    result[i] = new RecoveryWritten
                    {
                        FileId = result[i].FileId,
                        Error = new() { StatusCode = (int)HttpStatusCode.Forbidden, Message = FilesCommonResource.ErrorMessage_SecurityException }
                    };
                }
            }

            return [];
        }
        catch (Exception e)
        {
            logger.ErrorRecoveredKeysNotChecked(roomId, e);

            return stored;
        }
    }

    private const string NeedsNoRecovery = "The file needs no recovery for the user";

    private async Task WriteRecoveryItemsAsync(IFileDao<int> fileDao, Guid userId, Dictionary<int, Guid> storedKeyIds, List<Guid> keyIds, List<string> formerSenders,
        Dictionary<int, bool> targets, List<(int FileId, Guid PublicKeyId, string PrivateKeyEnc)?> items, List<RecoveryWritten> result)
    {
        var failureLogged = false;
        foreach (var (fileId, publicKeyId, privateKeyEnc) in items.Select(i => i!.Value))
        {
            RecoveryWriteError error =
                !targets.TryGetValue(fileId, out var needsRecovery) ? new() { StatusCode = (int)HttpStatusCode.NotFound, Message = FilesCommonResource.ErrorMessage_FileNotFound }
                : !needsRecovery ? new() { StatusCode = (int)HttpStatusCode.Conflict, Message = NeedsNoRecovery }
                : !keyIds.Contains(publicKeyId) ? new() { StatusCode = (int)HttpStatusCode.BadRequest, Message = "publicKeyId is not a key pair the user holds now" }
                : string.IsNullOrEmpty(privateKeyEnc) || privateKeyEnc.Length > FileStorageService.MaxFileKeyLength
                    ? new() { StatusCode = (int)HttpStatusCode.BadRequest, Message = $"privateKeyEnc must hold 1 to {FileStorageService.MaxFileKeyLength} characters" }
                // Such a key would leave the file to recover.
                : IsIssuedByOneOf(formerSenders, privateKeyEnc) ? new() { StatusCode = (int)HttpStatusCode.Conflict, Message = "The file key was issued with a former recovery key" }
                : null;

            if (error == null)
            {
                try
                {
                    // Decided in the store: the key that was read is replaced when its pair is held no more or a former recovery
                    // key issued it; a key for another pair, written since the read, is kept.
                    if (!await fileDao.ReplaceFileKeyUnlessCurrentAsync(fileId, new FileKeyData { UserId = userId, PublicKeyId = publicKeyId, PrivateKeyEnc = privateKeyEnc },
                        storedKeyIds.TryGetValue(fileId, out var storedKeyId) ? storedKeyId : null, keyIds, formerSenders))
                    {
                        error = new() { StatusCode = (int)HttpStatusCode.Conflict, Message = NeedsNoRecovery };
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // A failure of the store is no refusal: the item says so without detail, and the other files go on.
                    // One log line per call: while the store is down, every item fails alike.
                    if (!failureLogged)
                    {
                        logger.ErrorRecoveryWriteItem(fileId, e);
                        failureLogged = true;
                    }

                    error = new() { StatusCode = (int)HttpStatusCode.InternalServerError, Message = "The file key could not be stored. Try again later." };
                }
            }

            result.Add(new RecoveryWritten { FileId = fileId, Error = error });
        }
    }

    /// <summary>
    /// The ids of the key pairs the user holds now, for a call that recovers files for the user: 409 when the user holds
    /// none, and when the stored key set cannot be decrypted or parsed, so nothing is handed out or stored for a user
    /// who could not open it.
    /// </summary>
    private async Task<List<Guid>> HeldKeyIdsAsync(Guid userId)
    {
        var ids = await CurrentKeyIdsAsync(userId);

        return ids.Count != 0 ? ids : throw new CustomHttpException(HttpStatusCode.Conflict, "The user holds no readable key pair");
    }

    /// <summary>
    /// The ids of the key pairs the user holds now; none without a key set. A stored set that cannot be decrypted or parsed
    /// is 409, as <see cref="HeldKeyIdsAsync"/> answers it, on every route of the user.
    /// </summary>
    private async Task<List<Guid>> CurrentKeyIdsAsync(Guid userId) => (await ReadKeySetAsync(userId)).Ids;

    /// <summary>The stored key set of the user, null without one, and the ids in it; one that cannot be read is 409.</summary>
    private async Task<(string Set, List<Guid> Ids)> ReadKeySetAsync(Guid userId)
    {
        // This read tells a set that cannot be decrypted, null here, from no set, which is not in the answer.
        if (!(await encryptionLoginProvider.GetKeysAsync([userId])).TryGetValue(userId, out var set))
        {
            return (null, []);
        }

        return set != null && EncryptionKeyPairDtoHelper.TryParseKeyIds(set, userId) is { } ids
            ? (set, ids)
            : throw new CustomHttpException(HttpStatusCode.Conflict, UnreadableKeySet);
    }

    private const string UnreadableKeySet = "The key set of the user cannot be read";

    /// <summary>
    /// Takes a user whose account was disabled, deleted or demoted out of the stored list, and announces the change to the
    /// owner and to the users of the former list. The list is read under the lock of the key only, so one that is being
    /// stored meanwhile is seen. Does nothing on an installation that is not self-hosted or when the list does not name the
    /// user, and with <paramref name="unlessAdmin"/> when the store has the user as an active DocSpace admin by then.
    /// </summary>
    public async Task DropAdminAsync(Guid userId, bool unlessAdmin = false)
    {
        if (!coreBaseSettings.Standalone)
        {
            return;
        }

        await RunLockedAsync(async () =>
        {
            var latest = await ReadAdminsAsync();
            if (!latest.Contains(userId) || (unlessAdmin && (await StoredActiveAdminsAsync([userId])).Contains(userId)))
            {
                return (latest, false);
            }

            return (latest, await SaveAdminsAsync([.. latest.Where(id => id != userId)]));
        }, latest => AnnounceAdminsAsync([tenantManager.GetCurrentTenant().OwnerId, .. latest]));
    }

    /// <summary>
    /// Stores <paramref name="userIds"/> as the whole list, under the lock of the key: each id once, without the owner,
    /// every one an active DocSpace admin. For the portal owner or a recovery administrator with their own password, with
    /// or without a key: the size of the list is checked before the password, its ids after it, and the owner to leave out
    /// is the one stored by then. A change is recorded with the new list and the removed ids, and announced to the owner
    /// and to each user of the former or the new list.
    /// </summary>
    public async Task<RecoveryAdminsList> SetAdminsAsync(IReadOnlyCollection<Guid> userIds, string passwordHash)
    {
        await DemandManagerAsync();

        RecoveryAdmins.Normalize(userIds, await StoredOwnerIdAsync());
        await DemandPasswordAsync(passwordHash);

        var result = await RunLockedAsync(async () =>
        {
            await DemandManagerAsync();

            var ownerId = await StoredOwnerIdAsync();
            var sent = RecoveryAdmins.Normalize(userIds, ownerId);
            var active = await StoredActiveAdminsAsync(sent);
            if (!sent.All(active.Contains))
            {
                throw new ArgumentException(null, nameof(userIds));
            }

            var stored = await ReadAdminsAsync();
            if (stored.ToHashSet().SetEquals(sent))
            {
                return ((ownerId, sent, stored), false);
            }

            return ((ownerId, sent, stored), await SaveAdminsAsync(sent));
        }, async change =>
        {
            var removed = change.stored.Except(change.sent).ToList();
            await RecordAsync(MessageAction.RecoveryKeyAdminsChanged, MessageTarget.Create(change.sent.Concat(removed).ToList()),
                [AuditIds(change.sent), AuditIds(removed)]);
            await QueueLettersAsync(notifyClient.SendRecoveryKeyChangedAsync<RecoveryKeyAdminsChangedNotifyAction>);
            await AnnounceAdminsAsync([change.ownerId, .. change.sent, .. change.stored]);
        });

        return new RecoveryAdminsList(result.ownerId, result.sent);
    }

    /// <summary>The caller's pin record read from the store, past the cache: a value saved through another instance is read at once.</summary>
    public async Task<RecoveryKeyPinSettings> GetPinAsync()
    {
        DemandStandalone();

        var userId = authContext.CurrentAccount.ID;

        return (await settingsManager.LoadForUsersAsync<RecoveryKeyPinSettings>([userId]))[userId];
    }

    /// <summary>Stores the caller's pin record: canonical base64 of 1 to <see cref="PinMaxSize"/> bytes, nothing else checked.</summary>
    public async Task<RecoveryKeyPinSettings> SetPinAsync(string value)
    {
        DemandStandalone();

        if (!CanonicalBase64.TryDecode(value, 1, PinMaxSize, out _))
        {
            throw new ArgumentException(null, nameof(value));
        }

        var pin = new RecoveryKeyPinSettings { Value = value };
        if (!await settingsManager.SaveForCurrentUserAsync(pin))
        {
            throw new Exception("The pin record could not be saved.");
        }

        await AnnouncePinAsync(authContext.CurrentAccount.ID);

        return pin;
    }

    /// <summary>
    /// Deletes the pin record of a user whose personal data is deleted; does nothing on an installation that is not
    /// self-hosted, where the record does not exist.
    /// </summary>
    public async Task DeletePinAsync(Guid userId)
    {
        if (!coreBaseSettings.Standalone)
        {
            return;
        }

        if (!await settingsManager.SaveAsync(new RecoveryKeyPinSettings(), userId))
        {
            throw new Exception("The pin record could not be deleted.");
        }
    }

    /// <summary>Refuses with 403 on an installation that is not self-hosted, where the recovery key does not exist.</summary>
    public void DemandStandalone()
    {
        if (!coreBaseSettings.Standalone)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }
    }

    /// <summary>
    /// Refuses with 403 on an installation that is not self-hosted, and a caller who is not the portal owner as stored: the
    /// cache of this process may still hold the owner from before a change.
    /// </summary>
    private async Task DemandOwnerAsync()
    {
        if (!coreBaseSettings.Standalone || await StoredOwnerIdAsync() != authContext.CurrentAccount.ID)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }
    }

    private static void DemandPublicKey(string publicKey)
    {
        if (!CanonicalBase64.Is(publicKey, PublicKeySize) || !GivesUsableExchange(publicKey))
        {
            throw new ArgumentException(null, nameof(publicKey));
        }
    }

    /// <summary>
    /// Refuses with 403 on an installation that is not self-hosted, and a caller who is neither the portal owner nor a
    /// recovery administrator. The owner, the list and the role are read from the store, past the cache. A change asks it
    /// again under the lock of the key, so a list that left the caller out in the meantime is not overwritten by the caller.
    /// </summary>
    private async Task DemandManagerAsync()
    {
        DemandStandalone();

        var callerId = authContext.CurrentAccount.ID;
        var ownerId = await StoredOwnerIdAsync();
        if (callerId != ownerId && !RecoveryAdmins.Is(callerId, ownerId, await ReadAdminsAsync(), (await StoredActiveAdminsAsync([callerId])).Contains))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }
    }

    private async Task<Guid> StoredOwnerIdAsync()
    {
        return (await storedTenantService.GetTenantAsync(tenantManager.GetCurrentTenantId())).OwnerId;
    }

    /// <summary>
    /// The caller's own password as the sign-in checks it: absent is 400; then the attempts, counted under the caller's
    /// id alone, whatever address they come from, with the limits of the sign-in or its default ones, whichever are stricter,
    /// so another caller's attempts never block this one. A wrong password is recorded, a blocked attempt is not. Blocked
    /// attempts throw <see cref="RecoveryKeyPasswordBlockedException"/>, a wrong password
    /// <see cref="RecoveryKeyPasswordRefusedException"/>, both 403: the caller is signed in and stays so. Another user's
    /// password, the owner's included, is a wrong one.
    /// </summary>
    private async Task DemandPasswordAsync(string passwordHash)
    {
        if (string.IsNullOrEmpty(passwordHash))
        {
            throw new ArgumentException(null, nameof(passwordHash));
        }

        var login = authContext.CurrentAccount.ID.ToString();
        var caller = await userManager.GetUsersByPasswordHashAsync(tenantManager.GetCurrentTenantId(), login, passwordHash);

        try
        {
            await bruteForceLoginManager.AttemptAsync(login, RecaptchaType.Default, null, caller, anyAddress: true);
        }
        catch (BruteForceCredentialException)
        {
            throw new RecoveryKeyPasswordBlockedException();
        }
        catch (AuthenticationException)
        {
            await RecordAsync(MessageAction.RecoveryKeyPasswordRefused, MessageTarget.Create(authContext.CurrentAccount.ID), [login]);

            throw new RecoveryKeyPasswordRefusedException();
        }
    }

    private Task AnnounceAsync(RecoveryKeySettings key) => AnnounceAsync(key.Id, JsonSerializer.Serialize(key.State).Trim('"'));

    private async Task AnnounceAsync(Guid keyId, string state)
    {
        try
        {
            await quotaSocketManager.ChangeRecoveryKeyAsync(keyId, state);
        }
        catch (Exception exception)
        {
            logger.WarningRecoveryKeySocketFailed(exception);
        }
    }

    private async Task AnnouncePinAsync(Guid userId)
    {
        try
        {
            await quotaSocketManager.ChangeRecoveryKeyPinAsync(userId);
        }
        catch (Exception exception)
        {
            logger.WarningRecoveryKeyPinSocketFailed(exception);
        }
    }

    private static string AuditIds(List<Guid> ids) => ids.Count == 0 ? "-" : string.Join(", ", ids);

    /// <summary>Tells the clients of each user who can read the list, once per user, that it changed.</summary>
    private async Task AnnounceAdminsAsync(List<Guid> userIds)
    {
        try
        {
            await quotaSocketManager.ChangeRecoveryKeyAdminsAsync([.. userIds.Distinct()]);
        }
        catch (Exception exception)
        {
            logger.WarningRecoveryKeyAdminsSocketFailed(exception);
        }
    }

    private string LockKey() => $"{tenantManager.GetCurrentTenantId()}_recovery_key";

    /// <summary>The stored list, read past the cache: a list saved through another instance is read at once.</summary>
    private async Task<List<Guid>> ReadAdminsAsync() =>
        (await settingsManager.LoadForUsersAsync<RecoveryKeyAdminsSettings>([Guid.Empty]))[Guid.Empty].UserIds ?? [];

    private async Task<bool> SaveAdminsAsync(List<Guid> userIds)
    {
        if (!await settingsManager.SaveAsync(new RecoveryKeyAdminsSettings { UserIds = userIds }))
        {
            throw new Exception("The recovery administrators could not be saved.");
        }

        return true;
    }

    /// <summary>
    /// The active accounts in the group of DocSpace admins. The administrators of the files product alone are left out,
    /// unlike in <see cref="FileSecurityCommon.IsDocSpaceAdministratorAsync"/>. Read from the cache, so for telling people
    /// and for what is shown only; a right is decided by <see cref="StoredActiveAdminsAsync"/>.
    /// </summary>
    private async Task<HashSet<Guid>> ActiveAdminsAsync()
    {
        var admins = await userManager.GetUsersByGroupAsync(Constants.GroupAdmin.ID, EmployeeStatus.Active);

        return admins.Select(u => u.Id).ToHashSet();
    }

    /// <summary>
    /// Those of <paramref name="userIds"/> that <see cref="ActiveAdminsAsync"/> would hold, read from the store in one query,
    /// past the cache.
    /// </summary>
    private Task<HashSet<Guid>> StoredActiveAdminsAsync(IReadOnlyCollection<Guid> userIds)
    {
        return userIds.Count == 0
            ? Task.FromResult(new HashSet<Guid>())
            : storedUserService.GetActiveUsersInGroupsAsync(tenantManager.GetCurrentTenantId(), userIds, [Constants.GroupAdmin.ID]);
    }

    private async Task<RecoveryKeySettings> SaveNewAsync(string publicKey, IReadOnlyList<FormerRecoveryKey> formerKeys)
    {
        var key = new RecoveryKeySettings { Id = Guid.NewGuid(), PublicKey = publicKey, State = RecoveryKeyState.Active, CreatedOn = DateTime.UtcNow, FormerKeys = formerKeys };

        if (!await settingsManager.SaveAsync(key))
        {
            throw new Exception("The recovery key could not be saved.");
        }

        return key;
    }

    /// <summary>
    /// A change under the lock of the key, in the order of <see cref="RecoveryKeyChangeOrder"/>. A process that stops after
    /// the change was stored leaves it without its record, letters and events.
    /// </summary>
    private async Task<T> RunLockedAsync<T>(Func<Task<(T Result, bool Changed)>> change, Func<T, Task> afterChange)
    {
        var handle = await distributedLockProvider.TryAcquireFairLockAsync(LockKey());

        return await RecoveryKeyChangeOrder.RunAsync(handle, change, afterChange, logger.WarningRecoveryKeyLockReleaseFailed);
    }

    /// <summary>
    /// A change of the members of a private room by the organization, under one lock per room, in the order of
    /// <see cref="RecoveryKeyChangeOrder"/>: an addition and an owner assignment of the same room run one at a time, and
    /// a release that fails does not turn a stored change into a failure. Under the lock the caller and the key are checked
    /// again (<see cref="DemandRecoveryKeyAsync"/>), and <paramref name="change"/> gets the key.
    /// </summary>
    public async Task RunRoomLockedAsync(int roomId, Func<RecoveryKeySettings, Task<bool>> change, Func<Task> afterChange)
    {
        var handle = await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetRecoveryRoomOwnerKey(tenantManager.GetCurrentTenantId(), roomId));

        await RecoveryKeyChangeOrder.RunAsync(handle, async () => (true, await change(await DemandRecoveryKeyAsync())), _ => afterChange(), logger.WarningRecoveryKeyLockReleaseFailed);
    }

    /// <summary>
    /// Records once for a whole call that it stored wraps for the key for <paramref name="fileIds"/>: the id of the key,
    /// the number of files and their ids; and tells the recovery administrators that the coverage changed.
    /// </summary>
    public async Task RecordWrapsStoredAsync<T>(Guid keyId, IReadOnlyCollection<T> fileIds)
    {
        if (fileIds.Count > 0)
        {
            messageService.Send(MessageAction.RecoveryKeyWrapsStored, MessageTarget.Create(keyId),
                [keyId.ToString(), FilesText(fileIds)]);

            await AnnounceCoverageAsync();
        }
    }

    /// <summary>
    /// Tells the portal owner and the recovery administrators now that wraps of the key were stored or deleted; a
    /// failure is logged and changes nothing of the call.
    /// </summary>
    private async Task AnnounceCoverageAsync()
    {
        try
        {
            var ownerId = tenantManager.GetCurrentTenant().OwnerId;
            var admins = RecoveryAdmins.Current(await ReadAdminsAsync(), ownerId, (await ActiveAdminsAsync()).Contains);

            await quotaSocketManager.ChangeRecoveryKeyCoverageAsync([ownerId, .. admins]);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.WarningRecoveryKeyCoverageSocketFailed(exception);
        }
    }

    /// <summary>
    /// The characters the base64 of a file key issued by <paramref name="senderId"/> has from <see cref="SenderTextStart"/>:
    /// bytes 1 to 15 of the id, which start on a whole group of base64. A query finds the keys of a sender by them.
    /// </summary>
    public static string SenderTextOf(Guid senderId) => Convert.ToBase64String(senderId.ToByteArray(bigEndian: true).AsSpan(1));

    private static bool IsIssuedByOneOf(List<string> senders, string fileKey) =>
        fileKey.Length >= SenderTextStart + SenderTextLength && senders.Contains(fileKey.Substring(SenderTextStart, SenderTextLength));

    /// <summary>The texts of every former key of the portal, by which a file key issued with one is told.</summary>
    private static List<string> FormerSendersOf(RecoveryKeySettings key) => [.. (key.FormerKeys ?? []).Select(f => SenderTextOf(f.Id))];

    /// <summary>
    /// Whether <paramref name="value"/> is a wrap for the key that <paramref name="makerId"/> may store: canonical base64
    /// of <see cref="WrapSize"/> bytes, format <see cref="WrapVersion"/>, the maker's id equal to <paramref name="makerId"/>.
    /// The server checks nothing else of it and cannot open it.
    /// </summary>
    public static bool IsWrapOf(string value, Guid makerId)
    {
        if (!CanonicalBase64.TryDecode(value, WrapSize, WrapSize, out var bytes) || bytes[4] != WrapVersion)
        {
            return false;
        }

        Span<byte> maker = stackalloc byte[16];
        makerId.TryWriteBytes(maker, bigEndian: true, out _);

        return bytes.AsSpan(WrapMakerOffset, 16).SequenceEqual(maker);
    }

    /// <summary>
    /// Whether the X25519 exchange with the public key of <see cref="PublicKeySize"/> bytes can give anything but the
    /// all-zero value. The key is read as the exchange reads it (RFC 7748): little-endian, the top bit cleared, reduced
    /// modulo p, so each point of small order is refused in every encoding.
    /// </summary>
    private static bool GivesUsableExchange(string publicKey)
    {
        var bytes = Convert.FromBase64String(publicKey);
        bytes[^1] &= 0x7f;

        return !_smallOrderPoints.Contains(new BigInteger(bytes, isUnsigned: true) % _fieldPrime);
    }
}
