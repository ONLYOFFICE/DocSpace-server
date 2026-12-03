/*
 * (c) Copyright Ascensio System SIA 2026
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

package com.example.codegen;

import org.openapitools.codegen.languages.Swift6ClientCodegen;
import io.swagger.v3.oas.models.Operation;
import io.swagger.v3.oas.models.servers.*;
import io.swagger.v3.oas.models.headers.*;
import static org.openapitools.codegen.utils.StringUtils.camelize;
import org.openapitools.codegen.*;
import org.openapitools.codegen.model.*;

import java.io.File;
import java.util.*;
import java.util.Map.Entry;
import java.util.stream.Collectors;

import io.swagger.v3.oas.models.OpenAPI;
import java.time.LocalDate;
import java.time.OffsetDateTime;
import java.time.format.DateTimeFormatter;
import java.time.format.DateTimeParseException;
import java.time.temporal.ChronoUnit;
import java.util.function.UnaryOperator;
import java.util.regex.Pattern;

public class MySwift6ClientCodegen extends Swift6ClientCodegen {
    protected String apiNamePrefix = "", apiNameSuffix = "Api";

    /**
     * The call snippets of the reference pages instead of the SDK: one file, with a snippet per
     * operation, written into the folder the run was given with -o.
     */
    private boolean snippetsOnly;

    private Snippets snippets;
    
    public MySwift6ClientCodegen() {
        super();
        this.templateDir = "templates/swift6";
        this.embeddedTemplateDir = "swift6";
    }

    @Override
    public void preprocessOpenAPI(io.swagger.v3.oas.models.OpenAPI openAPI) {
        Discriminators.strip(openAPI);
        super.preprocessOpenAPI(openAPI);
    }

    @Override
    public void processOpts() {
        super.processOpts();

        // Returns before the output folder is pointed at the SDK checkout (see CallSnippets.configure).
        snippetsOnly = CallSnippets.configure(this);
        if (snippetsOnly) {
            return;
        }

        this.outputFolder = "../../../../../sdk/docspace-api-sdk-swift";

        if (openAPI.getServers() != null && !openAPI.getServers().isEmpty()) {
            Server server = openAPI.getServers().get(0);
            ServerVariables serverVars = server.getVariables();
            if (serverVars != null){
                ServerVariable baseUrlVar = serverVars.get("baseUrl");
                if(baseUrlVar != null && "".equals(baseUrlVar.getDefault())){
                    baseUrlVar.setDefault("http://localhost:8092/");
                }
            }
        }

        supportingFiles.removeIf(f -> f.getTemplateFile().equals("git_push.sh.mustache") || 
            f.getDestinationFilename().equals(".openapi-generator-ignore")
        );

        supportingFiles.add(new SupportingFile(
            "AUTHORS.mustache", "", "AUTHORS.md"
        ));

        supportingFiles.add(new SupportingFile(
            "LICENSE.mustache", "", "LICENSE"
        ));

        supportingFiles.add(new SupportingFile(
            "CHANGELOG.mustache", "", "CHANGELOG.md"
        ));

        String sampleDir = "samples" + File.separator + "docspace-api-sdk-swift-sample";
        supportingFiles.add(new SupportingFile("sample_Package.swift.mustache", sampleDir, "Package.swift"));
        supportingFiles.add(new SupportingFile("sample_main.mustache", sampleDir + File.separator + "Sources" + File.separator + "Sample", "main.swift"));
    }

    /** Set on a model that modelObject.mustache declares as a final class rather than a struct. */
    static final String SWIFT_CLASS = "x-swift-class";

    /**
     * Set on each property in allVars of such a class: modelObject.mustache declares its setter
     * private(set). The additionalProperties of a class keep their public setter and subscript
     * (testTemplateKeepsThePublicSetterOfTheAdditionalPropertiesOfAClass).
     */
    static final String SWIFT_PRIVATE_SET = "x-swift-private-set";

    /**
     * Marks the models that reach themselves through properties of a model type (AiChatErrorPayload.cause
     * is an AiChatErrorPayload), so that modelObject.mustache declares them as final classes (why, see
     * commit aa88247a6f). The template also makes such a class @unchecked Sendable, and its properties
     * get private(set) setters, so they are not set from outside once it is built (additionalProperties
     * excepted, see SWIFT_PRIVATE_SET). A property that is an array or a dictionary is not followed. A oneOf model is followed into its variants;
     * modelOneOf.mustache does not read the mark, so a cycle made of oneOf models alone is not handled.
     */
    @Override
    public Map<String, ModelsMap> postProcessAllModels(Map<String, ModelsMap> objs) {
        Map<String, ModelsMap> result = super.postProcessAllModels(objs);

        Map<String, CodegenModel> models = new HashMap<>();
        for (ModelsMap modelsMap : result.values()) {
            for (ModelMap modelMap : modelsMap.getModels()) {
                models.put(modelMap.getModel().classname, modelMap.getModel());
            }
        }

        markClasses(models);
        return result;
    }

    /** Puts SWIFT_CLASS on each model that reaches itself and SWIFT_PRIVATE_SET on the properties in its allVars. */
    static void markClasses(Map<String, CodegenModel> models) {
        for (CodegenModel model : models.values()) {
            if (!reachesItself(model.classname, models)) {
                continue;
            }

            model.vendorExtensions.put(SWIFT_CLASS, true);
            // modelObject.mustache declares the properties from allVars, which holds objects of its own
            if (model.allVars != null) {
                model.allVars.forEach(property -> property.vendorExtensions.put(SWIFT_PRIVATE_SET, true));
            }
        }
    }

    /** Whether a model reaches itself through the models inlineModels names. */
    static boolean reachesItself(String start, Map<String, CodegenModel> models) {
        Deque<String> pending = new ArrayDeque<>(inlineModels(models.get(start), models));
        Set<String> seen = new HashSet<>();

        while (!pending.isEmpty()) {
            String name = pending.pop();
            if (name.equals(start)) {
                return true;
            }
            if (seen.add(name)) {
                pending.addAll(inlineModels(models.get(name), models));
            }
        }

        return false;
    }

    /**
     * The models a model holds: for a oneOf model, its variants of a model type; otherwise its
     * properties of a model type (with those of its allOf parents), not arrays, dictionaries or
     * string enums.
     */
    static List<String> inlineModels(CodegenModel model, Map<String, CodegenModel> models) {
        List<String> names = new ArrayList<>();
        if (model == null) {
            return names;
        }

        if (model.oneOf != null && !model.oneOf.isEmpty()) {
            for (String variant : model.oneOf) {
                CodegenModel target = models.get(variant);
                if (target != null && !target.isEnum) {
                    names.add(target.classname);
                }
            }

            return names;
        }

        List<CodegenProperty> properties = model.allVars != null && !model.allVars.isEmpty() ? model.allVars : model.vars;
        if (properties == null) {
            return names;
        }

        for (CodegenProperty property : properties) {
            CodegenModel target = property.isContainer ? null : models.get(property.complexType);
            if (target != null && !target.isEnum) {
                names.add(target.classname);
            }
        }

        return names;
    }

    // The third-party twin of a generic action (see ThirdPartyVariants): the string-id shape the document
    // carries as `x-thirdparty-variant`, exposed as an overload of the same method.
    @Override
    public CodegenOperation fromOperation(String path, String httpMethod, Operation operation, List<Server> servers) {
        CodegenOperation op = super.fromOperation(path, httpMethod, operation, servers);
        ThirdPartyVariants.attach(this, op, path, httpMethod, operation, servers, ThirdPartyVariants.Naming.OVERLOAD);
        return op;
    }

    @Override
    public void postProcess() {
        super.postProcess();

        if (snippetsOnly) {
            if (snippets != null) {
                CallSnippets.report(snippets.placeholders());
            }
            return;
        }

        StaleOutput.delete(this);
        LineEndings.normalize(this);
    }

    /**
     * Gives every operation what its call snippet needs. The third-party twin of an operation
     * (see ThirdPartyVariants) gets none: it is an overload of the same method, on the same page.
     */
    private void attachSnippets(OperationsMap objs, List<ModelMap> allModels) {
        if (snippets == null) {
            // The template names the cases of a oneOf with this, so the snippet names them the same way.
            snippets = new Snippets(openAPI, allModels, this::transformArrayTypeName);
        }

        String apiClass = String.valueOf(objs.getOperations().get("x-classname"));
        CallSnippets.attach(this, objs, operation -> snippets.attach(operation, apiClass));
    }

    /**
     * The name a oneOf case carries for the type of its variant: [Item] gives ArrayOfItem, a dictionary
     * is named after its values, [String: String] gives DictionaryOfString and [String: [Item]] gives
     * DictionaryOfArrayOfItem (MySwift6ClientCodegenTest). The base generator keeps the key of a
     * dictionary in the name (MySwift6ClientCodegenTest.testBaseKeepsTheKeyOfADictionary).
     */
    @Override
    public String transformArrayTypeName(String name) {
        String type = name.trim();
        if (type.startsWith("[") && type.endsWith("]")) {
            String inner = type.substring(1, type.length() - 1).trim();
            int colon = topLevelColon(inner);

            return colon >= 0
                    ? "DictionaryOf" + transformArrayTypeName(inner.substring(colon + 1))
                    : "ArrayOf" + transformArrayTypeName(inner);
        }

        return super.transformArrayTypeName(type);
    }

    /** The colon that separates the key of a dictionary type from its values, outside nested brackets; -1 if none. */
    private static int topLevelColon(String type) {
        int depth = 0;
        for (int i = 0; i < type.length(); i++) {
            char c = type.charAt(i);
            if (c == '[') {
                depth++;
            } else if (c == ']') {
                depth--;
            } else if (c == ':' && depth == 0) {
                return i;
            }
        }

        return -1;
    }

    @Override
    public OperationsMap postProcessOperationsWithModels(OperationsMap objs, List<ModelMap> allModels) {
        ThirdPartyVariants.insert(this, objs);

        super.postProcessOperationsWithModels(objs, allModels);

        if (objs != null && objs.getOperations() != null) {
            OperationMap operationMap = objs.getOperations();
            List<CodegenOperation> operationList = operationMap.getOperation();
            String className = operationMap.getClassname();
            operationMap.put("x-folder", folderOf(className));
            operationMap.put("x-classname", className);
            boolean shouldSupportFields = false;
            boolean supportUseAt = false;
            Map<String, Map<String, Object>> rateLimitHeaders = new LinkedHashMap<>();
            if (openAPI.getComponents() != null && openAPI.getComponents().getHeaders() != null) {
                Map<String, Header> componentHeaders = openAPI.getComponents().getHeaders();
                String[][] rateLimitHeaderDefs = {
                    {"X-RateLimit-Limit",     "x-rateLimitLimit"},
                    {"X-RateLimit-Remaining", "x-rateLimitRemaining"},
                    {"X-RateLimit-Reset",     "x-rateLimitReset"},
                    {"Retry-After",           "x-retryAfter"}
                };
                for (String[] def : rateLimitHeaderDefs) {
                    String name = def[0];
                    String vendorKey = def[1];
                    Header header = componentHeaders.get(name);
                    if (header != null) {
                        Map<String, Object> headerData = new LinkedHashMap<>();
                        headerData.put("name", name);
                        headerData.put("description", header.getDescription());
                        if (header.getSchema() != null && header.getSchema().getExample() != null) {
                            headerData.put("example", header.getSchema().getExample());
                        }
                        rateLimitHeaders.put(vendorKey, headerData);
                    }
                }
            }
            if (operationList != null) {
                for (CodegenOperation op : operationList) {
                    for (Map.Entry<String, Map<String, Object>> entry : rateLimitHeaders.entrySet()) {
                        op.vendorExtensions.put(entry.getKey(), entry.getValue());
                    }
                    if (op.operationId != null) {
                        String dashedId = toDashCase(op.operationId);
                        String seealsoUrl = "https://api.onlyoffice.com/docspace/api-backend/usage-api/" + dashedId + "/";
                        op.vendorExtensions.put("x-seealsoUrl", seealsoUrl);
                    }

                    if ("GET".equalsIgnoreCase(op.httpMethod)) {
                        boolean allAreQueryParams = op.allParams.stream()
                            .allMatch(p -> Boolean.TRUE.equals(p.isQueryParam));

                        boolean hasCountParam = op.allParams.stream()
                            .anyMatch(p -> "count".equals(p.baseName));

                        if (allAreQueryParams && hasCountParam) {
                            op.vendorExtensions.put("x-hasFieldsParam", true);
                            shouldSupportFields = true;
                        }
                    }
                    if ("GET".equalsIgnoreCase(op.httpMethod)
                        && "/api/2.0/files/recent".equals(op.path)) {

                        op.vendorExtensions.put("x-supportsUseAtMethod", true);
                        supportUseAt = true;
                    }
                    
                }
            }
            operationMap.put("x-supportsFields", shouldSupportFields);
            operationMap.put("x-supportsUseAt", supportUseAt);

            if (snippetsOnly) {
                attachSnippets(objs, allModels);
            }
        }

        return objs;
    }

    
    public Map<String, Object> postProcessSupportingFileData(Map<String, Object> objs) {
        super.postProcessSupportingFileData(objs);

        ApiInfoMap apiInfo = (ApiInfoMap) objs.get("apiInfo");
        Map<String, List<Map<String, Object>>> folderToApis = new LinkedHashMap<>();
        for (OperationsMap api : apiInfo.getApis()) {

            OperationMap operationMap = api.getOperations();
            String classname = operationMap.getClassname();
            String folder = folderOf(classname);
            api.put("x-folder", folder);
            api.put("x-classname", classname);

            folderToApis.computeIfAbsent(folder, k -> new ArrayList<>()).add(api);
        }

        List<Map<String, Object>> customApis = new ArrayList<>();
        for (Map.Entry<String, List<Map<String, Object>>> entry : folderToApis.entrySet()) {
            Map<String, Object> folderEntry = new HashMap<>();
            folderEntry.put("folder", entry.getKey());
            folderEntry.put("apis", entry.getValue());
            customApis.add(folderEntry);
        }

        objs.put("customApis", customApis);

        objs.put("x-authorizationUrl", "{{authBaseUrl}}/oauth2/authorize");
        objs.put("x-tokenUrl", "{{authBaseUrl}}/oauth2/token");
        objs.put("x-openIdConnectUrl", "{{authBaseUrl}}/.well-known/openid-configuration");

        String appName = (String) additionalProperties.get("appName");
        if (appName != null) {
            objs.put("appName", appName.toUpperCase());
        }

        return objs;
    }


    private final Map<String, TagParts> tagMap = new HashMap<>();
    private final Map<String, TagParts> apiNames = new HashMap<>();

    // Every API class of the module lives in one namespace, so the folder of its tag stays in the name to keep
    // it unique ("Files / Quota" and "People / Quota" are FilesQuotaApi and PeopleQuotaApi). A tag that repeats
    // its folder ("AI / AI", "Files / Files") or has none ("Backup") takes the folder alone: AIApi, FilesApi,
    // BackupApi. The base generator would name them <tag>API, which the suffix turned into AIAIAPIApi.
    @Override
    public String toApiName(String name) {
        TagParts parts = tagMap.get(name);
        if (parts == null) {
            parts = tagMap.get(camelize(name));
        }
        if (parts == null) {
            return camelize(name) + apiNameSuffix;
        }

        String base = parts.folderPart.equals(parts.classPart) ? parts.folderPart : parts.folderPart + parts.classPart;
        String apiName = base + apiNameSuffix;
        TagParts known = apiNames.putIfAbsent(apiName, parts);
        if (known != null && !known.original.equals(parts.original)) {
            throw new IllegalStateException("Tags '" + known.original + "' and '" + parts.original + "' both name the Swift API class " + apiName);
        }

        return apiName;
    }

    private String folderOf(String apiName) {
        TagParts parts = apiNames.get(apiName);

        return parts != null ? parts.folderPart : apiName;
    }

    @Override
    public String sanitizeTag(String tag) {
        String sanitized = super.sanitizeTag(tag);
        if (!tagMap.containsKey(sanitized)) {
            String[] parts = tag.split(" / ");
            String folderPart = parts[0];
            String classPart = (parts.length > 1) ? parts[1] : parts[0];

            TagParts info = new TagParts(
                tag,
                camelize(sanitizeName(folderPart)),
                camelize(sanitizeName(classPart))
            );

            tagMap.put(sanitized, info);
        }
        return sanitized;
    }

    private final Map<String, String> seenApiFilenames = new HashMap<String, String>();

    @Override
    public String apiFilename(String templateName, String tag) {
        String uniqueTag = uniqueCaseInsensitiveString(tag, seenApiFilenames);
        String suffix = apiTemplateFiles().get(templateName);
        TagParts tagParts = tagMap.get(camelize(uniqueTag));
        if (tagParts == null) {
            return apiFileFolder() + File.separator + toApiName(uniqueTag) + suffix;
        }

        // The file is named after its class. SwiftPM names object files after the source file alone, so two
        // files of one name in different folders would fail the build; the class names are unique already.
        return apiFileFolder() + File.separator + tagParts.folderPart + File.separator + toApiName(uniqueTag) + suffix;
    }

    // The API reference page is named after its class too, which is what the README links to.
    @Override
    public String toApiDocFilename(String name) {
        return toApiName(name);
    }

    // The document writes patterns for JavaScript; the base class wraps them in /.../ delimiters, which
    // NSRegularExpression would read as literal slashes, and leaves \/ unescaped for the Swift string literal.
    @Override
    public String toRegularExpression(String pattern) {
        if (pattern == null) {
            return null;
        }
        return pattern.replace("\\", "\\\\").replace("\"", "\\\"");
    }

    // A case named after a member every Swift type has (`X.Type`, `X.self`) cannot be declared or referenced.
    private static final Set<String> TYPE_MEMBER_NAMES = new HashSet<>(Arrays.asList("Type", "Protocol", "self", "Self"));

    @Override
    protected void postProcessEnumVars(List<Map<String, Object>> enumVars) {
        super.postProcessEnumVars(enumVars);
        escapeTypeMemberNames(enumVars);
    }

    // x-enum-varnames are applied after postProcessEnumVars, so their names are checked once more here.
    @Override
    protected void updateEnumVarsWithExtensions(List<Map<String, Object>> enumVars, Map<String, Object> vendorExtensions, String dataType) {
        super.updateEnumVarsWithExtensions(enumVars, vendorExtensions, dataType);
        escapeTypeMemberNames(enumVars);
    }

    private void escapeTypeMemberNames(List<Map<String, Object>> enumVars) {
        for (Map<String, Object> enumVar : enumVars) {
            Object name = enumVar.get("name");
            if (name instanceof String && TYPE_MEMBER_NAMES.contains(name)) {
                enumVar.put("name", "_" + name);
            }
        }
    }

    // Swift6 only turns oneOf into an enum of alternatives; an anyOf schema came out as an empty struct
    // that could not hold a value. For decoding and encoding the two are the same: the first type that fits.
    // Only an anyOf left with no fields is turned: one of objects gets the fields of its variants from the
    // generator and stays a struct (testAnyOfObjectsKeepsTheFieldsOfItsVariantsAndStaysAStruct).
    @Override
    public CodegenModel fromModel(String name, io.swagger.v3.oas.models.media.Schema model) {
        CodegenModel codegenModel = super.fromModel(name, model);
        if (codegenModel != null && codegenModel.oneOf.isEmpty() && !codegenModel.anyOf.isEmpty()
            && codegenModel.vars.isEmpty()) {
            codegenModel.oneOf.addAll(codegenModel.anyOf);
            codegenModel.anyOf.clear();
            codegenModel.vendorExtensions.put("x-is-one-of-interface", true);
        }
        // The document describes ApiDateTime as {utcTime, timeZoneOffset}, but the portal writes and reads it as
        // one string ("2026-10-15T14:00:00.0000000+03:00"); modelApiDateTime.mustache decodes and encodes that.
        if (codegenModel != null && codegenModel.classname != null && codegenModel.classname.endsWith("ApiDateTime")) {
            codegenModel.vendorExtensions.put("x-is-api-date-time", true);
        }
        return codegenModel;
    }

    private String uniqueCaseInsensitiveString(String value, Map<String, String> seenValues) {
        if (seenValues.keySet().contains(value)) {
            return seenValues.get(value);
        }

        Optional<Entry<String, String>> foundEntry = seenValues.entrySet().stream().filter(v -> v.getValue().toLowerCase(Locale.ROOT).equals(value.toLowerCase(Locale.ROOT))).findAny();
        if (foundEntry.isPresent()) {
            int counter = 0;
            String uniqueValue = value + "_" + counter;

            while (seenValues.values().stream().map(v -> v.toLowerCase(Locale.ROOT)).collect(Collectors.toList()).contains(uniqueValue.toLowerCase(Locale.ROOT))) {
                counter++;
                uniqueValue = value + "_" + counter;
            }

            seenValues.put(value, uniqueValue);
            return uniqueValue;
        }

        seenValues.put(value, value);
        return value;
    }

    private String toDashCase(String input) {
        return input.replaceAll("([a-z0-9])([A-Z])", "$1-$2")
                    .toLowerCase();
    }

    @Override
    public String getName() {
        return "my-swift6";
    }

    @Override
    public String getHelp() {
        return "Generates a custom Swift6 client";
    }

    /**
     * Builds what the call snippet of one operation needs beyond the template, as Swift: the labelled
     * arguments of the call, the request body and the type it is declared with, whether Foundation is
     * imported, and the header of the configuration that carries the operation's credential.
     * <p>
     * A model is built with labelled arguments of its initializer in the order it declares them: its
     * required fields, with the values the document states for them, and, where the value is built
     * from an example that is an object, every field that example names too, with the example's
     * values; any other optional field has a default in the SDK and is left out. An optional parameter
     * of a call has a default too and is left out, but for a file, the body and the first part of a
     * form that has no file and whose every part is optional (see firstPart). A oneOf, and an anyOf
     * that fromModel turns into one, is an enum of the SDK with a case for each variant, and takes the
     * case of the variant its example fits. An anyOf of objects is not turned: the generator gives it
     * the fields of its variants (MySwift6ClientCodegenTest), and it is built as a struct.
     */
    private static final class Snippets {

        static final String ARGUMENTS = "x-snippet-arguments";
        static final String BODY = "x-snippet-body";
        static final String BODY_TYPE = "x-snippet-body-type";
        static final String FOUNDATION = "x-snippet-foundation";

        /** The entry of the configuration's custom headers that carries the credential, as Swift writes it. */
        static final String HEADER = "x-snippet-header";

        /** Beyond this length the arguments of the body's initializer are put one per line. */
        private static final int LINE_LENGTH = 60;

        /** Beyond this length the call is put an argument per line: about what a code block of the page shows. */
        private static final int STATEMENT_LENGTH = 90;

        private static final int MAX_DEPTH = 4;

        /** An argument on a line of its own; the statements of main.swift stand at the margin. */
        private static final String ARGUMENT = "\n    ";

        /** Where the parenthesis of arguments put one per line closes: back at the statement. */
        private static final String STATEMENT = "\n";

        private static final String NIL_UUID = "UUID(uuidString: \"00000000-0000-0000-0000-000000000000\")!";

        /** A value of any type, or a free-form object, as the empty JSON object. */
        private static final String EMPTY_OBJECT = "[:]";

        private static final Pattern UUID_TEXT =
                Pattern.compile("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

        private static final Pattern STRING_LITERAL = Pattern.compile("\"(?:\\\\.|[^\"\\\\])*\"");

        /** A type of Foundation a snippet names; the SDK does not export Foundation along with itself. */
        private static final Pattern FOUNDATION_TYPE =
                Pattern.compile("(?<![.\\w])(?:Date|UUID|URL|ISO8601DateFormatter)(?!\\w)");

        /** A date and time as ISO8601DateFormatter reads it by default: whole seconds and an offset. */
        private static final DateTimeFormatter DATE_TIME = DateTimeFormatter.ofPattern("yyyy-MM-dd'T'HH:mm:ssXXX");

        private final OpenAPI openAPI;
        private final Map<String, CodegenModel> models;

        /** The name of a variant's type as its case carries it: [Item] gives ArrayOfItem. */
        private final UnaryOperator<String> caseName;

        /** Values the document states no example for, as "operationId: name", for the run's log. */
        private final List<String> placeholders = new ArrayList<>();

        /** The name of the file the snippet being built uploads (see CallSnippets.fileName). */
        private String fileName;

        Snippets(OpenAPI openAPI, List<ModelMap> allModels, UnaryOperator<String> caseName) {
            this.openAPI = openAPI;
            this.models = CallSnippets.models(allModels);
            this.caseName = caseName;
        }

        List<String> placeholders() {
            return placeholders;
        }

        void attach(CodegenOperation operation, String apiClass) {
            fileName = CallSnippets.fileName(operation);

            List<String> arguments = new ArrayList<>();
            String body = null;
            String bodyType = null;
            String firstPart = firstPart(operation);

            for (CodegenParameter parameter : operation.allParams) {
                String where = operation.operationIdOriginal + ": " + parameter.baseName;

                if (parameter.isBodyParam) {
                    Shape shape = Shape.of(parameter);
                    body = body(operation, shape, CallSnippets.plain(SpecExamples.requestBody(openAPI, operation)), where);
                    bodyType = bodyType(shape);
                    arguments.add(parameter.paramName + ": body");
                    continue;
                }

                boolean part = parameter.isFormParam && parameter.baseName.equals(firstPart);
                if (!parameter.required && !parameter.isFile && !parameter.isBinary && !part) {
                    continue;
                }

                Object example = CallSnippets.plain(parameter.isFormParam
                        ? SpecExamples.formField(openAPI, operation, parameter.baseName)
                        : SpecExamples.parameter(openAPI, operation, parameter.baseName, SpecExamples.location(parameter)));

                // An enum declared in place in a parameter is a type nested in the API class.
                Shape shape = Shape.of(parameter);
                if (parameter.isEnum) {
                    shape.enumType = apiClass + "." + parameter.enumName + "_" + operation.operationId;
                }

                arguments.add(parameter.paramName + ": " + value(shape, example, parameter.baseName, where, 0));
            }

            // Every method takes the configuration last; the snippet's carries the portal and the token.
            arguments.add("apiConfiguration: config");

            // The call is a statement at the margin, so the whole line counts: what stands before the
            // arguments is long here, a type and a method name after `try await`.
            String statement = (operation.returnType != null ? "let result = " : "") + "try await "
                    + apiClass + "." + operation.operationId + "()";
            String call = arguments(arguments, statement.length());
            operation.vendorExtensions.put(ARGUMENTS, call);
            if (body != null) {
                operation.vendorExtensions.put(BODY, body);
                if (bodyType != null) {
                    operation.vendorExtensions.put(BODY_TYPE, bodyType);
                }
            }

            String header = header(operation);
            if (header != null) {
                operation.vendorExtensions.put(HEADER, header);
            }

            if (foundation(call, body, bodyType)) {
                operation.vendorExtensions.put(FOUNDATION, true);
            }
        }

        /**
         * The form field a multipart call is given although it is optional, or null. The SDK unwraps the
         * parts it is given and stops on none, so a form that has no file and whose every field is
         * optional gets its first one - as for Kotlin (see {@link MyKotlinClientCodegen}).
         */
        private static String firstPart(CodegenOperation operation) {
            if (!operation.isMultipart || operation.formParams == null || operation.formParams.isEmpty()) {
                return null;
            }

            for (CodegenParameter parameter : operation.formParams) {
                if (parameter.required || parameter.isFile || parameter.isBinary) {
                    return null;
                }
            }

            return operation.formParams.get(0).baseName;
        }

        /**
         * The custom header that carries the credential the operation states (see
         * CallSnippets.credential), or null for an operation that states no security. The SDK has no
         * authorization of its own: the configuration's custom headers go with every request made with
         * it. So the access token goes as the Authorization header, and an API key in a cookie, such as
         * the x-signature of the OAuth client operations, as the Cookie header.
         */
        private static String header(CodegenOperation operation) {
            CallSnippets.Credential credential = CallSnippets.credential(operation);
            if (credential.isBearer()) {
                return CallSnippets.quote("Authorization") + ": " + CallSnippets.quote("Bearer YOUR_API_KEY");
            }
            if (credential.isCookie()) {
                return CallSnippets.quote("Cookie") + ": "
                        + CallSnippets.quote(credential.cookie + "=" + credential.cookieValue());
            }

            return null;
        }

        /** Whether the snippet names a type of Foundation, read from its code. */
        private static boolean foundation(String... code) {
            for (String part : code) {
                if (part != null && FOUNDATION_TYPE.matcher(STRING_LITERAL.matcher(part).replaceAll("\"\"")).find()) {
                    return true;
                }
            }

            return false;
        }

        private CodegenModel bodyModel(Shape shape) {
            return shape.isArray ? null : model(shape);
        }

        /**
         * The type `let body` is declared with, or null for a model, which its initializer names. A
         * literal alone would give a collection, a number or a JSON value a type of its own choosing.
         */
        private String bodyType(Shape shape) {
            CodegenModel model = bodyModel(shape);
            return model != null || shape.dataType == null ? null : plainType(shape.dataType);
        }

        /**
         * The request body. A model gets its required fields only, whatever the document states for
         * the body as a whole, so that it is the body the cURL tab sends; an array or a scalar takes the
         * example the document states for it, and a model inside one is built from its item's example.
         */
        private String body(CodegenOperation operation, Shape shape, Object example, String where) {
            CodegenModel model = bodyModel(shape);

            // A body that is an enum schema reaches the SDK as a string: the value of a member, chosen
            // as for any other enum.
            CodegenModel enumBody = model == null && "String".equals(plainType(shape.dataType))
                    ? CallSnippets.enumBody(openAPI, operation, models)
                    : null;
            if (enumBody != null) {
                Map<?, ?> member = member(enumBody.allowableValues, example, where);
                return CallSnippets.quote(CallSnippets.unquote(String.valueOf(member.get("value"))));
            }

            if (model == null || model.isEnum || isOneOf(model)) {
                return value(shape, example, "body", where, 0);
            }

            List<String> fields = fields(model, null, where, 0);
            String line = model.classname + "(" + String.join(", ", fields) + ")";

            return fields.isEmpty() || line.length() <= LINE_LENGTH
                    ? line
                    : model.classname + "(" + ARGUMENT + String.join("," + ARGUMENT, fields) + STATEMENT + ")";
        }

        private String construct(CodegenModel model, Object example, String where, int depth) {
            List<String> fields = fields(model, example, where, depth);

            // A model can contain itself; past this depth it is not built, and the place is left to the
            // reader.
            if (fields == null) {
                placeholders.add(where);
                return model.classname + "()";
            }

            return model.classname + "(" + String.join(", ", fields) + ")";
        }

        /**
         * The model's fields, as labelled arguments of its initializer in the order it declares them: the
         * required ones, and, when the value is built from an example that is an object, every field that
         * example names. A field the example names takes the example's value; null is nil where the
         * field's type takes nil (see takesNil), and otherwise counts as no example. Any other field takes
         * the example its property states. Null past the depth a model with fields to set is built to. A
         * model composed with allOf is one struct with the fields of its parent among its own.
         */
        private List<String> fields(CodegenModel model, Object example, String where, int depth) {
            List<String> fields = new ArrayList<>();

            if (model.allVars == null || model.allVars.isEmpty()) {
                return fields;
            }

            Map<?, ?> named = example instanceof Map ? (Map<?, ?>) example : Collections.emptyMap();
            Set<String> seen = new HashSet<>();
            for (CodegenProperty property : model.allVars) {
                boolean stated = named.containsKey(property.baseName);
                if ((!property.required && !stated) || !seen.add(property.name)) {
                    continue;
                }

                if (depth >= MAX_DEPTH) {
                    return null;
                }

                Object given = CallSnippets.plain(stated
                        ? named.get(property.baseName)
                        : SpecExamples.inheritedProperty(openAPI, model.name, property.baseName));
                Shape shape = Shape.of(property, model.classname);
                // An optional field is an optional argument of the initializer, which takes nil.
                shape.optional |= !property.required;
                fields.add(property.name + ": " + (stated && given == null && takesNil(shape) ? "nil"
                        : value(shape, given, property.baseName, where + "." + property.baseName, depth + 1)));
            }

            return fields;
        }

        /** Whether a value of the shape takes nil: an optional, or a JSON value, which reads nil as null. */
        private static boolean takesNil(Shape shape) {
            return shape.optional || takesNil(shape.dataType);
        }

        /** Whether a value of the type takes nil: an optional, or a JSON value, which reads nil as null. */
        private static boolean takesNil(String type) {
            return type != null && (type.endsWith("?") || "JSONValue".equals(type));
        }

        private String value(Shape shape, Object example, String name, String where, int depth) {
            if (shape.isFileList) {
                return "[" + file() + "]";
            }

            if (shape.isFile) {
                return file();
            }

            String enumValue = enumValue(shape, example, where);
            if (enumValue != null) {
                return enumValue;
            }

            if (shape.isArray) {
                if (shape.items == null) {
                    return typed(shape.dataType, example, name, where, depth);
                }

                List<String> items = new ArrayList<>();
                if (example instanceof List) {
                    for (Object item : (List<?>) example) {
                        Object plain = CallSnippets.plain(item);
                        items.add(plain == null && takesNil(shape.item())
                                ? "nil"
                                : value(shape.item(), plain, name, where, depth + 1));
                    }
                }

                if (items.isEmpty()) {
                    // A list the document requires items in gets one, standing in for them: an empty
                    // one would not make a valid request.
                    if (shape.minItems != null && shape.minItems > 0) {
                        items.add(value(shape.item(), null, name, where, depth + 1));
                    } else {
                        placeholders.add(where);
                    }
                }

                return "[" + String.join(", ", items) + "]";
            }

            if (shape.isMap) {
                return map(shape, example, name, where, depth);
            }

            // A free-form object is a dictionary of JSON values to the SDK.
            if (shape.isFreeFormObject) {
                return example instanceof Map ? literal(example) : EMPTY_OBJECT;
            }

            CodegenModel model = model(shape);
            if (model != null) {
                return isOneOf(model) ? oneOf(model, example, name, where, depth) : construct(model, example, where, depth);
            }

            return scalar(shape.dataType, shape.isDate, example, name, where);
        }

        /**
         * A dictionary with the entries of the example, an entry the example states as null as nil where
         * the dictionary's values take nil; one the document requires entries in and gives no example for
         * gets one standing in for them, which the log notes.
         */
        private String map(Shape shape, Object example, String name, String where, int depth) {
            List<String> entries = new ArrayList<>();
            if (example instanceof Map) {
                for (Map.Entry<?, ?> entry : ((Map<?, ?>) example).entrySet()) {
                    Object plain = CallSnippets.plain(entry.getValue());
                    entries.add(CallSnippets.quote(String.valueOf(entry.getKey())) + ": "
                            + (plain == null && entryTakesNil(shape) ? "nil" : entry(shape, plain, name, where, depth)));
                }
            }

            if (entries.isEmpty() && shape.minProperties != null && shape.minProperties > 0) {
                int logged = placeholders.size();
                entries.add(CallSnippets.quote("YOUR_KEY") + ": " + entry(shape, null, name, where, depth));
                if (placeholders.size() == logged) {
                    placeholders.add(where);
                }
            }

            return entries.isEmpty() ? EMPTY_OBJECT : "[" + String.join(", ", entries) + "]";
        }

        /** A value of a dictionary. A body parameter carries no item description, only the Swift type. */
        private String entry(Shape shape, Object example, String name, String where, int depth) {
            if (shape.items != null) {
                return value(shape.item(), example, name, where, depth + 1);
            }

            return typed(valueType(plainType(shape.dataType)), example, name, where, depth + 1);
        }

        /** Whether the values of a dictionary take nil (see takesNil). */
        private static boolean entryTakesNil(Shape shape) {
            return shape.items != null ? takesNil(shape.item()) : takesNil(valueType(plainType(shape.dataType)));
        }

        /** A value of a type the generator names by its Swift spelling only: [Int], [String: Int], Set<String>. */
        private String typed(String type, Object example, String name, String where, int depth) {
            String plainType = plainType(type);

            if (plainType.startsWith("[") && valueType(plainType) != null) {
                List<String> entries = new ArrayList<>();
                if (example instanceof Map) {
                    for (Map.Entry<?, ?> entry : ((Map<?, ?>) example).entrySet()) {
                        Object plain = CallSnippets.plain(entry.getValue());
                        entries.add(CallSnippets.quote(String.valueOf(entry.getKey())) + ": "
                                + (plain == null && takesNil(valueType(plainType)) ? "nil"
                                        : typed(valueType(plainType), plain, name, where, depth + 1)));
                    }
                }
                return entries.isEmpty() ? EMPTY_OBJECT : "[" + String.join(", ", entries) + "]";
            }

            if (plainType.startsWith("[") || plainType.startsWith("Set<")) {
                String itemType = plainType.substring(plainType.indexOf(plainType.startsWith("[") ? '[' : '<') + 1,
                        plainType.length() - 1);
                List<String> items = new ArrayList<>();
                if (example instanceof List) {
                    for (Object item : (List<?>) example) {
                        Object plain = CallSnippets.plain(item);
                        items.add(plain == null && takesNil(itemType) ? "nil" : typed(itemType, plain, name, where, depth + 1));
                    }
                }

                if (items.isEmpty()) {
                    placeholders.add(where);
                }

                return "[" + String.join(", ", items) + "]";
            }

            CodegenModel model = models.get(plainType);
            if (model == null) {
                return scalar(plainType, false, example, name, where);
            }

            if (model.isEnum) {
                Shape shape = new Shape();
                shape.complexType = plainType;
                return enumValue(shape, example, where);
            }

            return isOneOf(model) ? oneOf(model, example, name, where, depth) : construct(model, example, where, depth);
        }

        /** Whether the SDK makes the model an enum of its variants: a oneOf, or an anyOf that fromModel turned into one. */
        private static boolean isOneOf(CodegenModel model) {
            return Boolean.TRUE.equals(model.vendorExtensions.get("x-is-one-of-interface"))
                    && model.oneOf != null && !model.oneOf.isEmpty();
        }

        /**
         * A oneOf or anyOf: the case of the variant {@link CallSnippets#variant} picks, holding
         * the variant's value - `CopyAsRequestDestFolderId.typeInt(1)`. At the depth the models are built
         * to it is the first variant that is not a struct or a oneOf of its own, with no example, and the
         * place is logged.
         */
        private String oneOf(CodegenModel model, Object example, String name, String where, int depth) {
            List<String> variants = new ArrayList<>(model.oneOf);

            // A variant that is a model can lead back here, so at the depth the models are built to
            // only a variant that is not one ends the chain, and the place is left to the reader. A
            // oneOf of models alone cannot be built there.
            boolean stopped = depth + 1 >= MAX_DEPTH;
            String chosen;
            if (stopped) {
                variants.removeIf(this::isStructure);
                if (variants.isEmpty()) {
                    placeholders.add(where);
                    return model.classname + "()";
                }

                // The place is left to the reader, so no example is looked for either.
                chosen = variants.get(0);
                example = null;
            } else {
                CallSnippets.Choice<String> choice = CallSnippets.variant(openAPI, model, variants, example,
                        this::fits);
                chosen = choice.variant;
                example = choice.example;
            }

            int logged = placeholders.size();
            String value = typed(chosen, example, name, where, depth + 1);
            if (stopped && placeholders.size() == logged) {
                placeholders.add(where);
            }

            return model.classname + ".type" + caseName.apply(chosen) + "(" + value + ")";
        }

        /** Whether a variant is a model other than an enum: a struct, or a oneOf of its own. */
        private boolean isStructure(String type) {
            CodegenModel model = models.get(plainType(type));
            return model != null && !model.isEnum;
        }

        private boolean fits(String type, Object example) {
            if (example == null) {
                return false;
            }

            String plain = plainType(type);
            if (valueType(plain) != null) {
                return example instanceof Map;
            }

            if (plain.startsWith("[") || plain.startsWith("Set<")) {
                return example instanceof List;
            }

            switch (plain) {
                case "String":
                case "Date":
                case "UUID":
                case "URL":
                    return example instanceof String;
                case "Int":
                case "Int32":
                case "Int64":
                    return example instanceof Integer || example instanceof Long;
                case "Double":
                case "Float":
                case "Decimal":
                    return example instanceof Number;
                case "Bool":
                    return example instanceof Boolean;
                case "JSONValue":
                    return true;
                default:
                    CodegenModel model = models.get(plain);
                    if (model == null) {
                        return false;
                    }

                    // An enum fits only an example that names one of its members; any other is left to
                    // a variant beside it, such as a string.
                    return model.isEnum ? CallSnippets.member(model.allowableValues, example) != null : example instanceof Map;
            }
        }

        /**
         * A file, read by the SDK from the path it is given, named for what the operation takes (see
         * CallSnippets.fileName).
         */
        private String file() {
            return "URL(fileURLWithPath: " + CallSnippets.quote(fileName) + ")";
        }

        /**
         * An enum member. An enum schema is an enum of the SDK, and so is an enum declared in place in a
         * model - a type nested in it - or in a parameter, nested in the API class.
         */
        private String enumValue(Shape shape, Object example, String where) {
            // An array or a dictionary of enum values is built a value at a time.
            if (shape.isArray || shape.isMap) {
                return null;
            }

            // A parameter typed by an enum schema names it in its type rather than as a model.
            CodegenModel model = model(shape);
            if (model == null && shape.dataType != null) {
                model = models.get(plainType(shape.dataType));
            }

            String type;
            Map<String, Object> allowableValues;
            if (model != null && model.isEnum) {
                type = model.classname;
                allowableValues = model.allowableValues;
            } else if (shape.isEnum) {
                type = shape.enumType;
                allowableValues = shape.allowableValues;
            } else {
                return null;
            }

            Object values = allowableValues == null ? null : allowableValues.get("enumVars");
            if (!(values instanceof List) || ((List<?>) values).isEmpty()) {
                return null;
            }

            Map<?, ?> chosen = member(allowableValues, example, where);
            return type == null ? String.valueOf(chosen.get("value")) : type + "." + chosen.get("name");
        }

        /** The member of an enum the example names, or else the first one, which the log notes. */
        private Map<?, ?> member(Map<String, Object> allowableValues, Object example, String where) {
            Map<?, ?> chosen = CallSnippets.member(allowableValues, example);
            if (chosen == null) {
                placeholders.add(where);
                chosen = (Map<?, ?>) ((List<?>) allowableValues.get("enumVars")).get(0);
            }

            return chosen;
        }

        private CodegenModel model(Shape shape) {
            if (shape.complexType != null && models.containsKey(shape.complexType)) {
                return models.get(shape.complexType);
            }

            return shape.isModel ? models.get(plainType(shape.dataType)) : null;
        }

        /**
         * A value of a plain type, as the literal of the Swift type it has in the SDK. Swift gives a
         * number literal the integer or floating-point type of the place it stands in.
         */
        private String scalar(String type, boolean isDate, Object example, String name, String where) {
            String simple = type == null ? "" : plainType(type);
            String text = example == null ? null : SpecExamples.text(example);

            switch (simple) {
                case "Date":
                    return isDate ? date(text, where) : dateTime(text, where);
                case "UUID":
                    return uuid(text, where);
                case "JSONValue":
                    if (example != null) {
                        return literal(example);
                    }
                    placeholders.add(where);
                    return EMPTY_OBJECT;
                default:
                    break;
            }

            if (text == null) {
                placeholders.add(where);
                return placeholder(simple, name);
            }

            switch (simple) {
                case "String":
                    return CallSnippets.quote(text);
                case "Int":
                case "Int32":
                case "Int64":
                case "Double":
                case "Float":
                case "Decimal":
                    return text;
                case "Bool":
                    return text.toLowerCase(Locale.ROOT);
                case "URL":
                    return "URL(string: " + CallSnippets.quote(text) + ")!";
                default:
                    return "nil";
            }
        }

        private static String placeholder(String type, String name) {
            switch (type) {
                case "String":
                    return CallSnippets.quote(CallSnippets.placeholderName(name));
                case "Int":
                case "Int32":
                case "Int64":
                case "Double":
                case "Float":
                case "Decimal":
                    return "0";
                case "Bool":
                    return "false";
                case "URL":
                    return "URL(string: " + CallSnippets.quote(CallSnippets.placeholderName(name)) + ")!";
                default:
                    return "nil";
            }
        }

        /**
         * A date and time, read by Foundation's ISO8601DateFormatter, which by default takes whole
         * seconds and an offset; a fraction of a second the example states is dropped.
         */
        private String dateTime(String text, String where) {
            if (text != null) {
                try {
                    return isoDate(OffsetDateTime.parse(text).truncatedTo(ChronoUnit.SECONDS).format(DATE_TIME));
                } catch (DateTimeParseException notADateTime) {
                    try {
                        LocalDate.parse(text);
                        return isoDate(text + "T00:00:00Z");
                    } catch (DateTimeParseException notADate) {
                        // Falls through to the placeholder.
                    }
                }
            }

            placeholders.add(where);
            return "Date()";
        }

        /** A date: the SDK holds it as a Date too, at midnight UTC. */
        private String date(String text, String where) {
            if (text != null) {
                String day = text.length() > 10 ? text.substring(0, 10) : text;
                try {
                    LocalDate.parse(day);
                    return isoDate(day + "T00:00:00Z");
                } catch (DateTimeParseException notADate) {
                    // Falls through to the placeholder.
                }
            }

            placeholders.add(where);
            return "Date()";
        }

        private static String isoDate(String text) {
            return "ISO8601DateFormatter().date(from: " + CallSnippets.quote(text) + ")!";
        }

        private String uuid(String text, String where) {
            // UUID(uuidString:) gives nil for a text that is not one, so an example such as "1" counts as none.
            if (text == null || !UUID_TEXT.matcher(text).matches()) {
                placeholders.add(where);
                return NIL_UUID;
            }

            return "UUID(uuidString: " + CallSnippets.quote(text) + ")!";
        }

        /** An example of a value of any type, as the literal of the JSON value it holds. */
        private static String literal(Object example) {
            if (example == null) {
                return "nil";
            }
            if (example instanceof String) {
                return CallSnippets.quote((String) example);
            }
            if (example instanceof List) {
                List<String> items = new ArrayList<>();
                for (Object item : (List<?>) example) {
                    items.add(literal(CallSnippets.plain(item)));
                }
                return "[" + String.join(", ", items) + "]";
            }
            if (example instanceof Map) {
                List<String> entries = new ArrayList<>();
                for (Map.Entry<?, ?> entry : ((Map<?, ?>) example).entrySet()) {
                    entries.add(CallSnippets.quote(String.valueOf(entry.getKey())) + ": "
                            + literal(CallSnippets.plain(entry.getValue())));
                }
                return entries.isEmpty() ? EMPTY_OBJECT : "[" + String.join(", ", entries) + "]";
            }

            return SpecExamples.text(example);
        }

        /** The arguments on one line, or one per line once the statement they stand in gets long. */
        private static String arguments(List<String> arguments, int around) {
            String line = String.join(", ", arguments);
            if (around + line.length() <= STATEMENT_LENGTH) {
                return line;
            }

            return ARGUMENT + String.join("," + ARGUMENT, arguments) + STATEMENT;
        }

        /** A type without the mark of an optional. */
        private static String plainType(String type) {
            return type != null && type.endsWith("?") ? type.substring(0, type.length() - 1) : type;
        }

        /** The value type of a dictionary type, [String: Int] giving Int; null for any other type. */
        private static String valueType(String type) {
            if (type == null || !type.startsWith("[") || !type.endsWith("]")) {
                return null;
            }

            int depth = 0;
            for (int i = 1; i < type.length() - 1; i++) {
                char c = type.charAt(i);
                if (c == '[' || c == '<') {
                    depth++;
                } else if (c == ']' || c == '>') {
                    depth--;
                } else if (c == ':' && depth == 0) {
                    return type.substring(i + 1, type.length() - 1).trim();
                }
            }

            return null;
        }

        /** What the snippet needs to know about the type of a parameter or a property. */
        private static final class Shape {
            String dataType;
            String complexType;
            String enumType;
            boolean isEnum;
            boolean isArray;
            boolean isMap;
            boolean isFreeFormObject;
            boolean isModel;
            boolean isDate;
            boolean isFile;
            boolean isFileList;

            /** Whether the SDK types the value as an optional, which takes nil. */
            boolean optional;
            Integer minItems;
            Integer minProperties;
            Map<String, Object> allowableValues;
            CodegenProperty items;

            static Shape of(CodegenParameter parameter) {
                Shape shape = new Shape();
                shape.dataType = parameter.dataType;
                shape.complexType = parameter.baseType;
                shape.isEnum = parameter.isEnum;
                shape.isArray = parameter.isArray;
                shape.isMap = parameter.isMap;
                shape.isFreeFormObject = parameter.isFreeFormObject;
                shape.isModel = parameter.isModel;
                shape.isDate = parameter.isDate;
                shape.isFile = parameter.isFile || parameter.isBinary;
                shape.isFileList = (shape.isFile && parameter.isCollectionFormatMulti)
                        || (parameter.isArray && parameter.items != null && (parameter.items.isFile || parameter.items.isBinary));
                shape.minItems = parameter.minItems;
                shape.minProperties = parameter.getMinProperties();
                shape.allowableValues = parameter.allowableValues;
                shape.items = parameter.items;
                return shape;
            }

            /** The shape of a property; an enum declared in place in it is a type nested in its model. */
            static Shape of(CodegenProperty property, String owner) {
                Shape shape = new Shape();
                shape.dataType = property.dataType;
                shape.complexType = property.complexType;
                shape.enumType = owner == null ? null : owner + "." + nestedEnum(property.datatypeWithEnum);
                shape.isEnum = property.isEnum;
                shape.isArray = property.isArray;
                shape.isMap = property.isMap;
                shape.isFreeFormObject = property.isFreeFormObject;
                shape.isModel = property.isModel;
                shape.isDate = property.isDate;
                shape.isFile = property.isFile || property.isBinary;
                shape.isFileList = property.isArray && property.items != null && (property.items.isFile || property.items.isBinary);
                shape.optional = property.isNullable;
                shape.minItems = property.minItems;
                shape.minProperties = property.getMinProperties();
                shape.allowableValues = property.allowableValues;
                shape.items = property.items;
                return shape;
            }

            /** The enum type a property's type names: Role in Role, [Role] or [String: Role]. */
            private static String nestedEnum(String type) {
                String name = type == null ? "" : plainType(type);
                String value = valueType(name);
                if (value != null) {
                    name = value;
                }
                return name.replace("[", "").replace("]", "").replace("?", "").trim();
            }

            /** The shape of an item of this array; an enum declared in place for the items is the array's. */
            Shape item() {
                Shape item = of(items, null);
                if (item.isEnum) {
                    item.enumType = enumType;
                }
                return item;
            }
        }
    }
}