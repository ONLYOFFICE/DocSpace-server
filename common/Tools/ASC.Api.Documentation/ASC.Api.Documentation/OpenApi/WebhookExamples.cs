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

/// <summary>
/// The examples of the webhook trigger pages: how a receiver takes a delivery of the page's trigger, or how to send one
/// to it, one tab per language, each filled in from a template of its own.
/// </summary>
/// <remarks>
/// The endpoint examples are written by the generator of each SDK, but the contract has no operations for a generator
/// to write examples of, so the templates are filled here, from what the page and the contract know: the trigger, the
/// name the typed routers register its handler under, the delivery model, the payload field the handler prints and a
/// delivery body made of the contract's examples.
/// <para>
/// A template is the example itself, code fence included, with <c>{{name}}</c> variables: the subset of Mustache it
/// needs, without the HTML escaping of Mustache. What depends on the language or on the example is stated per delivery
/// model in comment lines of the template: how the handler reaches the field it prints,
/// <c>{{! field FileDelivery: d.Payload.Title }}</c>, and which properties a delivery body carries,
/// <c>{{! body FileDelivery: payload.id=12, payload.title }}</c> (<c>*</c> for those of every delivery). Anything the
/// run cannot fill fails it, rather than leaving a page without its tab or with a broken example. So does a comment
/// that starts with <c>sorted</c>, <c>/sorted</c>, <c>field</c> or <c>body</c>, in lower case and followed by a space
/// or the closing braces, but does not have the form of that line. Any other comment is prose and is left out of the
/// example, a directive misspelled before its first space (<c>fields</c>, <c>field:</c>, <c>Field</c>) included.
/// </para>
/// <para>
/// The lines between <c>{{! sorted }}</c> and <c>{{! /sorted }}</c> are put in ordinal order once filled in: a list
/// whose order depends on a variable, such as imports that name the delivery model next to fixed names.
/// </para>
/// </remarks>
internal sealed class WebhookExamples
{
    /// <summary>
    /// The body properties of every delivery model, under <c>{{! body * ... }}</c>.
    /// </summary>
    private const string EveryDelivery = "*";

    /// <summary>
    /// The property of the body that names its trigger: the page's own, whatever the contract's example says.
    /// </summary>
    private const string TriggerProperty = "event.trigger";

    /// <summary>
    /// The variables a template may use.
    /// </summary>
    private static readonly string[] _variables = ["trigger", "method", "delivery", "field", "body", "eventId", "eventTimestamp"];

    private static readonly Regex _variable = new(@"\{\{(.*?)\}\}", RegexOptions.Compiled);

    private static readonly Regex _field = new(@"^\{\{!\s*field\s+(\S+?)\s*:\s*([^\s}].*?)\s*\}\}$", RegexOptions.Compiled);

    private static readonly Regex _body = new(@"^\{\{!\s*body\s+(\S+?)\s*:\s*([^\s}].*?)\s*\}\}$", RegexOptions.Compiled);

    private static readonly Regex _sorted = new(@"^\{\{!\s*(/?)sorted\s*\}\}$", RegexOptions.Compiled);

    /// <summary>
    /// A comment whose first word names a directive: it has to match the pattern of that directive.
    /// </summary>
    private static readonly Regex _directive = new(@"^\{\{!\s*(/?sorted|field|body)(?:\s|\}\})", RegexOptions.Compiled);

    private readonly IReadOnlyList<Template> _templates;

    private WebhookExamples(IReadOnlyList<Template> templates)
    {
        _templates = templates;
    }

    /// <summary>
    /// How many tabs every trigger page gets.
    /// </summary>
    public int Count => _templates.Count;

    /// <summary>
    /// Reads the template of every tab, <c>&lt;value&gt;.mustache</c> in <paramref name="directory"/>, in the order of
    /// <paramref name="tabs"/>. A tab without its template fails the run.
    /// </summary>
    public static async Task<WebhookExamples> LoadAsync(
        string directory,
        IReadOnlyList<ExampleTabs.Tab> tabs,
        CancellationToken cancellationToken)
    {
        var templates = new List<Template>();

        foreach (var tab in tabs)
        {
            var path = Path.Combine(directory, $"{tab.Value}.mustache");

            if (!File.Exists(path))
            {
                throw new Exception($"The {tab.Label} webhook example has no template: {path}");
            }

            templates.Add(Parse(tab, path, await File.ReadAllLinesAsync(path, cancellationToken)));
        }

        return new WebhookExamples(templates);
    }

