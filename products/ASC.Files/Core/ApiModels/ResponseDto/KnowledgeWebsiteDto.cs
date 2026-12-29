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

namespace ASC.Files.Core.ApiModels.ResponseDto;

/// <summary>
/// A public web page added to a knowledge base. Once it is indexed, an AI chat that uses the knowledge base can find
/// its text.
/// </summary>
public class KnowledgeWebsiteDto
{
    /// <summary>
    /// ID of the website within the portal, the `websiteId` that the website calls of a knowledge base take.
    /// </summary>
    /// <example>42</example>
    public required int Id { get; set; }

    /// <summary>
    /// The address of the page as it was added, without the surrounding spaces.
    /// </summary>
    /// <example>https://partner-portal.example.com/help</example>
    public required string Url { get; set; }

    /// <summary>
    /// The name to show for the website: the title of the page, up to 400 characters of it, as the last completed
    /// indexing read it. It is the same as `url` until the page is indexed, and for a page without a title. A website
    /// copied with its knowledge base has the title of the original until its own page is indexed.
    /// </summary>
    /// <example>Help center - Partner portal</example>
    public required string Title { get; set; }

    /// <summary>
    /// The account that added the website, or copied the knowledge base that held it; for an account that no longer
    /// exists, the placeholder profile of a removed user.
    /// </summary>
    public EmployeeDto CreatedBy { get; set; }

    /// <summary>
    /// When the website was added, or copied with its knowledge base, with the offset of the portal's time zone.
    /// </summary>
    /// <example>2026-12-14T16:39:57.0000000+03:00</example>
    public ApiDateTime Created { get; set; }

    /// <summary>
    /// How far the indexing of the page for AI search has got: `InProgress` from the moment the website is added or its
    /// indexing is queued again, then `Completed` when the page is indexed or `Failed` when it could not be. A website
    /// whose indexing stopped without finishing stays `InProgress`. One restored from a backup, or copied with its
    /// knowledge base while web search is off, is `Failed`.
    /// </summary>
    /// <example>1</example>
    public required VectorizationStatus VectorizationStatus { get; set; }

    /// <summary>
    /// What the calling account may do with the website. `Vectorization` is true when
    /// `POST api/2.0/files/rooms/{id}/websites/vectorization` would queue its indexing again: `security.CreateWebsite`
    /// of the knowledge base is true for the account, and the website is `Failed`, or `InProgress` while nothing is
    /// indexing it.
    /// </summary>
    /// <example>{"Vectorization": false}</example>
    public IDictionary<FileSecurity.FilesSecurityActions, bool> Security { get; set; }
}

[Scope]
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class KnowledgeWebsiteDtoMapper(
    EmployeeDtoHelper employeeDtoHelper,
    ApiDateTimeHelper apiDateTimeHelper,
    FileSecurity fileSecurity,
    VectorizationHelper vectorizationHelper)
{
    public async Task<KnowledgeWebsiteDto> MapAsync<T>(Folder<T> room, KnowledgeWebsite website)
    {
        return (await MapAsync(room, [website]))[0];
    }

    public async Task<List<KnowledgeWebsiteDto>> MapAsync<T>(Folder<T> room, IReadOnlyCollection<KnowledgeWebsite> websites)
    {
        var toIndexAgain = websites.Count > 0 && await fileSecurity.CanCreateWebsiteAsync(room)
            ? await vectorizationHelper.GetKnowledgeWebsitesToIndexAgainAsync(websites)
            : new HashSet<int>();

        var creators = new Dictionary<Guid, EmployeeDto>();
        foreach (var createBy in websites.Select(w => w.CreateBy).Distinct())
        {
            creators[createBy] = await employeeDtoHelper.GetAsync(createBy);
        }

        var result = new List<KnowledgeWebsiteDto>(websites.Count);
        foreach (var website in websites)
        {
            var dto = Map(website);
            dto.CreatedBy = creators[website.CreateBy];
            dto.Created = apiDateTimeHelper.Get(website.CreateOn);
            dto.Security = new Dictionary<FileSecurity.FilesSecurityActions, bool>
            {
                [FileSecurity.FilesSecurityActions.Vectorization] = toIndexAgain.Contains(website.Id)
            };
            result.Add(dto);
        }

        return result;
    }

    [MapperIgnoreTarget(nameof(KnowledgeWebsiteDto.CreatedBy))]
    [MapperIgnoreTarget(nameof(KnowledgeWebsiteDto.Created))]
    [MapperIgnoreTarget(nameof(KnowledgeWebsiteDto.Security))]
    private partial KnowledgeWebsiteDto Map(KnowledgeWebsite website);
}
