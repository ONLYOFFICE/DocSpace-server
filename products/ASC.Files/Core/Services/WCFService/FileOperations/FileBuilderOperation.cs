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

namespace ASC.Web.Files.Services.WCFService.FileOperations;

[ProtoContract]
public record FileBuilderOutputData
{
    [ProtoMember(1)]
    public int? FileId { get; set; }

    [ProtoMember(2)]
    public int? FolderId { get; set; }

    [ProtoMember(3)]
    public string Title { get; set; }
}

[ProtoContract]
public record FileBuilderOperationData<T> : FileOperationData<T>
{
    [ProtoMember(8)]
    public string Script { get; set; }

    [ProtoMember(9)]
    public int? FolderId { get; set; }

    [ProtoMember(10)]
    public Dictionary<string, FileBuilderOutputData> Outputs { get; set; }

    [ProtoMember(11)]
    public string Argument { get; set; }

    [ProtoMember(12)]
    public string BaseUri { get; set; }

    /// <summary>
    /// The form to fill with the values in <see cref="Argument"/>; set, the operation runs the portal's own fill
    /// script and <see cref="Script"/> is empty.
    /// </summary>
    [ProtoMember(13)]
    public int? FormId { get; set; }

    /// <summary>
    /// With <see cref="FormId"/>: the filled form is submitted, not only saved.
    /// </summary>
    [ProtoMember(14)]
    public bool Submit { get; set; }

    public FileBuilderOperationData()
    {

    }

    public FileBuilderOperationData(
        IEnumerable<T> folders,
        IEnumerable<T> files,
        string script,
        int? folderId,
        Dictionary<string, FileBuilderOutputData> outputs,
        string argument,
        string baseUri,
        int tenantId,
        Guid userId,
        IDictionary<string, string> headers,
        ExternalSessionSnapshot sessionSnapshot,
        bool holdResult = true) : base(folders, files, tenantId, userId, headers, sessionSnapshot, holdResult)
    {
        Script = script;
        FolderId = folderId;
        Outputs = outputs;
        Argument = argument;
        BaseUri = baseUri;
    }

    // the script may carry document content, so it stays out of the logged event
    protected override bool PrintMembers(StringBuilder builder)
    {
        if (base.PrintMembers(builder))
        {
            builder.Append(", ");
        }

        builder.Append("FolderId = ").Append(FolderId).Append(", FormId = ").Append(FormId).Append(", Submit = ").Append(Submit);

        return true;
    }
}

[Transient]
public class FileBuilderOperation : ComposeFileOperation<FileBuilderOperationData<string>, FileBuilderOperationData<int>>
{
    // how long the queue keeps a task that publishes nothing; a run publishes more often, see HeartbeatIntervalMs
    public const int TimeUntilUnregisterInSeconds = 60 * 11;

    public override FileOperationType FileOperationType { get; set; } = FileOperationType.Build;
    public FileBuilderOperation() { }
    public FileBuilderOperation(IServiceProvider serviceProvider) : base(serviceProvider) { }

    public override Task RunJob(CancellationToken cancellationToken)
    {
        DaoOperation = new FileBuilderOperation<int>(_serviceProvider, Data);
        ThirdPartyOperation = new FileBuilderOperation<string>(_serviceProvider, ThirdPartyData);

        return base.RunJob(cancellationToken);
    }
}

internal class FileBuilderOperation<T>(IServiceProvider serviceProvider, FileBuilderOperationData<T> data) : FileOperation<FileBuilderOperationData<T>, T>(serviceProvider, data)
{
    private readonly FileBuilderOperationData<T> _data = data;
    public override FileOperationType FileOperationType { get; set; } = FileOperationType.Build;

    private const long HeartbeatIntervalMs = FileBuilderOperation.TimeUntilUnregisterInSeconds * 1000L / 10;
    private long _lastHeartbeatAt;

    protected override int InitTotalProgressSteps()
    {
        return Files.Count + Folders.Count > 0 ? 1 : 0;
    }

    protected override async Task DoJob(AsyncServiceScope serviceScope)
    {
        if (!string.IsNullOrEmpty(_data.BaseUri))
        {
            // two scoped instances: links built through the base one (external share links of a draft) are checked
            // against the portal address of the other by the URL shortener
            serviceScope.ServiceProvider.GetRequiredService<CommonLinkUtility>().ServerUri = _data.BaseUri;
            serviceScope.ServiceProvider.GetRequiredService<BaseCommonLinkUtility>().ServerUri = _data.BaseUri;
        }

        var runner = serviceScope.ServiceProvider.GetRequiredService<DocumentBuilderScriptRunner>();
        List<File<int>> saved = [];

        try
        {
            // the window runs from the web-side publication, the wait for a worker slot included
            _lastHeartbeatAt = Environment.TickCount64;
            await PublishChanges();

            if (_data.FormId is { } formId)
            {
                var filler = serviceScope.ServiceProvider.GetRequiredService<DocumentBuilderFormFiller>();
                saved.Add(await filler.FillAsync(formId, _data.Argument, _data.Submit, _data.BaseUri, Headers, HeartbeatAsync, CancellationToken));
            }
            else
            {
                await runner.RunAsync(_data.Script, _data.FolderId, _data.Outputs, _data.Argument, Headers, saved, HeartbeatAsync, CancellationToken);
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or AuthorizingException or FileNotFoundException or DirectoryNotFoundException))
        {
            // the base job only logs other errors, but the caller has to see why the build failed
            Err = _data.FormId.HasValue ? DocumentBuilderFormFiller.GetFillErrorMessage(e) : e.Message;
            Logger.ErrorWithException(e);
        }
        finally
        {
            // files saved before a failure are reported too
            Result = string.Join(SplitChar, saved.Select(f => "file_" + f.Id));
            IncrementProgress();
        }
    }

    private async Task HeartbeatAsync()
    {
        if (Environment.TickCount64 - _lastHeartbeatAt < HeartbeatIntervalMs)
        {
            return;
        }

        _lastHeartbeatAt = Environment.TickCount64;
        await PublishChanges();
    }
}