    /// <summary>
    /// The examples of one trigger page, one per tab.
    /// </summary>
    /// <param name="page">The trigger page.</param>
    /// <param name="schemas">The schemas of the contract, which the values of a delivery body come from.</param>
    public IReadOnlyList<ExampleTabs.TabExample> For(WebhookMarkdown.WebhookPage page, JsonObject schemas)
    {
        return [.. _templates.Select(template => new ExampleTabs.TabExample(template.Tab, template.Render(page, schemas)))];
    }

    /// <summary>
    /// The name the typed routers register a trigger's handler under, after their <c>On</c> or <c>on</c>: every
    /// dot-separated part with its first letter in upper case, <c>file.created</c> → <c>FileCreated</c>.
    /// </summary>
    /// <remarks>
    /// The webhook SDK generator names those methods by the same rule (<c>_pascal</c> in <c>gen-trigger-map.py</c> of
    /// <c>ASC.Webhooks.Contract</c>), which this copy cannot see: a drift between the two shows only when the
    /// examples are built against the SDKs.
    /// </remarks>
    internal static string Method(string trigger)
    {
        return string.Concat(trigger.Split('.').Select(part => part.Length == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..]));
    }

    private static Template Parse(ExampleTabs.Tab tab, string path, string[] lines)
    {
        var code = new List<string>();
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        var bodies = new Dictionary<string, IReadOnlyList<BodyProperty>>(StringComparer.Ordinal);
        var runs = new List<SortedRun>();
        int? sortedFrom = null;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();

            // a comment takes its line, so the line goes with it, as a standalone Mustache tag does
            if (trimmed.StartsWith("{{!", StringComparison.Ordinal) && trimmed.EndsWith("}}", StringComparison.Ordinal))
            {
                var sorted = _sorted.Match(trimmed);

                if (sorted.Success)
                {
                    if (sorted.Groups[1].Value.Length == 0)
                    {
                        sortedFrom = sortedFrom is null
                            ? code.Count
                            : throw new Exception($"The {tab.Label} webhook example opens a sorted run inside another: {path}");
                    }
                    else
                    {
                        if (sortedFrom is not { } start || start == code.Count)
                        {
                            throw new Exception($"The {tab.Label} webhook example closes a sorted run it has not opened, or an empty one: {path}");
                        }

                        runs.Add(new SortedRun(start, code.Count - start));
                        sortedFrom = null;
                    }

                    continue;
                }

                var field = _field.Match(trimmed);

                if (field.Success && !fields.TryAdd(field.Groups[1].Value, field.Groups[2].Value))
                {
                    throw new Exception($"The {tab.Label} webhook example states the field of {field.Groups[1].Value} twice: {path}");
                }

                var body = _body.Match(trimmed);

                if (body.Success && !bodies.TryAdd(body.Groups[1].Value, ParseBody(body.Groups[2].Value, tab, path)))
                {
                    throw new Exception($"The {tab.Label} webhook example states the body of {body.Groups[1].Value} twice: {path}");
                }

                // a directive word followed by a line of the wrong form would otherwise be dropped as prose, and the run
                // would go on without it
                if (!field.Success && !body.Success && _directive.Match(trimmed) is { Success: true } directive)
                {
                    throw new Exception($"The {tab.Label} webhook example has a {directive.Groups[1].Value} line of a wrong form, {trimmed}: {path}");
                }

                continue;
            }

            foreach (Match variable in _variable.Matches(line))
            {
                if (!_variables.Contains(variable.Groups[1].Value, StringComparer.Ordinal))
                {
                    throw new Exception(
                        $"The {tab.Label} webhook example uses {variable.Value}, and only {string.Join(", ", _variables.Select(name => $"{{{{{name}}}}}"))} are filled in: {path}");
                }
            }

            if (_variable.Replace(line, string.Empty).Contains("{{", StringComparison.Ordinal))
            {
                throw new Exception($"The {tab.Label} webhook example has a {{{{ that does not close on its line: {path}");
            }

            code.Add(line);
        }

        if (sortedFrom is not null)
        {
            throw new Exception($"The {tab.Label} webhook example opens a sorted run it does not close: {path}");
        }

        var leading = code.TakeWhile(string.IsNullOrWhiteSpace).Count();
        var example = MarkdownSlicer.Trim(code);

        if (example.Count == 0)
        {
            throw new Exception($"The {tab.Label} webhook example is empty: {path}");
        }

        // the runs count the lines before the blank ones around the example are trimmed off
        runs = [.. runs.Select(run => run with { Start = run.Start - leading })];

        if (runs.Any(run => run.Start < 0 || run.Start + run.Count > example.Count))
        {
            throw new Exception($"The {tab.Label} webhook example has a sorted run outside its code: {path}");
        }

        return new Template(tab, path, example, fields, bodies, runs);
    }

    /// <summary>
    /// The properties a <c>{{! body ... }}</c> line lists: dotted paths, each optionally with a JSON value of its own,
    /// for a property the contract gives no example of.
    /// </summary>
    /// <remarks>
    /// The list is split on the commas between its items: a comma inside a JSON string, array or object of a value
    /// belongs to the value. A value of <c>null</c> counts as no value: the contract's example is taken.
    /// </remarks>
    private static List<BodyProperty> ParseBody(string list, ExampleTabs.Tab tab, string path)
    {
        var properties = new List<BodyProperty>();

        foreach (var item in SplitItems(list))
        {
            var separator = item.IndexOf('=');
            var name = (separator < 0 ? item : item[..separator]).Trim();

            if (name.Split('.').Any(part => part.Length == 0))
            {
                throw new Exception($"The {tab.Label} webhook example lists a body property '{item}' without a name: {path}");
            }

            JsonNode? value = null;

            if (separator >= 0)
            {
                try
                {
                    value = JsonNode.Parse(item[(separator + 1)..]);
                }
                catch (JsonException exception)
                {
                    throw new Exception($"The {tab.Label} webhook example gives {name} a value that is not JSON: {path}", exception);
                }
            }

            properties.Add(new BodyProperty(name, value));
        }

        return properties;
    }

    /// <summary>
    /// The items of a <c>{{! body ... }}</c> list, trimmed: split on each comma outside a JSON string, array or object.
    /// </summary>
    internal static List<string> SplitItems(string list)
    {
        var items = new List<string>();
        var start = 0;
        var depth = 0;
        var inString = false;

        for (var i = 0; i < list.Length; i++)
        {
            var c = list[i];

            if (inString)
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '[' or '{':
                    depth++;
                    break;
                case ']' or '}':
                    depth--;
                    break;
                case ',' when depth == 0:
                    items.Add(list[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }

        items.Add(list[start..].Trim());

        return items;
    }

    /// <summary>
    /// The example the contract gives a property of a delivery model, reached by its dotted path through references
    /// and <c>allOf</c> parts: the property's own, or that of the schema it refers to.
    /// </summary>
    private static JsonNode Example(JsonObject schemas, string delivery, string path, string template)
    {
        var node = Resolve(schemas, schemas[delivery]);
        var parts = path.Split('.');

        foreach (var part in parts[..^1])
        {
            node = Resolve(schemas, Property(schemas, node, part)
                ?? throw new Exception($"{delivery} has no property {path}, which {template} lists"));
        }

        var property = Property(schemas, node, parts[^1])
            ?? throw new Exception($"{delivery} has no property {path}, which {template} lists");

        return property["example"] ?? Resolve(schemas, property)["example"]
            ?? throw new Exception($"The contract gives {delivery} {path} no example: give it a value other than null in the body line of {template}");
    }

    private static JsonObject Resolve(JsonObject schemas, JsonNode? schema)
    {
        while (schema?["$ref"]?.ToString() is { } reference)
        {
            schema = schemas[reference[(reference.LastIndexOf('/') + 1)..]];
        }

        return schema as JsonObject ?? throw new Exception("The webhooks contract refers to a schema it does not have");
    }

    private static JsonObject? Property(JsonObject schemas, JsonObject schema, string name)
    {
        if (schema["properties"]?[name] is JsonObject property)
        {
            return property;
        }

        // the last part first: a later part narrows what an earlier one declares, as a delivery model narrows the
        // untyped payload of the envelope
        foreach (var part in (schema["allOf"] as JsonArray ?? []).Reverse())
        {
            if (Property(schemas, Resolve(schemas, part), name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// One property of a delivery body, with the value the template gives it, if any.
    /// </summary>
    private sealed record BodyProperty(string Path, JsonNode? Value);

    /// <summary>
    /// The lines of an example, by index and count, that are put in ordinal order once filled in.
    /// </summary>
    private sealed record SortedRun(int Start, int Count);

    /// <summary>
    /// One tab's template: the lines of the example, by delivery model the field the handler prints and the
    /// properties of a delivery body, and the runs of lines to sort.
    /// </summary>
    private sealed record Template(
        ExampleTabs.Tab Tab,
        string Path,
        IReadOnlyList<string> Lines,
        IReadOnlyDictionary<string, string> Fields,
        IReadOnlyDictionary<string, IReadOnlyList<BodyProperty>> Bodies,
        IReadOnlyList<SortedRun> Sorted)
    {
        public IReadOnlyList<string> Render(WebhookMarkdown.WebhookPage page, JsonObject schemas)
        {
            var lines = Lines.Select(line => _variable.Replace(line, variable => Value(variable.Groups[1].Value, page, schemas))).ToList();

            foreach (var run in Sorted)
            {
                lines.Sort(run.Start, run.Count, StringComparer.Ordinal);
            }

            return lines;
        }

        private string Value(string variable, WebhookMarkdown.WebhookPage page, JsonObject schemas)
        {
            return variable switch
            {
                "trigger" => page.Trigger,
                "method" => Method(page.Trigger),
                "delivery" => Delivery(page),
                "field" => Fields.TryGetValue(Delivery(page), out var field)
                    ? field
                    : throw new Exception(
                        $"The {Tab.Label} webhook example states no field for {page.Delivery}, which '{page.Trigger}' delivers: add {{{{! field {page.Delivery}: ... }}}} to {Path}"),

                // The default encoder writes an apostrophe, like anything outside ASCII, as a \u escape: the body is
                // the same JSON either way, and this way it can stand between the single quotes of a shell.
                "body" => Body(page, schemas).ToJsonString(),

                // the headers copy what the body carries, unquoted
                "eventId" => EventValue(page, schemas, "id", variable),
                "eventTimestamp" => EventValue(page, schemas, "createOn", variable),
                _ => throw new Exception($"The {Tab.Label} webhook example uses {{{{{variable}}}}}, which is not filled in: {Path}")
            };
        }

        private string EventValue(WebhookMarkdown.WebhookPage page, JsonObject schemas, string property, string variable)
        {
            return Body(page, schemas)["event"]?[property] is JsonValue value
                ? value.ToString()
                : throw new Exception($"The {Tab.Label} webhook example uses {{{{{variable}}}}}, and its body has no event.{property}: {Path}");
        }

        /// <summary>
        /// A delivery of the page's trigger: the properties listed for every delivery model, then those listed for the
        /// page's own, in the order the template lists them.
        /// </summary>
        private JsonObject Body(WebhookMarkdown.WebhookPage page, JsonObject schemas)
        {
            var delivery = Delivery(page);

            if (!Bodies.TryGetValue(delivery, out var own))
            {
                throw new Exception(
                    $"The {Tab.Label} webhook example states no body for {delivery}, which '{page.Trigger}' delivers: add {{{{! body {delivery}: ... }}}} to {Path}");
            }

            var body = new JsonObject();

            foreach (var property in Bodies.GetValueOrDefault(EveryDelivery, []).Concat(own))
            {
                var parts = property.Path.Split('.');
                var target = body;

                foreach (var part in parts[..^1])
                {
                    if (target[part] is not JsonObject next)
                    {
                        next = [];
                        target[part] = next;
                    }

                    target = next;
                }

                target[parts[^1]] = property.Path == TriggerProperty
                    ? page.Trigger
                    : (property.Value ?? Example(schemas, delivery, property.Path, Path)).DeepClone();
            }

            return body;
        }

        private string Delivery(WebhookMarkdown.WebhookPage page)
        {
            return page.Delivery
                ?? throw new Exception($"'{page.Trigger}' names no delivery model for the {Tab.Label} webhook example: {Path}");
        }
    }
}
