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
/// The schema the API documents publish for the enums of the wallet bonus: the type a client reads the value as must
/// be the type the server sends, and each value carries its meaning.
/// </summary>
public class PublishedEnumSchemaTests
{
    [Fact]
    public void PromoCodeStatus_IsPublishedAsTheStringItIsSentAs()
    {
        var schema = Publish(typeof(PromoCodeStatus));

        ((JsonNodeExtension)schema.Extensions!["x-enum-type"]).Node.GetValue<string>().Should().Be("string");
        JsonSerializer.Serialize(PromoCodeStatus.Pending).Should().Be("\"Pending\"");
    }

    [Fact]
    public void PromoCodeStatus_PublishesTheMeaningOfEachValue()
    {
        var schema = Publish(typeof(PromoCodeStatus));

        schema.OneOf![0].Description.Should().Be(
            "[Completed - The bonus is on the bonus balance already, Pending - The code is accepted, and the bonus is credited later]");
    }

    [Fact]
    public void AMemberRenamedForJson_IsPublishedUnderTheNameItIsSentAs()
    {
        var schema = Publish(typeof(RenamedForJson));

        schema.OneOf![0].Enum!.Select(v => v.GetValue<string>()).Should().Equal("active", "Plain");
        schema.OneOf![0].Description.Should().Be("[active - In use, Plain - Not renamed]");
        JsonSerializer.Serialize(RenamedForJson.Active).Should().Be("\"active\"");
    }

    [JsonConverter(typeof(JsonStringEnumConverter<RenamedForJson>))]
    public enum RenamedForJson
    {
        [Description("In use")]
        [JsonStringEnumMemberName("active")]
        Active,

        [Description("Not renamed")]
        Plain
    }

    /// <summary>
    /// Bug 86407: <see cref="WebhookTrigger"/> holds values up to 2^30 and beyond it (agent, skill set, knowledge base,
    /// download triggers); the integer variant takes only the values that fit an <c>int</c> and drops the others from
    /// its enum and its description, while <c>x-enum-varnames</c> keeps every name, so the SDKs have no such members.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86407")]
    public void WebhookTrigger_IntegerVariantPublishesEveryTrigger()
    {
        var schema = Publish(typeof(WebhookTrigger));

        var integer = schema.OneOf!.OfType<OpenApiSchema>().Single(s => s.Type == JsonSchemaType.Integer);
        var values = integer.Enum!.Select(v => long.Parse(v!.ToJsonString(), CultureInfo.InvariantCulture)).ToList();

        values.Should().HaveCount(Enum.GetValues<WebhookTrigger>().Length);
        values.Should().Contain([(long)WebhookTrigger.AgentCreated, (long)WebhookTrigger.KnowledgeBaseCopied]);
        integer.Description.Should().Contain("2147483648 - agent.created").And.Contain("folder.downloaded");
    }

    private static OpenApiSchema Publish(Type enumType)
    {
        var schema = new OpenApiSchema { Enum = [JsonValue.Create(0)] };

        new SwaggerSchemaCustomFilter().Apply(schema, new SchemaFilterContext(enumType, null, new SchemaRepository()));

        return schema;
    }
}
