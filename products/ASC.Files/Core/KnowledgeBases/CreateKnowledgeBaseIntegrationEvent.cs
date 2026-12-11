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

namespace ASC.Files.Core.KnowledgeBases;

[ProtoContract]
public record CreateKnowledgeBaseIntegrationEvent : IntegrationEvent
{
    [ProtoMember(6)]
    public int SourceRoomId { get; set; }

    [ProtoMember(7)]
    public string Title { get; set; }

    /// <summary>The id of the record, kept on the wire for a worker of an earlier version; the record of an account keeps one id.</summary>
    [ProtoMember(8)]
    public string TaskId { get; set; }

    /// <summary>The start that sent the event (<see cref="CreateKnowledgeBaseOperation.StartId"/>): a worker runs only that start's job.</summary>
    [ProtoMember(10)]
    public string StartId { get; set; }

    /// <summary>The headers of the request that started the job: the audit records of the job carry them.</summary>
    [ProtoMember(9)]
    public IDictionary<string, string> Headers { get; set; }

    public CreateKnowledgeBaseIntegrationEvent(Guid createBy, int tenantId) : base(createBy, tenantId)
    {
    }

    protected CreateKnowledgeBaseIntegrationEvent()
    {
    }
}

[Scope]
public class CreateKnowledgeBaseIntegrationEventHandler(KnowledgeBaseWorker worker)
    : IIntegrationEventHandler<CreateKnowledgeBaseIntegrationEvent>
{
    public async Task Handle(CreateKnowledgeBaseIntegrationEvent @event)
    {
        await worker.EnqueueAsync(@event.TenantId, @event.CreateBy, @event.SourceRoomId, @event.Title, @event.Headers, @event.StartId);
    }
}
