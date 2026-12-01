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
/// The steps of <c>PUT api/2.0/files/deepLinkHandlingMode</c> that the stand cannot reach: a save the store refuses and
/// an announcement that fails. A refused save fails the call, writes no audit record, sends no event and leaves the
/// mode the next load of this process reads as it was, so a repeated call tries the save again. A failed announcement leaves
/// the stored, audited mode answered and logs a warning.
/// </summary>
/// <remarks>
/// The loaded settings come from a real FusionCache with the entry options of <c>SettingsManager.LoadAsync</c>, which
/// hands every load the instance it keeps (<see cref="SettingsCacheInstanceTests"/>). The save, the audit record and the
/// announcement are functions that count their calls.
/// </remarks>
public sealed class DeepLinkHandlingModeSaveTests : IDisposable
{
    private const string Key = "files-settings-of-a-user";
    private static readonly Guid _userId = Guid.Parse("8b1f9e0c-4f5a-4d7e-9a43-2c6e5b7d1a90");

    private readonly FusionCache _cache = new(new FusionCacheOptions());
    private readonly RecordingLogger _logger = new();
    private readonly List<FilesSettings> _saved = [];
    private bool _saveSucceeds = true;
    private int _saves;
    private int _audits;
    private int _announcements;
    private Exception? _announcementFailure;

    public void Dispose()
    {
        _cache.Dispose();
    }

    [Fact]
    public async Task SaveRefused_FailsWithoutAuditOrEvent_AndTheNextLoadReadsTheOldMode()
    {
        _saveSucceeds = false;

        var call = async () => await SetAsync(await LoadAsync(DeepLinkHandlingMode.Web), DeepLinkHandlingMode.App);

        var refused = (await call.Should().ThrowAsync<Exception>().WithMessage("The deep link handling mode could not be saved.")).Which;
        (await StatusTheApiAnswersAsync(refused)).Should().Be(StatusCodes.Status500InternalServerError);
        _audits.Should().Be(0);
        _announcements.Should().Be(0);
        (await LoadAsync(DeepLinkHandlingMode.Web)).DeepLinkHandlingModeSetting.Should().Be(DeepLinkHandlingMode.Web);
    }

    [Fact]
    public async Task SaveRefused_TheSameCallRepeated_TriesTheSaveAgain()
    {
        _saveSucceeds = false;
        var call = async () => await SetAsync(await LoadAsync(DeepLinkHandlingMode.Web), DeepLinkHandlingMode.App);
        await call.Should().ThrowAsync<Exception>();

        // the repeat is not taken for "nothing changed": it tries the save again and fails again, never a 200 with nothing stored
        await call.Should().ThrowAsync<Exception>();

        _saves.Should().Be(2);
        _audits.Should().Be(0);
    }

    [Fact]
    public async Task AnnouncementFails_TheModeIsStoredAuditedAndAnswered_AndAWarningLogged()
    {
        _announcementFailure = new HttpRequestException("the socket queue is gone");

        var answer = await SetAsync(await LoadAsync(DeepLinkHandlingMode.Web), DeepLinkHandlingMode.App);

        answer.Should().Be(DeepLinkHandlingMode.App);
        _saved.Should().ContainSingle().Which.DeepLinkHandlingModeSetting.Should().Be(DeepLinkHandlingMode.App);
        _audits.Should().Be(1);
        _announcements.Should().Be(1);
        _logger.Warnings.Should().Equal($"Could not announce the deep link handling mode App of user {_userId}");
    }

    [Fact]
    public async Task ModeChanged_SavesAuditsAndAnnouncesOnce()
    {
        var answer = await SetAsync(await LoadAsync(DeepLinkHandlingMode.Web), DeepLinkHandlingMode.App);

        answer.Should().Be(DeepLinkHandlingMode.App);
        _saves.Should().Be(1);
        _audits.Should().Be(1);
        _announcements.Should().Be(1);
        _logger.Warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, DeepLinkHandlingMode.ProvideChoice)]
    [InlineData(DeepLinkHandlingMode.App, DeepLinkHandlingMode.App)]
    public async Task SameMode_SavesAuditsAndAnnouncesNothing(DeepLinkHandlingMode? stored, DeepLinkHandlingMode value)
    {
        var answer = await SetAsync(await LoadAsync(stored), value);

        answer.Should().Be(value);
        _saves.Should().Be(0);
        _audits.Should().Be(0);
        _announcements.Should().Be(0);
    }

    [Fact]
    public async Task ProvideChoice_IsSavedAsTheAbsenceOfAMode()
    {
        await SetAsync(await LoadAsync(DeepLinkHandlingMode.App), DeepLinkHandlingMode.ProvideChoice);

        _saved.Should().ContainSingle().Which.DeepLinkHandlingModeSetting.Should().BeNull();
    }

    /// <summary>
    /// The status the API pipeline answers with: the exception is handed to the real <see cref="CustomExceptionHandler"/>.
    /// </summary>
    private static async Task<int> StatusTheApiAnswersAsync(Exception exception)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        var handled = await new CustomExceptionHandler(NullLogger<CustomExceptionHandler>.Instance)
            .TryHandleAsync(context, exception, TestContext.Current.CancellationToken);

        handled.Should().BeTrue();

        return context.Response.StatusCode;
    }

    private Task<DeepLinkHandlingMode> SetAsync(FilesSettings loaded, DeepLinkHandlingMode value)
    {
        return FilesSettingsHelper.SetDeepLinkHandlingModeAsync(
            loaded,
            value,
            settings =>
            {
                _saves++;

                if (_saveSucceeds)
                {
                    _saved.Add(settings);
                }

                return Task.FromResult(_saveSucceeds);
            },
            () => _audits++,
            () =>
            {
                _announcements++;

                return _announcementFailure is null ? Task.CompletedTask : Task.FromException(_announcementFailure);
            },
            _logger,
            _userId);
    }

    private async Task<FilesSettings> LoadAsync(DeepLinkHandlingMode? stored)
    {
        return await _cache.GetOrSetAsync<FilesSettings>(
            Key,
            (_, _) => Task.FromResult(new FilesSettings { DeepLinkHandlingModeSetting = stored }),
            options => options.SetDuration(TimeSpan.FromMinutes(5)).SetFailSafe(true),
            TestContext.Current.CancellationToken);
    }
}
