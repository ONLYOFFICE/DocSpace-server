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
/// What a fill of a form with field values accepts before it is queued, and what the fill script's report refuses
/// after the build: the editor submits no form with a required field empty, and a value the form has no place for
/// would otherwise be dropped without a word.
/// </summary>
public class DocumentBuilderFormFillerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FormOperationLock_ReleaseFails_PreservesTheOutcome(bool failWhileListing)
    {
        var handle = StubProxy<IDistributedLockHandle>.Create(new()
        {
            [nameof(IAsyncDisposable.DisposeAsync)] = _ => ValueTask.FromException(new IOException("release failed"))
        });
        var provider = StubProxy<IDistributedLockProvider>.Create(new()
        {
            [nameof(IDistributedLockProvider.TryAcquireFairLockAsync)] = _ => Task.FromResult(handle)
        });

        async Task<int> ListAsync()
        {
            await using var held = await FormOperationLock.AcquireAsync(provider, NullLogger.Instance, "form", cancellationToken: TestContext.Current.CancellationToken);
            if (failWhileListing)
            {
                throw new CustomHttpException(HttpStatusCode.BadGateway, "read failed");
            }

            return 42;
        }

        if (failWhileListing)
        {
            var failure = await Assert.ThrowsAsync<CustomHttpException>(ListAsync);
            failure.StatusCode.Should().Be(502);
        }
        else
        {
            (await ListAsync()).Should().Be(42);
        }
    }

    [Fact]
    public async Task FormOperationLock_ListingTimesOut_Returns429WithThePublicMessage()
    {
        var provider = StubProxy<IDistributedLockProvider>.Create(new()
        {
            [nameof(IDistributedLockProvider.TryAcquireFairLockAsync)] = _ =>
                throw new DistributedLockException(LockStatus.NotAcquired, "internal-key", 30_000)
        });

        var failure = await Assert.ThrowsAsync<CustomHttpException>(() =>
            FormOperationLock.AcquireAsync(provider, NullLogger.Instance, "internal-key", "Listing in progress", cancellationToken: TestContext.Current.CancellationToken));
        failure.StatusCode.Should().Be(429);
        failure.Message.Should().Be("Listing in progress");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1000)]
    public void SerializeFields_UpToTheLimit_IsAccepted(int count)
    {
        var fields = Enumerable.Range(0, count).ToDictionary(i => $"field{i}", i => $"value {i}");

        var serialized = DocumentBuilderFormFiller.SerializeFields(fields);

        JsonSerializer.Deserialize<Dictionary<string, string>>(serialized).Should().BeEquivalentTo(fields);
    }

    [Fact]
    public void SerializeFields_OverTheLimit_IsRefused()
    {
        var fields = Enumerable.Range(0, 1001).ToDictionary(i => $"field{i}", i => "x");

        var serialize = () => DocumentBuilderFormFiller.SerializeFields(fields);

        serialize.Should().Throw<ArgumentException>().Which.Message.Should().Contain("At most 1000 fields");
    }

    [Fact]
    public void SerializeFields_NoneOrNull_IsRefused()
    {
        ((Action)(() => DocumentBuilderFormFiller.SerializeFields(null))).Should().Throw<ArgumentException>();
        ((Action)(() => DocumentBuilderFormFiller.SerializeFields([]))).Should().Throw<ArgumentException>()
            .Which.Message.Should().Contain("at least one field");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void SerializeFields_BlankKey_IsRefused(string key)
    {
        var serialize = () => DocumentBuilderFormFiller.SerializeFields(new Dictionary<string, string> { [key] = "x" });

        serialize.Should().Throw<ArgumentException>().Which.Message.Should().Contain("must not be empty");
    }

    // {"text":"…"} adds 11 characters to the value
    private const int MaxSerializedLength = 2 * 1024 * 1024;

    [Fact]
    public void SerializeFields_AtTheLengthLimit_IsAccepted()
    {
        var serialized = DocumentBuilderFormFiller.SerializeFields(new Dictionary<string, string> { ["text"] = new('a', MaxSerializedLength - 11) });

        serialized.Length.Should().Be(MaxSerializedLength);
    }

    [Fact]
    public void SerializeFields_OneOverTheLengthLimit_IsRefused()
    {
        var serialize = () => DocumentBuilderFormFiller.SerializeFields(new Dictionary<string, string> { ["text"] = new('a', MaxSerializedLength - 10) });

        serialize.Should().Throw<ArgumentException>().Which.Message.Should().Contain("too long");
    }

    [Fact]
    public void CheckFilled_NothingReported_IsAccepted()
    {
        var check = () => DocumentBuilderFormFiller.CheckFilled(new FillResult { Unknown = [], Unsupported = [], Unmatched = [], Missing = [] }, true);

        check.Should().NotThrow();
    }

    [Fact]
    public void CheckFilled_ListsLeftOut_IsAccepted()
    {
        var check = () => DocumentBuilderFormFiller.CheckFilled(new FillResult(), true);

        check.Should().NotThrow();
    }

    [Theory]
    [InlineData("unknown", "has no field with the key \"a\", \"b\"")]
    [InlineData("unsupported", "A picture, a signature, a button or a read-only field cannot be filled this way: \"a\", \"b\"")]
    [InlineData("unmatched", "No radio button of \"a\", \"b\" has the choice given")]
    [InlineData("missing", "Required fields are left empty: \"a\", \"b\"")]
    public void CheckFilled_AnyKeyReported_IsRefusedWithTheKeys(string list, string message)
    {
        List<string> keys = ["a", "b"];
        var result = list switch
        {
            "unknown" => new FillResult { Unknown = keys },
            "unsupported" => new FillResult { Unsupported = keys },
            "unmatched" => new FillResult { Unmatched = keys },
            _ => new FillResult { Missing = keys }
        };

        var check = () => DocumentBuilderFormFiller.CheckFilled(result, true);

        check.Should().Throw<ArgumentException>().Which.Message.Should().Contain(message);
    }

    [Fact]
    public void CheckFilled_FieldsOfAnotherRole_AreRefusedWithTheKeys()
    {
        var check = () => DocumentBuilderFormFiller.CheckFilled(new FillResult { Foreign = ["a", "b"] }, true);

        check.Should().Throw<ArgumentException>().Which.Message.Should().Contain("The fields of another role cannot be filled: \"a\", \"b\"");
    }

    [Theory]
    [InlineData(true, "filled.pdf")]
    [InlineData(false, "filledform.pdf")]
    public void GetFilledFileName_PlainPdfTakesTheSavedPdf_FormTakesTheSavedPdfForm(bool plainPdf, string expected)
    {
        DocumentBuilderFormFiller.GetFilledFileName(plainPdf).Should().Be(expected);
    }

    [Theory]
    [InlineData(true, "pdf")]
    [InlineData(false, "form")]
    public void GetSaveFormat_PlainPdfStaysPdf_FormStaysPdfForm(bool plainPdf, string expected)
    {
        DocumentBuilderFormFiller.GetSaveFormat(plainPdf).Should().Be(expected);
    }

    [Fact]
    public void CheckFilled_RolesUnsupported_IsRefused()
    {
        var check = () => DocumentBuilderFormFiller.CheckFilled(new FillResult { RolesUnsupported = true }, true);

        check.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("cannot tell which fields belong to a role");
    }

    private static readonly Guid _me = Guid.NewGuid();
    private static readonly Guid _other = Guid.NewGuid();

    private static FormRole Role(string name, int sequence, Guid user, bool submitted = false) =>
        new() { RoleName = name, Sequence = sequence, UserId = user, Submitted = submitted };

    [Fact]
    public void FormRoleQueue_NoRoles_FillsWithoutRoleAndCompletesNothing()
    {
        FormRoleQueue.Decide([], _me, null)
            .Should().BeEquivalentTo(new { Refusal = RoleTurnRefusal.None, RoleName = (string?)null, Completes = false, NextSequence = FormRoleTurn.NoNext });
    }

    [Fact]
    public void FormRoleQueue_Stopped_IsRefused()
    {
        FormRoleQueue.Decide([Role("A", 1, _me)], _me, DateTime.UtcNow)
            .Refusal.Should().Be(RoleTurnRefusal.Stopped);
    }

    [Fact]
    public void FormRoleQueue_StopDateMinValue_IsNotStopped()
    {
        FormRoleQueue.Decide([Role("A", 1, _me)], _me, DateTime.MinValue)
            .Refusal.Should().Be(RoleTurnRefusal.None);
    }

    [Fact]
    public void FormRoleQueue_EveryRoleSubmitted_IsCompleted()
    {
        FormRoleQueue.Decide([Role("A", 1, _me, true), Role("B", 2, _other, true)], _me, null)
            .Refusal.Should().Be(RoleTurnRefusal.Completed);
    }

    [Fact]
    public void FormRoleQueue_MyRoleAtALaterStep_IsNotMyTurn()
    {
        FormRoleQueue.Decide([Role("A", 1, _other), Role("B", 2, _me)], _me, null)
            .Refusal.Should().Be(RoleTurnRefusal.NotYourTurn);
    }

    [Fact]
    public void FormRoleQueue_NoRoleOfMine_IsNotMyTurn()
    {
        FormRoleQueue.Decide([Role("A", 1, _other)], _me, null)
            .Refusal.Should().Be(RoleTurnRefusal.NotYourTurn);
    }

    [Fact]
    public void FormRoleQueue_MyRoleAtTheStepWithARoleAfterIt_FillsWithoutCompleting()
    {
        FormRoleQueue.Decide([Role("B", 2, _other), Role("A", 1, _me)], _me, null)
            .Should().BeEquivalentTo(new { Refusal = RoleTurnRefusal.None, RoleName = "A", Completes = false });
    }

    [Fact]
    public void FormRoleQueue_LastRole_Completes()
    {
        FormRoleQueue.Decide([Role("A", 1, _other, true), Role("B", 2, _me)], _me, null)
            .Should().BeEquivalentTo(new { Refusal = RoleTurnRefusal.None, RoleName = "B", Completes = true });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void FormRoleQueue_LastRoleSharedWithAnotherUser_CompletesOnlyAfterThem(bool otherSubmitted, bool completes)
    {
        FormRoleQueue.Decide([Role("B", 2, _other, otherSubmitted), Role("B", 2, _me)], _me, null)
            .Completes.Should().Be(completes);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void FormRoleQueue_RoleSharedWithAnotherUserBeforeTheLastStep_IsFilledOnlyAfterThem(bool otherSubmitted, bool roleFilled)
    {
        var turn = FormRoleQueue.Decide([Role("A", 1, _other, otherSubmitted), Role("A", 1, _me), Role("B", 2, _other)], _me, null);

        turn.RoleName.Should().Be("A");
        turn.RoleFilled.Should().Be(roleFilled);
        turn.Completes.Should().BeFalse();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void FormRoleQueue_LastRoleSharedWithAnotherUser_IsFilledOnlyAfterThem(bool otherSubmitted, bool roleFilled)
    {
        FormRoleQueue.Decide([Role("B", 2, _other, otherSubmitted), Role("B", 2, _me)], _me, null)
            .RoleFilled.Should().Be(roleFilled);
    }

    [Fact]
    public void FormRoleQueue_NoRoles_FillsNoRole()
    {
        FormRoleQueue.Decide([], _me, null).RoleFilled.Should().BeFalse();
    }

    [Fact]
    public void FormRoleQueue_Refused_FillsNoRole()
    {
        FormRoleQueue.Decide([Role("A", 1, _other), Role("B", 2, _me)], _me, null).RoleFilled.Should().BeFalse();
    }

    [Fact]
    public async Task CreateFillScript_FillsEveryPlaceholderOfTheTemplate()
    {
        var template = await DocumentBuilderScriptHelper.ReadTemplateFromEmbeddedResource("FillFormFields.docbuilder");

        var script = DocumentBuilderFormFiller.CreateFillScript(template!, "http://ds/form.pdf", "A", true, true, false);

        script.Should().NotContain("${");
        script.Should().Contain("var roleFilled = true;").And.Contain("var completes = false;").And.Contain("var submit = true;");
    }

    [Fact]
    public void FormRoleQueue_MyRoleWithTwoLaterSteps_PassesTheTurnToTheUsersOfTheNextOne()
    {
        var third = Guid.NewGuid();

        var turn = FormRoleQueue.Decide([Role("C", 3, _other), Role("B", 2, third), Role("B", 2, _other), Role("A", 1, _me)], _me, null);

        turn.NextSequence.Should().Be(2);
        turn.NextUserIds.Should().BeEquivalentTo([third, _other]);
        turn.Completes.Should().BeFalse();
    }

    [Fact]
    public void FormRoleQueue_AnotherUserOfMyRoleNotSubmitted_PassesTheTurnToNobody()
    {
        var turn = FormRoleQueue.Decide([Role("A", 1, _other), Role("A", 1, _me), Role("B", 2, _other)], _me, null);

        turn.RoleName.Should().Be("A");
        turn.NextSequence.Should().Be(FormRoleTurn.NoNext);
        turn.NextUserIds.Should().BeEmpty();
    }

    [Fact]
    public void FormRoleQueue_Refused_HasNoRole()
    {
        FormRoleQueue.Decide([Role("A", 1, _other), Role("B", 2, _me)], _me, null)
            .Should().BeEquivalentTo(new { Role = (FormRole?)null, Completes = false, NextSequence = FormRoleTurn.NoNext });
    }

    // the role the submission marks is the stored one, so that the editor's submission saves it
    [Fact]
    public void FormRoleQueue_Role_IsTheGivenInstance()
    {
        var mine = Role("A", 1, _me);

        FormRoleQueue.Decide([mine, Role("B", 2, _other)], _me, null).Role.Should().BeSameAs(mine);
    }

    [Fact]
    public void FormRoleQueue_TwoRolesOfMine_TakesTheEarlierOne()
    {
        FormRoleQueue.Decide([Role("B", 2, _me), Role("A", 1, _me)], _me, null)
            .Should().BeEquivalentTo(new { Refusal = RoleTurnRefusal.None, RoleName = "A", Completes = false });
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CheckFilled_RequiredFieldsEmpty_AreRefusedOnlyOnSubmit(bool submit)
    {
        var check = () => DocumentBuilderFormFiller.CheckFilled(new FillResult { Missing = ["a"] }, submit);

        if (submit)
        {
            check.Should().Throw<ArgumentException>().Which.Message.Should().Contain("Required fields are left empty: \"a\"");
        }
        else
        {
            check.Should().NotThrow();
        }
    }

    [Fact]
    public void CheckFilled_SavedWithoutSubmit_StillRefusesAnUnknownKey()
    {
        var check = () => DocumentBuilderFormFiller.CheckFilled(new FillResult { Unknown = ["a"] }, false);

        check.Should().Throw<ArgumentException>().Which.Message.Should().Contain("has no field with the key \"a\"");
    }

    [Theory]
    [InlineData(FolderType.FillingFormsRoom)]
    [InlineData(FolderType.VirtualDataRoom)]
    public void CheckSubmittable_RoomForms_CanBeSubmitted(FolderType roomType)
    {
        var check = () => DocumentBuilderFormFiller.CheckSubmittable(roomType, true);

        check.Should().NotThrow();
    }

    [Fact]
    public void CheckSubmittable_MyDocuments_IsRefusedOnSubmitOnly()
    {
        ((Action)(() => DocumentBuilderFormFiller.CheckSubmittable(FolderType.USER, true))).Should().Throw<ArgumentException>()
            .Which.Message.Should().Contain("cannot be submitted");
        ((Action)(() => DocumentBuilderFormFiller.CheckSubmittable(FolderType.USER, false))).Should().NotThrow();
    }

    [Fact]
    public void CreateSubmitSign_NamesTheReasonAndThePortalHost()
    {
        var sign = DocumentBuilderFormFiller.CreateSubmitSign("https://portal.example.com/");

        sign.Reason.Should().Be("Form submitted");
        sign.Location.Should().Be("portal.example.com");
    }
    [Fact]
    public void CheckFilled_ValueThatDoesNotFitItsField_IsRefusedWithTheKeys()
    {
        var check = () => DocumentBuilderFormFiller.CheckFilled(new FillResult { Invalid = ["approved", "start"] }, false);

        check.Should().Throw<ArgumentException>().Which.Message.Should().Contain("A value does not fit its field: \"approved\", \"start\"");
    }

    private static readonly DateTime _savedOn = new(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
    private static readonly FormFileStamp _stamp = new(3, _savedOn, 1000, 7);

    [Fact]
    public void CheckUnchanged_SameVersionAndRole_IsAccepted()
    {
        var check = () => DocumentBuilderFormFiller.CheckUnchanged(_stamp, _stamp with { }, "Manager", "Manager", true, true, true, true);

        check.Should().NotThrow();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void CheckUnchanged_AnotherVersionSavedDuringTheBuild_IsRefused(int currentVersion)
    {
        var check = () => DocumentBuilderFormFiller.CheckUnchanged(_stamp, _stamp with { Version = currentVersion }, null, null, false, false, false, false);

        check.Should().Throw<InvalidOperationException>().Which.Message.Should().Be("The form was changed while it was being filled: fill it again");
    }

    [Fact]
    public void CheckUnchanged_FormMovedDuringTheBuild_IsRefused()
    {
        var file = new ASC.Files.Core.File<int>(null!) { ParentId = 7 };
        var built = FormFileStamp.Of(file);
        file.ParentId = 8;

        var check = () => DocumentBuilderFormFiller.CheckUnchanged(built, FormFileStamp.Of(file), null, null, false, false, false, false);

        check.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("form was changed");
    }

    [Fact]
    public void CheckSameLocation_SamePlaceAndForm_IsAccepted()
    {
        var check = () => DocumentBuilderFormFiller.CheckSameLocation(
            DocumentBuilderFormFiller.FillMode.VirtualDataRoom, 10, 1, DocumentBuilderFormFiller.FillMode.VirtualDataRoom, 10, 1);

        check.Should().NotThrow();
    }

    [Theory]
    [InlineData(DocumentBuilderFormFiller.FillMode.FillingRoom, 10, 1)]
    [InlineData(DocumentBuilderFormFiller.FillMode.VirtualDataRoom, 11, 1)]
    [InlineData(DocumentBuilderFormFiller.FillMode.VirtualDataRoom, null, 1)]
    [InlineData(DocumentBuilderFormFiller.FillMode.VirtualDataRoom, 10, 2)]
    public void CheckSameLocation_ModeRoomOrFormChangedDuringTheBuild_IsRefused(DocumentBuilderFormFiller.FillMode currentMode, int? currentRoomId, int currentFormId)
    {
        var check = () => DocumentBuilderFormFiller.CheckSameLocation(
            DocumentBuilderFormFiller.FillMode.VirtualDataRoom, 10, 1, currentMode, currentRoomId, currentFormId);

        check.Should().Throw<InvalidOperationException>().Which.Message
            .Should().Be("The location or source of the form changed while it was being filled: fill it again");
    }

    [Fact]
    public void ShouldDiscardFailedDraft_LinkedUnchangedInTheBuiltRoom_IsDiscarded()
    {
        DocumentBuilderFormFiller.ShouldDiscardFailedDraft(true, _stamp, _stamp, 10, 10).Should().BeTrue();
    }

    [Theory]
    [InlineData(false, false, false, 10)]
    [InlineData(true, true, false, 10)]
    [InlineData(true, false, true, 10)]
    [InlineData(true, false, false, 11)]
    [InlineData(true, false, false, null)]
    public void ShouldDiscardFailedDraft_UnlinkedGoneChangedOrMoved_IsKept(bool linked, bool gone, bool changed, int? currentRoomId)
    {
        var current = gone ? null : changed ? _stamp with { ContentLength = _stamp.ContentLength + 1 } : _stamp;

        DocumentBuilderFormFiller.ShouldDiscardFailedDraft(linked, _stamp, current, currentRoomId, 10).Should().BeFalse();
    }

    [Fact]
    public void GetFillErrorMessage_LockNotAcquired_HidesTheLockKey()
    {
        var message = DocumentBuilderFormFiller.GetFillErrorMessage(new DistributedLockException(LockStatus.NotAcquired, "123_vdrsubmit", 30_000));

        message.Should().Be("The form is busy: try again later");
    }

    [Fact]
    public void GetFillErrorMessage_OtherFailure_KeepsItsMessage()
    {
        DocumentBuilderFormFiller.GetFillErrorMessage(new InvalidOperationException("The form was changed")).Should().Be("The form was changed");
    }

    // a save over a version saved by forcesave keeps its number (EntryManager.SaveEditingAsync, replaceVersion)
    [Fact]
    public void CheckUnchanged_SameVersionSavedAgainLaterDuringTheBuild_IsRefused()
    {
        var check = () => DocumentBuilderFormFiller.CheckUnchanged(_stamp, _stamp with { ModifiedOn = _savedOn.AddSeconds(1) }, null, null, false, false, false, false);

        check.Should().Throw<InvalidOperationException>().Which.Message.Should().Be("The form was changed while it was being filled: fill it again");
    }

    [Fact]
    public void CheckUnchanged_SameVersionSavedAgainInTheSameSecondWithAnotherSize_IsRefused()
    {
        var check = () => DocumentBuilderFormFiller.CheckUnchanged(_stamp, _stamp with { ContentLength = 1001 }, null, null, false, false, false, false);

        check.Should().Throw<InvalidOperationException>().Which.Message.Should().Be("The form was changed while it was being filled: fill it again");
    }

    [Theory]
    [InlineData("Manager", "Accountant")]
    [InlineData("Manager", null)]
    [InlineData(null, "Manager")]
    public void CheckUnchanged_TurnOfTheRolesMoved_IsRefused(string? builtRole, string? currentRole)
    {
        var check = () => DocumentBuilderFormFiller.CheckUnchanged(_stamp, _stamp, builtRole, currentRole, false, false, false, false);

        check.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("turn of the roles changed");
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CheckUnchanged_SubmissionNoLongerCompletesOrNowCompletes_IsRefused(bool builtCompletes, bool currentCompletes)
    {
        var check = () => DocumentBuilderFormFiller.CheckUnchanged(_stamp, _stamp, "Manager", "Manager", true, true, builtCompletes, currentCompletes);

        check.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("turn of the roles changed");
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CheckUnchanged_SubmissionNoLongerFillsOrNowFillsItsRole_IsRefused(bool builtRoleFilled, bool currentRoleFilled)
    {
        var check = () => DocumentBuilderFormFiller.CheckUnchanged(_stamp, _stamp, "Manager", "Manager", builtRoleFilled, currentRoleFilled, false, false);

        check.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("turn of the roles changed");
    }

    [Theory]
    [InlineData(null, "null")]
    [InlineData("", "String.fromCharCode()")]
    [InlineData("A\"\\b", "String.fromCharCode(65,34,92,98)")]
    public void ToScriptString_WritesNoQuoteOrBackslashIntoTheScript(string? value, string expected)
    {
        DocumentBuilderFormFiller.ToScriptString(value).Should().Be(expected);
    }

    [Fact]
    public void DecideOwnRoles_FormWithoutRoles_EveryFieldIsTheCallers()
    {
        DocumentBuilderFormFiller.DecideOwnRoles([], Guid.NewGuid()).Should().BeNull();
        DocumentBuilderFormFiller.IsOwn("Manager", null).Should().BeTrue();
        DocumentBuilderFormFiller.IsOwn(null, null).Should().BeTrue();
    }

    [Fact]
    public void DecideOwnRoles_RolesOfOthersOnly_LeavesTheCallerNoField()
    {
        var own = DocumentBuilderFormFiller.DecideOwnRoles([new FormRole { RoleName = "Manager", UserId = Guid.NewGuid() }], Guid.NewGuid());

        own.Should().BeEmpty();
        DocumentBuilderFormFiller.IsOwn("Manager", own).Should().BeFalse();
    }

    [Fact]
    public void DecideOwnRoles_CallersRoles_AreTheFieldsOfThoseRolesOnly()
    {
        var user = Guid.NewGuid();
        var roles = new List<FormRole>
        {
            new() { RoleName = "Employee", UserId = user },
            new() { RoleName = "Manager", UserId = Guid.NewGuid() },
            new() { RoleName = "Accountant", UserId = user }
        };

        var own = DocumentBuilderFormFiller.DecideOwnRoles(roles, user);

        own.Should().BeEquivalentTo(["Employee", "Accountant"]);
        DocumentBuilderFormFiller.IsOwn("Employee", own).Should().BeTrue();
        DocumentBuilderFormFiller.IsOwn("employee", own).Should().BeFalse();
        DocumentBuilderFormFiller.IsOwn("Manager", own).Should().BeFalse();
        DocumentBuilderFormFiller.IsOwn(null, own).Should().BeFalse();
    }

    [Theory]
    [InlineData("textForm", FormFieldType.Text, true)]
    [InlineData("complexForm", FormFieldType.Complex, true)]
    [InlineData("checkBoxForm", FormFieldType.CheckBox, true)]
    [InlineData("radioButtonForm", FormFieldType.RadioButton, true)]
    [InlineData("comboBoxForm", FormFieldType.ComboBox, true)]
    [InlineData("dropDownForm", FormFieldType.DropDown, true)]
    [InlineData("dateForm", FormFieldType.Date, true)]
    [InlineData("pictureForm", FormFieldType.Picture, false)]
    [InlineData("signatureForm", FormFieldType.Signature, false)]
    [InlineData("labelForm", FormFieldType.Other, false)]
    [InlineData(null, FormFieldType.Other, false)]
    public void ToFieldType_BuilderType_IsMappedAndOnlyTheKindsTheFillSetsAreFillable(string? builderType, FormFieldType expected, bool fillable)
    {
        var type = DocumentBuilderFormFiller.ToFieldType(builderType);

        type.Should().Be(expected);
        DocumentBuilderFormFiller.IsFillable(type).Should().Be(fillable);
    }

    [Theory]
    [InlineData(FormFieldType.Text, false, "name", true)]
    [InlineData(FormFieldType.Text, true, "name", false)]
    [InlineData(FormFieldType.Picture, false, "photo", false)]
    [InlineData(FormFieldType.Text, false, "", false)]
    [InlineData(FormFieldType.Text, false, "  ", false)]
    [InlineData(FormFieldType.Text, false, null, false)]
    public void IsFillable_ReadOnlyOrBlankKeyOrUnsupportedKind_IsNotFillable(FormFieldType type, bool readOnly, string? key, bool expected)
    {
        DocumentBuilderFormFiller.IsFillable(type, readOnly, key).Should().Be(expected);
    }

    [Fact]
    public void IsMine_RoleOfTheCallerHasTheTurn_OnlyThatRolesFieldsAreMine()
    {
        var own = new HashSet<string>(StringComparer.Ordinal) { "Employee", "Accountant" };

        DocumentBuilderFormFiller.IsMine("Employee", own, "Employee").Should().BeTrue();
        DocumentBuilderFormFiller.IsMine("Accountant", own, "Employee").Should().BeFalse();
        DocumentBuilderFormFiller.IsMine(null, own, "Employee").Should().BeFalse();
    }

    [Fact]
    public void IsMine_NoTurnOfTheCaller_EveryRoleOfTheCallerIsMine()
    {
        var own = new HashSet<string>(StringComparer.Ordinal) { "Employee", "Accountant" };

        DocumentBuilderFormFiller.IsMine("Accountant", own, null).Should().BeTrue();
        DocumentBuilderFormFiller.IsMine("Manager", own, null).Should().BeFalse();
        DocumentBuilderFormFiller.IsMine("Manager", null, null).Should().BeTrue();
    }

    [Fact]
    public void GetFieldsCacheKey_TenantVersionOrModificationDiffer_KeysDiffer()
    {
        var modified = new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);
        var key = DocumentBuilderFormFiller.GetFieldsCacheKey(1, 10, 2, modified);

        key.Should().Contain("1formfields10");
        DocumentBuilderFormFiller.GetFieldsCacheKey(2, 10, 2, modified).Should().NotBe(key);
        DocumentBuilderFormFiller.GetFieldsCacheKey(1, 10, 3, modified).Should().NotBe(key);
        DocumentBuilderFormFiller.GetFieldsCacheKey(1, 10, 2, modified.AddTicks(1)).Should().NotBe(key);
        DocumentBuilderFormFiller.GetFieldsCacheKey(1, 10, 2, modified).Should().Be(key);
    }

    [Fact]
    public void GetFieldsFileLockKey_TenantOrFileDiffer_KeysDifferAndNeverMatchAUserLock()
    {
        var key = DocumentBuilderFormFiller.GetFieldsFileLockKey(1, 10);

        DocumentBuilderFormFiller.GetFieldsFileLockKey(2, 10).Should().NotBe(key);
        DocumentBuilderFormFiller.GetFieldsFileLockKey(1, 11).Should().NotBe(key);
        DocumentBuilderFormFiller.GetFieldsFileLockKey(1, 10).Should().Be(key);
        DocumentBuilderFormFiller.GetFieldsLockKey(1, Guid.Empty).Should().NotBe(key);
    }

    // the remarks of GET docs/formFields and its 502 text state the time
    [Fact]
    public void ListFieldsTimeout_IsTwoMinutes()
    {
        DocumentBuilderFormFiller.ListFieldsTimeout.Should().Be(TimeSpan.FromMinutes(2));
    }

    // the commit e6cc9a6b84 and the PR state the limit
    [Fact]
    public void MaxResultLength_Is16Megabytes()
    {
        FormFieldsExtractor.MaxResultLength.Should().Be(16 * 1024 * 1024);
    }

    [Fact]
    public async Task TakeWarningTurnAsync_SecondFailureWithinTheInterval_IsNotLogged()
    {
        using var cache = new FusionCache(new FusionCacheOptions());

        (await DocumentBuilderFormFiller.TakeWarningTurnAsync(cache, "1formfieldswarned", TimeSpan.FromMinutes(10))).Should().BeTrue();
        (await DocumentBuilderFormFiller.TakeWarningTurnAsync(cache, "1formfieldswarned", TimeSpan.FromMinutes(10))).Should().BeFalse();
        (await DocumentBuilderFormFiller.TakeWarningTurnAsync(cache, "2formfieldswarned", TimeSpan.FromMinutes(10))).Should().BeTrue();
    }

    [Fact]
    public async Task TakeWarningTurnAsync_IntervalOver_IsLoggedAgain()
    {
        using var cache = new FusionCache(new FusionCacheOptions());

        (await DocumentBuilderFormFiller.TakeWarningTurnAsync(cache, "1formfieldswarned", TimeSpan.FromMilliseconds(50))).Should().BeTrue();
        await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);

        (await DocumentBuilderFormFiller.TakeWarningTurnAsync(cache, "1formfieldswarned", TimeSpan.FromMilliseconds(50))).Should().BeTrue();
    }

    // the holder of the file lock only reads the form, so a listing of the same form waits for its build and the copy
    [Fact]
    public void SameFileListingWait_IsTheBuildTimeAndAMinute()
    {
        DocumentBuilderFormFiller.SameFileListingWait.Should().Be(DocumentBuilderFormFiller.ListFieldsTimeout + TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void GetFieldsWarningCacheKey_FailuresOfTheService_ShareOneMarkPerPortal()
    {
        var timeout = DocumentBuilderFormFiller.GetFieldsWarningCacheKey(1, 10, new TimeoutException());

        DocumentBuilderFormFiller.GetFieldsWarningCacheKey(1, 11, new HttpRequestException()).Should().Be(timeout);
        DocumentBuilderFormFiller.GetFieldsWarningCacheKey(2, 10, new TimeoutException()).Should().NotBe(timeout);
    }

    [Fact]
    public void GetFieldsWarningCacheKey_AnswersThatDoNotRead_HaveAMarkPerFile()
    {
        var service = DocumentBuilderFormFiller.GetFieldsWarningCacheKey(1, 10, new TimeoutException());
        var answer = DocumentBuilderFormFiller.GetFieldsWarningCacheKey(1, 10, new JsonException());

        answer.Should().NotBe(service);
        DocumentBuilderFormFiller.GetFieldsWarningCacheKey(1, 11, new JsonException()).Should().NotBe(answer);
        DocumentBuilderFormFiller.GetFieldsWarningCacheKey(1, 10, new InvalidOperationException()).Should().Be(answer);
    }

    [Fact]
    public void FormSubmissionClaim_TurnAsBuilt_Matches()
    {
        var turn = FormRoleQueue.Decide([Role("A", 1, _me), Role("B", 2, _other)], _me, null);

        new FormSubmissionClaim("A", true, false).Matches(turn).Should().BeTrue();
    }

    [Fact]
    public void FormSubmissionClaim_TurnMovedMeanwhile_DoesNotMatch()
    {
        // built while another user of the role had not submitted; that user submitted from the editor meanwhile
        var claim = new FormSubmissionClaim("A", false, false);
        var nextAssignee = Guid.NewGuid();
        var turn = FormRoleQueue.Decide([Role("A", 1, _me), Role("A", 1, _other, true), Role("B", 2, nextAssignee)], _me, null);

        claim.Matches(turn).Should().BeFalse();
    }

    [Fact]
    public void FormSubmissionClaim_CompletingTurnNoLongerCompletes_DoesNotMatch()
    {
        var claim = new FormSubmissionClaim("A", true, true);
        var turn = FormRoleQueue.Decide([Role("A", 1, _me), Role("B", 2, _other)], _me, null);

        claim.Matches(turn).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FormSubmissionClaim_BuiltWithoutRoles_OtherUsersTurnOrCompletedFormDoesNotMatch(bool submitted)
    {
        var claim = new FormSubmissionClaim(null, false, false);
        var turn = FormRoleQueue.Decide([Role("A", 1, _other, submitted)], _me, null);

        claim.Matches(turn).Should().BeFalse();
    }

    [Fact]
    public void FormSubmissionClaim_RolesRemovedMeanwhile_OnlyARolelessClaimMatches()
    {
        var turn = FormRoleQueue.Decide([], _me, null);

        new FormSubmissionClaim("A", true, true).Matches(turn).Should().BeFalse();
        new FormSubmissionClaim(null, false, false).Matches(turn).Should().BeTrue();
    }

    [Fact]
    public void FormSubmissionClaim_NoTurnOfTheCallerAnyMore_DoesNotMatch()
    {
        var claim = new FormSubmissionClaim("A", true, true);
        var turn = FormRoleQueue.Decide([Role("A", 1, _me, true)], _me, null);

        claim.Matches(turn).Should().BeFalse();
    }
}
