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

namespace ASC.Api.Documentation;

public class OpenapiJoiner : AsyncCommand<JoinSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, JoinSettings settings, CancellationToken cancellationToken)
    {
        await AnsiConsole.Progress()
            .StartAsync(async ctx =>
            {
                var task = ctx.AddTask("Joining [green]openapi files[/]");

                await JoinAsync(
                    settings.Output,
                    settings.PublishOutput,
                    settings.ServerUrl,
                    settings.InfoFrom,
                    [.. settings.Files!],
                    settings.PathPrefixes,
                    progress: percent => task.Value = percent,
                    cancellationToken);

                task.Value = 100;
            });

        return 0;
    }

    internal static async Task JoinAsync(string outputPath, string? publishPath, string? serverUrl, string? infoFromPath, string[] inputFiles, IReadOnlyDictionary<string, string> pathPrefixes, Action<double>? progress = null, CancellationToken cancellationToken = default)
    {
        if (inputFiles == null || inputFiles.Length == 0)
        {
            throw new ArgumentException("No openapi files provided.");
        }

        JsonObject? result = null;
        var usedOperationIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        double totalSteps = inputFiles.Length + 1;
        double currentStep = 0;

        foreach (var file in inputFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!File.Exists(file))
            {
                throw new FileNotFoundException($"Openapi file not found: {file}");
            }

            var openapi = LoadJson(file);
            PushDownRootSecurity(openapi);

            if (pathPrefixes.TryGetValue(file, out var pathPrefix))
            {
                PrefixPaths(openapi, pathPrefix);
            }

            if (result == null)
            {
                result = openapi;
                CollectOperationIds(result, usedOperationIds);
            }
            else
            {
                MergeOpenapiFile(result, openapi, usedOperationIds, file);
            }

            currentStep++;
            progress?.Invoke(currentStep / totalSteps * 100);
        }

        if (result == null)
        {
            throw new Exception("Nothing to merge.");
        }

        // The first document is the base of the join, so without this its `info` - whichever service it describes -
        // would become the `info` of the whole API.
        if (!string.IsNullOrWhiteSpace(infoFromPath))
        {
            result["info"] = LoadJson(infoFromPath)["info"]?.DeepClone()
                ?? throw new Exception($"No info in the openapi file: {infoFromPath}");
        }

        // Two documents come out of the one merge, and they are not the same document. The SDK input
        // carries workarounds for openapi-generator's incomplete openapi 3.1 support, and those
        // workarounds change what the schemas say: `additionalProperties: false` is dropped and the
        // examples move to a keyword 3.1 does not define. Publishing that as the API contract would
        // hand everyone else a description the server does not actually implement. `ApiDateTime` runs
        // the other way round - the object shape is the one the generator needs and the string is what
        // the wire carries - so it is collapsed for publishing instead.
        if (!string.IsNullOrWhiteSpace(publishPath))
        {
            var published = result.DeepClone().AsObject();
            Rewrite(published, applyGeneratorWorkarounds: false);
            OpenApiServer.ApplyBaseUrlDefault(published, serverUrl);

            Directory.CreateDirectory(Path.GetDirectoryName(publishPath)!);
            await File.WriteAllTextAsync(publishPath, YamlWriter.Write(published), cancellationToken);
        }

        Rewrite(result, applyGeneratorWorkarounds: true);

        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        await File.WriteAllTextAsync(outputPath, result.ToJsonString(options), cancellationToken);

        progress?.Invoke(100);
    }

    /// <summary>
    /// The passes every joined document goes through, with the openapi-generator workarounds applied
    /// only to the document that openapi-generator reads.
    /// </summary>
    private static void Rewrite(JsonObject document, bool applyGeneratorWorkarounds)
    {
        SortTagGroups(document);

        // Runs first so that everything below sees the keyword spellings openapi-generator understands.
        if (applyGeneratorWorkarounds)
        {
            NormalizeNullableTypes(document);
        }
        else
        {
            // Also first: the passes below key off `$ref` targets, and this one leaves none behind.
            InlineApiDateTime(document);
        }

        EnumCleaner.Clean(document);
        FixMultipartFormData(document);
        RemoveFormCollectionSchema(document);
        ApplyDeepObjectStyle(document);
    }

    private static JsonObject LoadJson(string path)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        }
        catch (Exception ex)
        {
            throw new Exception($"Invalid JSON in file: {path}\n{ex.Message}");
        }
    }

    /// <summary>
    /// Moves the root <c>security</c> of a document onto each of its operations that declares none, and drops it
    /// from the root. A root requirement is the default of that one document only: left on the joined root it would
    /// also become the requirement of every operation of the other documents that declares none - the OAuth token
    /// endpoint among them - and describe schemes those services never asked for.
    /// </summary>
    private static void PushDownRootSecurity(JsonObject document)
    {
        if (!document.TryGetPropertyValue("security", out var securityNode))
        {
            return;
        }

        document.Remove("security");

        if (securityNode is not JsonArray security || document["paths"] is not JsonObject paths)
        {
            return;
        }

        foreach (var path in paths)
        {
            if (path.Value is not JsonObject methods)
            {
                continue;
            }

            foreach (var method in methods)
            {
                if (method.Value is not JsonObject operation || operation.ContainsKey("security"))
                {
                    continue;
                }

                operation["security"] = security.DeepClone();
            }
        }
    }

    /// <summary>
    /// Puts <paramref name="prefix"/> before every path of the document, keeping their order. The router
    /// publishes the service under that prefix and strips it, so the service's own document leaves it out, and its paths
    /// are wrong for a client that calls the router.
    /// </summary>
    internal static void PrefixPaths(JsonObject document, string prefix)
    {
        if (document["paths"] is not JsonObject paths)
        {
            return;
        }

        var prefixed = new JsonObject();
        foreach (var path in paths.ToList())
        {
            paths.Remove(path.Key);
            prefixed[prefix + path.Key] = path.Value;
        }

        document["paths"] = prefixed;
    }

    private static void MergeOpenapiFile( JsonObject target, JsonObject source, HashSet<string> usedOperationIds, string fileName)
    {
        MergePaths(target, source, usedOperationIds, fileName);
        MergeTags(target, source);
        MergeComponents(target, source, fileName);
        MergeServers(target, source);
        MergeXTagGroups(target, source);
    }

    private static void MergePaths(JsonObject target, JsonObject source, HashSet<string> usedOperationIds, string fileName)
    {
        if (!source.TryGetPropertyValue("paths", out var sourcePathsNode))
        {
            return;
        }

        if (!target.TryGetPropertyValue("paths", out var targetPathsNode))
        {
            target["paths"] = sourcePathsNode!.DeepClone();
            CollectOperationIds(target, usedOperationIds);
            return;
        }

        var sourcePaths = sourcePathsNode!.AsObject();
        var targetPaths = targetPathsNode!.AsObject();

        foreach (var pathEntry in sourcePaths)
        {
            var pathKey = pathEntry.Key;

            if (!targetPaths.ContainsKey(pathKey))
            {
                targetPaths[pathKey] = pathEntry.Value!.DeepClone();
                CollectOperationIdsFromPath(pathEntry.Value!.AsObject(), usedOperationIds, fileName, pathKey);
                continue;
            }

            var trgMethods = targetPaths[pathKey]!.AsObject();
            var srcMethods = pathEntry.Value!.AsObject();

            foreach (var method in srcMethods)
            {
                if (trgMethods.ContainsKey(method.Key))
                {
                    throw new Exception($"Duplicate path and method detected: {pathKey} [{method.Key}] in {fileName}");
                }

                CheckOperationId(method.Value!.AsObject(), usedOperationIds, fileName, pathKey);

                trgMethods[method.Key] = method.Value!.DeepClone();
            }
        }
    }

    private static void CollectOperationIds(JsonObject pathObj, HashSet<string> set)
    {
        if (!pathObj.TryGetPropertyValue("paths", out var pathsNode))
        {
            return;
        }

        foreach (var path in pathsNode!.AsObject())
        {
            CollectOperationIdsFromPath(path.Value!.AsObject(), set, "initial", path.Key);
        }
    }

    private static void CollectOperationIdsFromPath(JsonObject pathObj, HashSet<string> set, string file, string path)
    {
        foreach (var method in pathObj)
        {
            if (method.Value is not JsonObject methodObj)
            {
                continue;
            }

            if (!methodObj.TryGetPropertyValue("operationId", out var opNode))
            {
                continue;
            }

            var opId = opNode!.ToString();

            if (string.IsNullOrWhiteSpace(opId))
            {
                throw new Exception($"Empty operationId in {file}, path {path}");
            }

            if (!set.Add(opId))
            {
                throw new Exception($"Duplicate operationId '{opId}' in {file}, path {path}");
            }
        }
    }

    private static void CheckOperationId(JsonObject methodObj, HashSet<string> set, string fileName, string path)
    {
        if (!methodObj.TryGetPropertyValue("operationId", out var opNode))
        {
            return;
        }

        var opId = opNode!.ToString();

        if (string.IsNullOrWhiteSpace(opId))
        {
            throw new Exception($"Empty operationId in {fileName}, path {path}");
        }

        if (set.Contains(opId))
        {
            throw new Exception($"Duplicate operationId '{opId}' in file {fileName}, path {path}");
        }

        set.Add(opId);
    }

    private static void MergeTags(JsonObject target, JsonObject source)
    {
        if (!source.TryGetPropertyValue("tags", out var srcTagsNode))
        {
            return;
        }

        if (!target.TryGetPropertyValue("tags", out var trgTagsNode))
        {
            target["tags"] = srcTagsNode!.DeepClone();
            return;
        }

        var trgTags = trgTagsNode!.AsArray();
        var existing = new HashSet<string>();

        foreach (var tag in trgTags)
        {
            var name = tag!["name"]!.ToString();
            existing.Add(name);
        }

        foreach (var tag in srcTagsNode!.AsArray())
        {
            var name = tag!["name"]!.ToString();
            if (!existing.Contains(name))
            {
                trgTags.Add(tag!.DeepClone());
            }
        }
    }

    private static void MergeXTagGroups(JsonObject target, JsonObject source)
    {
        if (!source.TryGetPropertyValue("x-tagGroups", out var sourceNode))
        {
            return;
        }

        if (!target.TryGetPropertyValue("x-tagGroups", out var targetNode))
        {
            target["x-tagGroups"] = sourceNode!.DeepClone();
            return;
        }

        var targetArr = targetNode!.AsArray();
        var existing = new Dictionary<string, JsonObject>();

        foreach (var item in targetArr)
        {
            var obj = item!.AsObject();
            var name = obj["name"]!.ToString();
            existing[name] = obj;
        }

        foreach (var item in sourceNode!.AsArray())
        {
            var sourceObj = item!.AsObject();
            var name = sourceObj["name"]!.ToString();

            if (!existing.TryGetValue(name, out var trgObj))
            {
                targetArr.Add(sourceObj.DeepClone());
                continue;
            }

            var targetTags = trgObj["tags"]!.AsArray();
            var set = new HashSet<string>(targetTags.Select(t => t!.ToString()));

            foreach (var tag in sourceObj["tags"]!.AsArray())
            {
                var t = tag!.ToString();
                if (set.Add(t))
                {
                    targetTags.Add(t);
                }
            }
        }
    }

    private static void SortTagGroups(JsonObject root)
    {
        if (!root.TryGetPropertyValue("x-tagGroups", out var node))
        {
            return;
        }

        foreach (var groupNode in node!.AsArray())
        {
            var group = groupNode!.AsObject();

            if (!group.TryGetPropertyValue("tags", out var tagsNode))
            {
                continue;
            }

            foreach (var tag in tagsNode!.AsArray())
            {
                var t = tag!.ToString();

                if (!string.IsNullOrEmpty(t) && char.IsLower(t[0]))
                {
                    throw new Exception($"Tag starts with lowercase: '{t}'");
                }
            }

            var sorted = tagsNode!.AsArray().Select(t => t!.ToString()).OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToArray();

            var newArr = new JsonArray();
            foreach (var tag in sorted)
            {
                newArr.Add(tag);
            }

            group["tags"] = newArr;
        }
    }

    private static void MergeComponents(JsonObject target, JsonObject source, string fileName)
    {
        if (!source.TryGetPropertyValue("components", out var srcCompNode))
        {
            return;
        }

        if (!target.TryGetPropertyValue("components", out var trgCompNode))
        {
            target["components"] = srcCompNode!.DeepClone();
            return;
        }

        var srcComp = srcCompNode!.AsObject();
        var trgComp = trgCompNode!.AsObject();

        foreach (var section in srcComp)
        {
            if (!trgComp.ContainsKey(section.Key))
            {
                trgComp[section.Key] = section.Value!.DeepClone();
                continue;
            }

            var srcSection = section.Value!.AsObject();
            var trgSection = trgComp[section.Key]!.AsObject();

            foreach (var item in srcSection)
            {
                if (!trgSection.ContainsKey(item.Key))
                {
                    trgSection[item.Key] = item.Value!.DeepClone();
                    continue;
                }

                var existing = trgSection[item.Key]!;

                if(!JsonDeepEquals(existing, item.Value!))
                {
                    throw new Exception($"Component conflict in '{section.Key}/{item.Key}' in {fileName}");
                }
            }
        }
    }

    private static void MergeServers(JsonObject target, JsonObject source)
    {
        if (!source.TryGetPropertyValue("servers", out var srcNode))
        {
            return;
        }

        if (!target.TryGetPropertyValue("servers", out var trgNode))
        {
            target["servers"] = srcNode!.DeepClone();
            return;
        }

        var trgArr = trgNode!.AsArray();
        var existingUrls = new HashSet<string>();

        foreach (var s in trgArr)
        {
            var url = s!["url"]?.ToString();
            if (!string.IsNullOrWhiteSpace(url))
            {
                existingUrls.Add(url);
            }
        }

        foreach (var server in srcNode!.AsArray())
        {
            var url = server!["url"]?.ToString();

            if (string.IsNullOrWhiteSpace(url) || existingUrls.Contains(url))
            {
                continue;
            }

            trgArr.Add(server.DeepClone());
            existingUrls.Add(url);
        }
    }

    private static void ApplyDeepObjectStyle(JsonObject root)
    {
        if (!root.TryGetPropertyValue("paths", out var pathsNode))
        {
            return;
        }

        var components = root["components"]?["schemas"] as JsonObject;

        foreach (var path in pathsNode!.AsObject())
        {
            var methods = path.Value!.AsObject();

            foreach (var method in methods)
            {
                if (method.Value is not JsonObject methodObj)
                {
                    continue;
                }

                if (!methodObj.TryGetPropertyValue("parameters", out var paramsNode))
                {
                    continue;
                }

                foreach (var paramNode in paramsNode!.AsArray())
                {
                    if (paramNode is not JsonObject param)
                    {
                        continue;
                    }

                    if (param["in"]?.ToString() != "query")
                    {
                        continue;
                    }

                    if (!param.TryGetPropertyValue("schema", out var schemaNode))
                    {
                        continue;
                    }

                    if (IsObjectSchema(schemaNode!, components))
                    {
                        param["style"] = "deepObject";
                    }
                }
            }
        }
    }

    private static void FixMultipartFormData(JsonObject root)
    {
        if (!root.TryGetPropertyValue("paths", out var pathsNode))
        {
            return;
        }

        foreach (var path in pathsNode!.AsObject())
        {
            foreach (var method in path.Value!.AsObject())
            {
                if (method.Value is not JsonObject methodObj)
                {
                    continue;
                }

                if (!methodObj.TryGetPropertyValue("requestBody", out var requestBodyNode))
                {
                    continue;
                }

                var requestBody = requestBodyNode as JsonObject;
                if (requestBody == null)
                {
                    continue;
                }

                if (!requestBody.TryGetPropertyValue("content", out var contentNode))
                {
                    continue;
                }

                var content = contentNode as JsonObject;
                if (content == null)
                {
                    continue;
                }

                if (!content.TryGetPropertyValue("multipart/form-data", out var multipartNode))
                {
                    continue;
                }

                var multipart = multipartNode as JsonObject;
                if (multipart == null)
                {
                    continue;
                }

                var schema = multipart["schema"] as JsonObject;
                if (schema == null)
                {
                    continue;
                }

                if (!schema.TryGetPropertyValue("properties", out var propsNode))
                {
                    continue;
                }

                var props = propsNode as JsonObject;
                // the services publish parameter names in camelCase, older documents in PascalCase
                if (props == null || !props.Any(p => string.Equals(p.Key, "FormCollection", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                multipart["schema"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["File"] = new JsonObject
                        {
                            ["type"] = "string",
                            ["format"] = "binary",
                            ["description"] = "The image data."
                        }
                    }
                };

                multipart["encoding"] = new JsonObject
                {
                    ["File"] = new JsonObject
                    {
                        ["style"] = "form"
                    }
                };
            }
        }
    }
    private static void RemoveFormCollectionSchema(JsonObject root)
    {
        if (root["components"]?["schemas"] is not JsonObject schemas)
        {
            return;
        }

        schemas.Remove("KeyValuePairStringStringValues");
    }

    /// <summary>
    /// Replaces every reference to the <c>ApiDateTime</c> component with the ISO-8601 string the wire actually
    /// carries, and drops the component itself. <c>ApiDateTimeConverter</c> is declared on the type, and it
    /// writes a single string and reads a single string, so the reflected <c>utcTime</c>/<c>timeZoneOffset</c>
    /// object never appears in a body. That object shape is kept in the SDK input on purpose - it is what makes
    /// openapi-generator emit a named <c>ApiDateTime</c> model, which the generated clients then map to and from
    /// the string with a converter of their own - but publishing it would describe a payload nobody sends.
    /// Two names because two emitters: the .NET services call it <c>ApiDateTime</c> and the Node service, whose
    /// components are all prefixed, calls it <c>AiApiDateTime</c>.
    /// </summary>
    private static void InlineApiDateTime(JsonObject document)
    {
        if (document["components"]?["schemas"] is not JsonObject schemas)
        {
            return;
        }

        var inlined = new Dictionary<string, JsonObject>();

        foreach (var schemaId in (string[])["ApiDateTime", "AiApiDateTime"])
        {
            if (schemas[schemaId] is not JsonObject schema)
            {
                continue;
            }

            var replacement = new JsonObject
            {
                ["type"] = "string",
                ["format"] = "date-time"
            };

            // The example belongs to the property the component reflected, so it stays in step with the DTO
            // instead of being spelled out here a second time.
            if (schema["properties"]?["utcTime"]?["examples"] is JsonArray { Count: > 0 } examples)
            {
                replacement["examples"] = new JsonArray(examples[0]?.DeepClone());
            }

            inlined[$"#/components/schemas/{schemaId}"] = replacement;
        }

        if (inlined.Count == 0)
        {
            return;
        }

        InlineSchemaRefs(document, inlined);

        foreach (var reference in inlined.Keys)
        {
            schemas.Remove(reference["#/components/schemas/".Length..]);
        }
    }

    /// <summary>
    /// Swaps each <c>$ref</c> listed in <paramref name="inlined"/> for its replacement schema, keeping whatever
    /// the reference site said alongside it - a per-property <c>description</c>, most of the time.
    /// </summary>
    private static void InlineSchemaRefs(JsonNode? node, Dictionary<string, JsonObject> inlined)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var property in obj.ToArray())
                {
                    if (TryInlineSchemaRef(property.Value, inlined, out var replacement))
                    {
                        obj[property.Key] = replacement;
                        continue;
                    }

                    InlineSchemaRefs(property.Value, inlined);
                }

                return;

            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (TryInlineSchemaRef(array[i], inlined, out var replacement))
                    {
                        array[i] = replacement;
                        continue;
                    }

                    InlineSchemaRefs(array[i], inlined);
                }

                return;
        }
    }

    private static bool TryInlineSchemaRef(JsonNode? node, Dictionary<string, JsonObject> inlined, out JsonObject? replacement)
    {
        replacement = null;

        if (node is not JsonObject schema
            || schema["$ref"] is not JsonValue reference
            || !reference.TryGetValue<string>(out var target)
            || !inlined.TryGetValue(target, out var template))
        {
            return false;
        }

        replacement = template.DeepClone().AsObject();

        // A sibling of `$ref` is an annotation the reference site adds, so it wins over the template.
        foreach (var property in schema)
        {
            if (property.Key != "$ref")
            {
                replacement[property.Key] = property.Value?.DeepClone();
            }
        }

        return true;
    }

    /// <summary>
    /// Works around openapi-generator defects in openapi 3.1 documents. The rewrites are applied to the SDK input
    /// only - the published openapi files stay untouched.
    /// </summary>
    private static void NormalizeNullableTypes(JsonNode? node, bool unionMember = false)
    {
        switch (node)
        {
            case JsonArray array:
                foreach (var item in array)
                {
                    NormalizeNullableTypes(item, unionMember);
                }

                return;

            case JsonObject obj:
                NormalizeNullableType(obj, unionMember);
                RemoveClosedObjectMarker(obj);
                DowngradeSchemaExamples(obj);
                RemoveBooleanConst(obj);

                foreach (var property in obj.ToArray())
                {
                    // Under these the keys are property names, so a property called `example` or `default`
                    // still holds a schema and has to be walked into.
                    if (property.Key is "properties" or "patternProperties" or "definitions" or "$defs")
                    {
                        NormalizeSchemaMap(property.Value);
                        continue;
                    }

                    // Sample payloads are data, not schemas - never rewrite them.
                    if (property.Key is "example" or "examples" or "default")
                    {
                        continue;
                    }

                    NormalizeNullableTypes(property.Value, property.Key is "anyOf" or "oneOf");
                }

                return;
        }
    }

    private static void NormalizeSchemaMap(JsonNode? node)
    {
        if (node is not JsonObject map)
        {
            return;
        }

        foreach (var entry in map.ToArray())
        {
            NormalizeNullableTypes(entry.Value);
        }
    }

    /// <summary>
    /// In an openapi 3.1 document openapi-generator randomly loses <c>"additionalProperties": false</c> and generates
    /// a public <c>[JsonExtensionData]</c> bag on the model. Dropping the keyword yields exactly the same - closed -
    /// models, because the generator disallows undeclared properties when the keyword is absent.
    /// </summary>
    private static void RemoveClosedObjectMarker(JsonObject schema)
    {
        if (schema["additionalProperties"] is JsonValue value && value.TryGetValue<bool>(out var allowed) && !allowed)
        {
            schema.Remove("additionalProperties");
        }
    }

    /// <summary>
    /// Openapi 3.1 keeps the examples of a schema in the JSON Schema <c>examples</c> array, which openapi-generator
    /// does not read - it still looks for the deprecated singular <c>example</c>, and without it the generated SDKs
    /// carry no examples at all. Two other 3.1 keywords need no help: a string <c>const</c> becomes an enum and
    /// <c>contentMediaType</c> becomes a file parameter on their own.
    /// </summary>
    private static void DowngradeSchemaExamples(JsonObject schema)
    {
        // A schema keeps its examples in an array; on a media type or a parameter `examples` is a map of
        // Example Objects, which is a different - and still valid - construct.
        if (schema["examples"] is not JsonArray { Count: > 0 } examples)
        {
            return;
        }

        var first = examples[0]?.DeepClone();
        schema.Remove("examples");
        schema["example"] = first;
    }

    /// <summary>
    /// openapi-generator turns a boolean <c>const</c> of a property into an enum with the member <c>True = true</c>, which the C# SDK does not compile (CS0029). Without the keyword the property is a plain boolean.
    /// </summary>
    private static void RemoveBooleanConst(JsonObject schema)
    {
        if (schema["const"] is JsonValue value && value.TryGetValue<bool>(out _))
        {
            schema.Remove("const");
        }
    }

    private static void NormalizeNullableType(JsonObject schema, bool unionMember)
    {
        if (!schema.TryGetPropertyValue("type", out var typeNode))
        {
            return;
        }

        if (typeNode is JsonValue value)
        {
            // Inside `anyOf`/`oneOf`, `"type": "null"` is the null branch of the union and must stay intact.
            // On a property it means the value has to be null, which is never what the emitter meant - it is what
            // an untyped `object` turns into - so the keyword is dropped and the property stays untyped.
            if (!unionMember && value.TryGetValue<string>(out var singleType) && singleType == "null")
            {
                schema.Remove("type");
            }

            return;
        }

        if (typeNode is not JsonArray types || !SchemaTypeIncludes(types, "null") || !SchemaTypeIncludes(types, "object"))
        {
            return;
        }

        // Only map schemas are affected: inline object schemas with properties are resolved correctly since 7.24.0.
        if (schema["additionalProperties"] is not JsonObject)
        {
            return;
        }

        schema["type"] = "object";
    }

    private static bool IsObjectSchema(JsonNode schemaNode, JsonObject? components)
    {
        if (schemaNode is not JsonObject schemaObj)
        {
            return false;
        }

        if (schemaObj.TryGetPropertyValue("$ref", out var refNode))
        {
            var refValue = refNode!.ToString();

            const string prefix = "#/components/schemas/";
            if (refValue.StartsWith(prefix) && components != null)
            {
                var name = refValue.Substring(prefix.Length);

                if (components.TryGetPropertyValue(name, out var compSchema))
                {
                    var compObj = compSchema as JsonObject;
                    if (SchemaTypeIncludes(compObj?["type"], "object"))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool SchemaTypeIncludes(JsonNode? typeNode, string wanted)
    {
        return typeNode switch
        {
            JsonValue v => v.TryGetValue<string>(out var s) && s == wanted,
            JsonArray a => a.Any(n => n is JsonValue nv && nv.TryGetValue<string>(out var s) && s == wanted),
            _ => false
        };
    }

    private static bool JsonDeepEquals(JsonNode a, JsonNode b)
    {
        return a.ToJsonString() == b.ToJsonString();
    }
}

