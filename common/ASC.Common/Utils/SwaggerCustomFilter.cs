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

using System.Text.Json.Nodes;

using Microsoft.OpenApi;

using Swashbuckle.AspNetCore.Annotations;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace ASC.Api.Core.Extensions;

[AttributeUsage(AttributeTargets.Property)]
public class SwaggerSchemaCustomAttribute : SwaggerSchemaAttribute
{
    internal static readonly string DefaultStringExample = "some text";
    internal static readonly int DefaultIntExample = 1234;
    public SwaggerSchemaCustomAttribute(string description = null)
    {
        Description = description;
    }

    public object Example { get; set; }
}

/// <summary>
/// Marks a <see cref="JsonElement"/> property that carries an arbitrary JSON document, stored and returned verbatim.
/// </summary>
/// <remarks>
/// Without it a <see cref="JsonElement"/> is documented as "integer or string", since that is what it carries almost
/// everywhere in this API: an id that is either a number or a third-party string. A property marked with this
/// attribute is documented by the empty schema instead - any JSON value, objects, arrays and null included.
/// </remarks>
[AttributeUsage(AttributeTargets.Property)]
public class SwaggerAnyJsonValueAttribute : Attribute;

public class SwaggerSchemaCustomFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        var openApiSchema = schema as OpenApiSchema;
        if (openApiSchema == null)
        {
            return;
        }

        if (schema.Enum is { Count: > 0 } && context.Type is { IsEnum: true })
        {
            UpdateSchema(context.Type, openApiSchema);
            return;
        }

        if (context.MemberInfo is not PropertyInfo propertyInfo)
        {
            return;
        }

        if (propertyInfo.GetCustomAttribute<SwaggerAnyJsonValueAttribute>() != null)
        {
            // The empty schema: no type at all, so a nullable property does not end up as `type: null`.
            openApiSchema.Type = null;
            openApiSchema.OneOf = null;
            return;
        }

        UpdateSchema(propertyInfo.PropertyType, openApiSchema);

    }

    private IOpenApiSchema UpdateSchema(Type checkType, OpenApiSchema result)
    {
        var nullableType = Nullable.GetUnderlyingType(checkType);
        if (nullableType != null)
        {
            checkType = nullableType;
        }

        if (typeof(IEnumerable).IsAssignableFrom(checkType))
        {
            var array = new JsonArray();

            if (checkType.IsArray)
            {
                checkType = checkType.GetElementType();
            }
            else if (checkType.IsGenericType && checkType.GetGenericTypeDefinition() == typeof(IEnumerable<>) && IsSimpleType(checkType.GetGenericArguments().FirstOrDefault()))
            {
                checkType = checkType.GetGenericArguments().FirstOrDefault();
            }
            else if (checkType.GetInterfaces().Any(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>)))
            {
                checkType = checkType.GetInterfaces()
                    .FirstOrDefault(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                    ?.GetGenericArguments()
                    .FirstOrDefault() ?? typeof(object);
            }
            else
            {
                return result;
            }

            var arraySchema = UpdateSchema(checkType, new OpenApiSchema());

            var arrayExample = arraySchema?.Examples?.FirstOrDefault();
            if (arrayExample != null)
            {
                array.Add(arrayExample);
                result.Examples = [array];
            }

            if (arraySchema?.OneOf != null && arraySchema.OneOf?.Count != 0)
            {
                result.Items = new OpenApiSchema { AnyOf = arraySchema.OneOf };
            }
            else if (checkType == typeof(object))
            {
                result.Items = new OpenApiSchema { Type = JsonSchemaType.Object };
            }

        }
        else if (checkType == typeof(JsonElement))
        {
            var oneOfSchema = new List<IOpenApiSchema>
            {
                new OpenApiSchema
                {
                    Type = JsonSchemaType.Integer,
                    Examples = [SwaggerSchemaCustomAttribute.DefaultIntExample]
                },
                new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Examples = [SwaggerSchemaCustomAttribute.DefaultStringExample]
                }
            };

            result.OneOf = oneOfSchema;
        }
        else if (checkType.IsEnum)
        {
            var enumDataString = new List<JsonNode>();
            var enumDescriptionString = new List<string>();
            var enumDescriptionDataString = new JsonArray();
            var enumVarNames = new JsonArray();
            var enumDataInt = new List<JsonNode>();
            var enumDataLong = new List<JsonNode>();
            var enumDescriptionInt = new List<string>();
            var enumDescriptionLong = new List<string>();
            var enumType = "integer";

            var jsonConverterAttr = checkType.GetCustomAttributesData() .FirstOrDefault(a => a.AttributeType == typeof(JsonConverterAttribute));
            if (jsonConverterAttr != null)
            {
                if (jsonConverterAttr.ConstructorArguments.Count > 0 &&
                    jsonConverterAttr.ConstructorArguments[0].Value is Type { IsGenericType: true } converterType &&
                    converterType.GetGenericTypeDefinition() == typeof(JsonStringEnumConverter<>))
                {
                    enumType = "string";
                }
            }


            foreach (var enumValue in Enum.GetValues(checkType))
            {
                var value = checkType.GetMember(enumValue.ToString())[0];
                var enumAttribute = value.GetCustomAttributes<DescriptionAttribute>().FirstOrDefault();

                // The string a client reads: a member renamed for JSON is sent under that name, not its C# name.
                var jsonName = value.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? enumValue.ToString();

                enumVarNames.Add(enumValue.ToString());

                enumDataString.Add(jsonName);

                try
                {
                    enumDataInt.Add(Convert.ToInt32(enumValue));
                }
                catch (OverflowException)
                {
                    enumDataLong.Add(Convert.ToInt64(enumValue));
                }


                if (enumAttribute != null)
                {
                    enumDescriptionDataString.Add(enumAttribute.Description);
                    enumDescriptionString.Add($"{jsonName} - {enumAttribute.Description}");

                    try
                    {
                        enumDescriptionInt.Add($"{Convert.ToInt32(enumValue)} - {enumAttribute.Description}");
                    }
                    catch (OverflowException)
                    {
                        enumDescriptionLong.Add($"{Convert.ToInt64(enumValue)} - {enumAttribute.Description}");
                    }

                }
            }

            if (enumDataString.Count > 0)
            {
                var oneOf = new List<IOpenApiSchema>
                {
                    new OpenApiSchema
                    {
                        Enum = enumDataString,
                        Type = JsonSchemaType.String,
                        Description = $"[{string.Join(", ", enumDescriptionString)}]",
                        Examples = [enumDataString[0]]
                    }
                };

                if (enumDataInt.Count > 0)
                {
                    oneOf.Add(new OpenApiSchema
                    {
                        Enum = enumDataInt,
                        Type = JsonSchemaType.Integer,
                        Description = $"[{string.Join(", ", enumDescriptionInt)}]",
                        Examples = [enumDataInt[0]],
                        Extensions = new Dictionary<string, IOpenApiExtension>
                        {
                            ["x-enum-varnames"] = new JsonNodeExtension(enumVarNames)
                        }
                    });
                }
                else
                {
                    oneOf.Add(new OpenApiSchema
                    {
                        Enum = enumDataLong,
                        Type = JsonSchemaType.Integer,
                        Description = $"[{string.Join(", ", enumDescriptionLong)}]",
                        Examples = [enumDescriptionLong[0]],
                        Extensions = new Dictionary<string, IOpenApiExtension>
                        {
                            ["x-enum-varnames"] = new JsonNodeExtension(enumVarNames)
                        }
                    });
                }

                result.OneOf = oneOf;
                result.Enum = null;
                result.Type = null;
                result.Format = null;
                result.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                result.Extensions["x-enum-type"] = new JsonNodeExtension(enumType);
            }
        }
        else if (checkType == typeof(TimeSpan))
        {
            var timeSpan = TimeSpan.Zero.ToString();
            result.Examples = [timeSpan];
        }

        return result;
    }

    private static bool IsSimpleType(Type type)
    {
        return type.IsPrimitive ||
               type == typeof(string) ||
               type == typeof(decimal) ||
               type == typeof(DateTime) ||
               type == typeof(Guid) ||
               type == typeof(JsonElement);
    }
}
