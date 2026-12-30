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

import java.io.File;
import java.time.OffsetDateTime;
import java.time.format.DateTimeParseException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.IdentityHashMap;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Objects;
import java.util.Set;
import java.util.function.UnaryOperator;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import com.google.common.collect.ImmutableMap;
import com.samskivert.mustache.Mustache;
import io.swagger.v3.oas.models.OpenAPI;
import io.swagger.v3.oas.models.Operation;
import io.swagger.v3.oas.models.info.License;
import io.swagger.v3.oas.models.media.MediaType;
import io.swagger.v3.oas.models.media.Schema;
import io.swagger.v3.oas.models.parameters.Parameter;
import io.swagger.v3.oas.models.parameters.RequestBody;
import io.swagger.v3.oas.models.responses.ApiResponse;
import io.swagger.v3.oas.models.security.SecurityRequirement;
import io.swagger.v3.oas.models.security.SecurityScheme;
import io.swagger.v3.oas.models.servers.Server;
import io.swagger.v3.oas.models.servers.ServerVariable;
import io.swagger.v3.oas.models.servers.ServerVariables;
import org.openapitools.codegen.CodegenDiscriminator;
import org.openapitools.codegen.CodegenModel;
import org.openapitools.codegen.CodegenOperation;
import org.openapitools.codegen.CodegenParameter;
import org.openapitools.codegen.CodegenProperty;
import org.openapitools.codegen.CodegenResponse;
import org.openapitools.codegen.CodegenSecurity;
import org.openapitools.codegen.SupportingFile;
import org.openapitools.codegen.languages.RustClientCodegen;
import org.openapitools.codegen.model.ApiInfoMap;
import org.openapitools.codegen.model.ModelMap;
import org.openapitools.codegen.model.ModelsMap;
import org.openapitools.codegen.model.OperationsMap;
import org.openapitools.codegen.templating.mustache.ReplaceAllLambda;
import org.openapitools.codegen.utils.ModelUtils;

import static org.openapitools.codegen.utils.StringUtils.camelize;
import static org.openapitools.codegen.utils.StringUtils.underscore;

public class MyRustClientCodegen extends RustClientCodegen {

    /** What the types of the models crate module start with, wherever the generator writes them itself. */
    private static final String MODELS_PREFIX = "models::";

    /** The type of a value without a schema type. It holds null itself. */
    private static final String ANY_TYPE = "serde_json::Value";

    /** Media types whose body is a sequence of JSON values that arrive one by one. */
    private static final String NDJSON = "application/x-ndjson";
    private static final String SERVER_SENT_EVENTS = "text/event-stream";

    /** The one model of the values that are either a number or a string, such as the id of a file. */
    private static final String INTEGER_OR_STRING = "IntegerOrString";

    /** The type of a file to send, which apis/mod.rs has. The base class takes a path only. */
    private static final String FILE_UPLOAD = "FileUpload";

    /**
     * A scheme the document describes as a header of the same name. The server has no such header: it takes the key from
     * {@code Authorization: Bearer}, as the description of the scheme says.
     */
    private static final String API_KEY_BEARER = "ApiKeyBearer";

    /** The models that are one plain value in Rust. A field holds them as they are, the other models in a {@code Box}. */
    private static final Set<String> PLAIN_VALUES = new HashSet<>(Arrays.asList(INTEGER_OR_STRING, "ApiDateTime"));

    /** The other types whose text in Rust is their text in a request. {@code DateTime} becomes one in {@code api.mustache}. */
    private static final Set<String> PLAIN_TYPES = new HashSet<>(
        Arrays.asList("String", "uuid::Uuid", "bool", "i32", "i64", "f32", "f64", "chrono::NaiveDate"));

    /**
     * {@code application/json} and the range of all types. {@code api.mustache} sends a body that is neither a file nor a form
     * as {@code application/json}, whatever the document names.
     */
    private static final Pattern JSON_BODY = Pattern.compile("(?i)(application/json|\\*/\\*)\\s*(;.*)?");

    /** The types {@code IntegerOrString} has a {@code From} for. */
    private static final Set<String> INTEGERS_AND_STRINGS = new HashSet<>(
        Arrays.asList("i32", "i64", "String", MODELS_PREFIX + INTEGER_OR_STRING));

    private static final Set<String> COPIED_TYPES = new HashSet<>(
        Arrays.asList("bool", "i32", "i64", "f32", "f64", MODELS_PREFIX + "ApiDateTime"));

    private static final Pattern MODEL_IN_TYPE = Pattern.compile(MODELS_PREFIX + "(\\w+)");

    /**
     * The names the base class makes up for an object that a response, or a variant of one, describes in place. Equal
     * objects share the name of the first one, so it can be the name of another response.
     */
    private static final String DESCRIBED_IN_PLACE = ".*(\\d{3}Response|AnyOf|OneOf)\\d*";

    /**
     * The version of Rust that Cargo.toml and README.md name: the oldest one the current releases of tokio and reqwest
     * support.
     */
    private static final String RUST_VERSION = "1.85";

    /** Whether the run writes the call snippets of the reference pages instead of the SDK (see CallSnippets). */
    private boolean snippetsOnly;

    /** Builds those snippets; null in an ordinary run. */
    private Snippets snippets;

    public MyRustClientCodegen() {
        super();

        this.templateDir = "templates/rust";
        this.embeddedTemplateDir = "rust";

        typeMapping.replaceAll((type, name) -> "std::path::PathBuf".equals(name) ? FILE_UPLOAD : name);
        languageSpecificPrimitives.add(FILE_UPLOAD);
    }

    @Override
    public String getName() {
        return "my-rust";
    }

    @Override
    public String getHelp() {
        return "Generates a custom Rust client";
    }

    @Override
    public void processOpts() {
        super.processOpts();

        // Before the output folder: StaleOutput would remove the SDK from it.
        snippetsOnly = CallSnippets.configure(this);
        if (snippetsOnly) {
            return;
        }

        this.outputFolder = "../../../../../sdk/docspace-api-sdk-rust";

        // Brings tokio and the streams of reqwest into Cargo.toml. The base class does it only for a document that has a
        // file to send, while FileUpload and the comments of the streaming operations rely on them in any case.
        additionalProperties.put("useAsyncFileStream", true);

        additionalProperties.put("rustVersion", RUST_VERSION);

        supportingFiles.removeIf(file -> "git_push.sh.mustache".equals(file.getTemplateFile()));
        supportingFiles.add(new SupportingFile("date_time.mustache", "src", "date_time.rs"));
        supportingFiles.add(new SupportingFile("numeric_enum.mustache", "src", "numeric_enum.rs"));
        supportingFiles.add(new SupportingFile("one_of.mustache", "src", "one_of.rs"));
        supportingFiles.add(new SupportingFile("string_enum.mustache", "src", "string_enum.rs"));
        supportingFiles.add(new SupportingFile("AUTHORS.mustache", "", "AUTHORS.md"));
        supportingFiles.add(new SupportingFile("LICENSE.mustache", "", "LICENSE"));
        supportingFiles.add(new SupportingFile("CHANGELOG.mustache", "", "CHANGELOG.md"));

        String sampleDir = "samples" + File.separator + "docspace-api-sdk-rust-sample";
        supportingFiles.add(new SupportingFile("sample_Cargo.mustache", sampleDir, "Cargo.toml"));
        supportingFiles.add(new SupportingFile("sample_main.mustache", sampleDir + File.separator + "src", "main.rs"));

        if (openAPI.getServers() != null && !openAPI.getServers().isEmpty()) {
            Server server = openAPI.getServers().get(0);
            ServerVariables serverVars = server.getVariables();
            if (serverVars != null) {
                ServerVariable baseUrlVar = serverVars.get("baseUrl");
                if (baseUrlVar != null && "".equals(baseUrlVar.getDefault())) {
                    baseUrlVar.setDefault("http://localhost:8092/");
                }
            }
        }
    }

    /**
     * The section of the document and the group in it: {@code Files / Folders} is {@code files} and
     * {@code folders}. A tag without a section has the same folder and class part.
     */
    private TagParts tagParts(String tag) {
        String[] parts = tag.split(" / ", 2);
        String folderPart = joinBrokenWords(underscore(sanitizeName(parts[0])));
        String classPart = parts.length > 1 ? joinBrokenWords(underscore(sanitizeName(parts[1]))) : folderPart;

        return new TagParts(tag, folderPart, classPart);
    }

    /**
     * The key the operations are grouped by, which also names the module, the docs page and the class: snake case with
     * the section first. The base class glues the words of the tag together instead, and {@code AI / BYOK} then comes
     * out as the module {@code aibyok_api}.
     */
    @Override
    public String sanitizeTag(String tag) {
        TagParts parts = tagParts(tag);

        return parts.folderPart.equals(parts.classPart) && !tag.contains(" / ")
            ? parts.classPart
            : parts.folderPart + "_" + parts.classPart;
    }

    /** Puts together the words the snake case takes apart: {@code OAuth}, {@code uiD} and {@code Write1H}. */
    private static String joinBrokenWords(String name) {
        return name
            .replaceAll("(^|_)o_auth(?![a-z])", "$1oauth")
            .replaceAll("^ui_d$", "uid")
            .replaceAll("_write(\\d)_h$", "_write_$1h");
    }

    /** Adds what the tables of the docs need: a pipe in a text would end the cell. */
    @Override
    protected ImmutableMap.Builder<String, Mustache.Lambda> addMustacheLambdas() {
        return super.addMustacheLambdas().put("tableCell", new ReplaceAllLambda("\\|", "\\\\|"));
    }

    /** The name of a field and of a parameter. */
    @Override
    public String toVarName(String name) {
        return joinBrokenWords(super.toVarName(name));
    }

    @Override
    public String toOperationId(String operationId) {
        return joinBrokenWords(super.toOperationId(operationId));
    }

    /**
     * Gives the values that are either an integer or a string one model of their own. The document describes the choice
     * anew at each place, and each place came out as a model with the same two variants.
     */
    @Override
    public void preprocessOpenAPI(OpenAPI openAPI) {
        super.preprocessOpenAPI(openAPI);

        // The templates read the license of the document, which is the one of the server.
        if (additionalProperties.containsKey("licenseName")) {
            openAPI.getInfo().setLicense(new License().name(additionalProperties.get("licenseName").toString()));
        }
        checkSecurity(openAPI);
        additionalProperties.put("rustCookies", cookies(openAPI));

        Map<String, Schema> schemas = ModelUtils.getSchemas(openAPI);
        Map<String, Schema> repeated = new HashMap<>();
        for (Map.Entry<String, Schema> entry : schemas.entrySet()) {
            if (isIntegerOrString(entry.getValue())) {
                repeated.put(entry.getKey(), entry.getValue());
            }
        }
        schemas.keySet().removeAll(repeated.keySet());

        List<Schema> users = new ArrayList<>(schemas.values());
        parameters(openAPI).forEach(parameter -> users.add(parameter.getSchema()));
        users.addAll(schemasOfBodies(openAPI));

        Set<Schema<?>> visited = Collections.newSetFromMap(new IdentityHashMap<>());
        for (Schema<?> schema : users) {
            finishSchema(schema, repeated, visited);
        }

        if (!repeated.isEmpty()) {
            Schema<Object> model = new Schema<>();
            model.setDescription("A value the API takes as a number or as a string, such as an id: "
                + "a number in the portal itself, a string in a third-party storage.");
            model.setOneOf(Arrays.asList(new Schema<>().type("integer"), new Schema<>().type("string")));
            schemas.put(INTEGER_OR_STRING, model);
        }
    }

    private static Map<String, SecurityScheme> securitySchemes(OpenAPI openAPI) {
        return openAPI.getComponents() == null || openAPI.getComponents().getSecuritySchemes() == null
            ? Collections.emptyMap()
            : openAPI.getComponents().getSecuritySchemes();
    }

    /**
     * Stops at a security scheme the SDK cannot send. The base class leaves out one that it does not know and one that
     * the document does not describe, and the request would go without a credential.
     */
    private static void checkSecurity(OpenAPI openAPI) {
        Map<String, SecurityScheme> schemes = securitySchemes(openAPI);
        schemes.forEach(MyRustClientCodegen::credentialField);

        for (Operation operation : operations(openAPI)) {
            List<SecurityRequirement> accepted = operation.getSecurity() != null ? operation.getSecurity() : openAPI.getSecurity();
            for (SecurityRequirement requirement : accepted != null ? accepted : Collections.<SecurityRequirement>emptyList()) {
                for (String name : requirement.keySet()) {
                    if (!schemes.containsKey(name)) {
                        throw new IllegalStateException("The security scheme " + name + " of the operation "
                            + operation.getOperationId() + " is not described in the document.");
                    }
                }
            }
        }
    }

    /**
     * The field of {@code Configuration} that holds the credential of the scheme. The schemes of a token differ in how it is
     * obtained, not in how it is sent: a token of the portal, an API key and an OAuth token all go into
     * {@code Authorization: Bearer}.
     */
    private static String credentialField(String name, SecurityScheme scheme) {
        SecurityScheme.Type type = scheme.getType();
        String kind = String.valueOf(type);

        if (API_KEY_BEARER.equals(name) || type == SecurityScheme.Type.OAUTH2 || type == SecurityScheme.Type.OPENIDCONNECT) {
            return "access_token";
        }
        if (type == SecurityScheme.Type.HTTP) {
            if ("bearer".equalsIgnoreCase(scheme.getScheme())) {
                return "access_token";
            }
            if ("basic".equalsIgnoreCase(scheme.getScheme())) {
                return "basic_auth";
            }
            kind += " " + scheme.getScheme();
        }
        if (type == SecurityScheme.Type.APIKEY) {
            if (scheme.getIn() == SecurityScheme.In.COOKIE) {
                return cookieField(scheme.getName());
            }
            kind = "a key in a header or in a query";
        }

        throw new IllegalStateException("The security scheme " + name + " is " + kind
            + ", which configuration.mustache has no field for.");
    }

    private static String cookieField(String cookie) {
        return underscore(cookie.replace('-', '_'));
    }

    /**
     * What {@code configuration.mustache} needs to write the credentials that are sent as a cookie, each cookie once: two
     * schemes of the document describe the same one.
     */
    private static List<Map<String, Object>> cookies(OpenAPI openAPI) {
        Map<String, Map<String, Object>> cookies = new LinkedHashMap<>();
        for (Map.Entry<String, SecurityScheme> entry : securitySchemes(openAPI).entrySet()) {
            SecurityScheme scheme = entry.getValue();
            if (scheme.getType() != SecurityScheme.Type.APIKEY || API_KEY_BEARER.equals(entry.getKey())) {
                continue;
            }

            String field = credentialField(entry.getKey(), scheme);
            Map<String, Object> cookie = new HashMap<>();
            cookie.put("cookie", scheme.getName());
            cookie.put("field", field);
            cookie.put("credential", camelize(field));
            cookie.put("description", scheme.getDescription());
            cookies.putIfAbsent(scheme.getName(), cookie);
        }

        return new ArrayList<>(cookies.values());
    }

    /**
     * Whether the schema is a choice of an integer and a string. A {@code number} counts as an integer: the document has
     * it only for ids that the AI service takes. An integer may have a format: the normalizer gives {@code int32} to one
     * whose document has none, and the shared model has room for any of them.
     */
    private static boolean isIntegerOrString(Schema<?> schema) {
        List<Schema> variants = schema.getOneOf() != null ? schema.getOneOf() : schema.getAnyOf();
        if (variants == null || variants.size() != 2 || hasProperties(schema)) {
            return false;
        }

        boolean number = false;
        boolean string = false;
        for (Schema<?> variant : variants) {
            boolean integer = "integer".equals(variant.getType());
            if (variant.getEnum() != null || !integer && variant.getFormat() != null) {
                return false;
            }
            number |= integer || "number".equals(variant.getType());
            string |= "string".equals(variant.getType());
        }

        return number && string;
    }

    private static List<Operation> operations(OpenAPI openAPI) {
        List<Operation> operations = new ArrayList<>();
        if (openAPI.getPaths() != null) {
            openAPI.getPaths().values().forEach(path -> operations.addAll(path.readOperations()));
        }

        return operations;
    }

    private static List<Parameter> parameters(OpenAPI openAPI) {
        List<Parameter> parameters = new ArrayList<>();
        if (openAPI.getPaths() != null) {
            openAPI.getPaths().values().forEach(path -> addAll(parameters, path.getParameters()));
        }
        operations(openAPI).forEach(operation -> addAll(parameters, operation.getParameters()));
        if (openAPI.getComponents() != null) {
            addAll(parameters, values(openAPI.getComponents().getParameters()));
        }

        return parameters;
    }

    /** The schemas of what the operations take and answer with. */
    private static List<Schema> schemasOfBodies(OpenAPI openAPI) {
        List<RequestBody> bodies = new ArrayList<>();
        List<ApiResponse> responses = new ArrayList<>();
        for (Operation operation : operations(openAPI)) {
            if (operation.getRequestBody() != null) {
                bodies.add(operation.getRequestBody());
            }
            addAll(responses, values(operation.getResponses()));
        }
        if (openAPI.getComponents() != null) {
            addAll(bodies, values(openAPI.getComponents().getRequestBodies()));
            addAll(responses, values(openAPI.getComponents().getResponses()));
        }

        List<MediaType> mediaTypes = new ArrayList<>();
        bodies.forEach(body -> addAll(mediaTypes, values(body.getContent())));
        responses.forEach(response -> addAll(mediaTypes, values(response.getContent())));

        List<Schema> schemas = new ArrayList<>();
        mediaTypes.forEach(mediaType -> schemas.add(mediaType.getSchema()));

        return schemas;
    }

    private static <T> Collection<T> values(Map<String, T> map) {
        return map == null ? null : map.values();
    }

    private static <T> void addAll(List<T> list, Collection<T> values) {
        if (values != null) {
            list.addAll(values);
        }
    }

    /**
     * Points the references to the replaced schemas, wherever they are inside the schema, at the shared model, and marks the
     * maps that may be null: the normalizer of an OpenAPI 3.1 document leaves their list of types as it is.
     */
    private static void finishSchema(Schema<?> schema, Map<String, Schema> replaced, Set<Schema<?>> visited) {
        if (schema == null || !visited.add(schema)) {
            return;
        }
        if (schema.getTypes() != null && schema.getTypes().contains("null")) {
            schema.setNullable(true);
        }
        Schema<?> target = schema.get$ref() == null ? null : replaced.get(ModelUtils.getSimpleRef(schema.get$ref()));
        if (target != null) {
            schema.set$ref("#/components/schemas/" + INTEGER_OR_STRING);
            if (ModelUtils.isNullable(target)) {
                schema.setNullable(true);
            }
            keepExample(schema, target);
        }

        List<Schema> inner = new ArrayList<>();
        inner.add(schema.getItems());
        if (schema.getAdditionalProperties() instanceof Schema) {
            inner.add((Schema) schema.getAdditionalProperties());
        }
        if (schema.getProperties() != null) {
            inner.addAll(schema.getProperties().values());
        }
        for (List<Schema> composed : Arrays.asList(schema.getAllOf(), schema.getAnyOf(), schema.getOneOf())) {
            if (composed != null) {
                inner.addAll(composed);
            }
        }
        for (Schema<?> entry : inner) {
            finishSchema(entry, replaced, visited);
        }
    }

    /** Leaves the example of the replaced schema, or else of its first variant that has one, beside the reference. */
    private static void keepExample(Schema<?> reference, Schema<?> replaced) {
        List<Schema> sources = new ArrayList<>();
        sources.add(reference);
        sources.add(replaced);
        addAll(sources, replaced.getOneOf());
        addAll(sources, replaced.getAnyOf());

        for (Schema<?> source : sources) {
            Object example = SpecExamples.schemaExample(source);
            if (example != null) {
                reference.setExample(example);
                return;
            }
        }
    }

    private static boolean hasProperties(Schema<?> schema) {
        return schema.getProperties() != null && !schema.getProperties().isEmpty();
    }

    @Override
    public CodegenModel fromModel(String name, Schema model) {
        // The base class knows variants in a oneOf only, and glues the fields of an anyOf together.
        if (model != null && model.getAnyOf() != null && model.getOneOf() == null && !hasProperties(model)) {
            model.setOneOf(model.getAnyOf());
            model.setAnyOf(null);
        }

        List<String> descriptions = unwrapOneOfReferences(model);
        CodegenModel result = super.fromModel(name, model);

        if (descriptions != null) {
            List<CodegenProperty> variants = result.getComposedSchemas().getOneOf();
            for (int i = 0; i < variants.size(); i++) {
                if (descriptions.get(i) != null) {
                    variants.get(i).description = escapeText(descriptions.get(i));
                    variants.get(i).unescapedDescription = descriptions.get(i);
                }
            }
        }

        if (result.getComposedSchemas() != null && result.getComposedSchemas().getOneOf() != null) {
            nameVariants(result.classname, result.getComposedSchemas().getOneOf());
        }

        return result;
    }

    /**
     * Gives the inherited fields the schemas of the parent back. The base class puts a copy of each into {@code properties},
     * made through the JSON of OpenAPI 3.1. That JSON has no {@code nullable}, the mark the normalizer replaces the type
     * {@code null} with, so the copy no longer allows null, for the field and for the entries inside it.
     */
    @Override
    protected void addVars(CodegenModel model, Map<String, Schema> properties, List<String> required,
        Map<String, Schema> allProperties, List<String> allRequired) {
        if (properties != null && allProperties != null) {
            for (Map.Entry<String, Schema> property : properties.entrySet()) {
                Schema<?> original = allProperties.get(property.getKey());
                if (original == null) {
                    continue;
                }
                // The base class adds the values of all parents to the copy of an enum called "type".
                if (Objects.equals(original.getEnum(), property.getValue().getEnum())) {
                    property.setValue(original);
                } else {
                    property.getValue().setNullable(original.getNullable());
                }
            }
        }

        super.addVars(model, properties, required, allProperties, allRequired);
    }

    /**
     * Shortens the names of variants the base class makes too long to read: {@code Array} and {@code Object} for an array
     * and an object described in place, and {@code Builtin} for {@code AiBuiltinProviderType} in {@code AiProviderType},
     * which repeats the name of the union. The other variants keep the name of their model or type.
     */
    private static void nameVariants(String union, List<CodegenProperty> variants) {
        List<String> names = new ArrayList<>();
        for (CodegenProperty variant : variants) {
            String name = variant.name;
            if (variant.isArray) {
                name = "Array";
            } else if (name.matches(DESCRIBED_IN_PLACE)) {
                name = "Object";
            } else {
                name = withoutUnionName(name, union);
            }
            names.add(name);
        }

        // Two arrays, for example: the long names tell them apart.
        if (new HashSet<>(names).size() < names.size()) {
            return;
        }
        for (int i = 0; i < names.size(); i++) {
            variants.get(i).name = names.get(i);
        }
    }

    /** The words the name of the variant adds inside the name of the union; the name as it is when it does not hold it. */
    private static String withoutUnionName(String variant, String union) {
        int added = variant.length() - union.length();
        for (int start = 1; added > 0 && start < union.length(); start++) {
            if (variant.startsWith(union.substring(0, start)) && variant.endsWith(union.substring(start))
                && Character.isUpperCase(union.charAt(start)) && Character.isUpperCase(variant.charAt(start))) {
                return variant.substring(start, start + added);
            }
        }

        return variant;
    }

    /**
     * Puts back the plain {@code $ref} of the {@code oneOf} entries that carry a description beside it (see
     * {@link #isWrappedReference}). The base class names a variant after the reference or the type of the entry, finds
     * neither and fails with a NullPointerException.
     *
     * @return the description of each entry, null for one that has none; null when no entry was changed.
     */
    private static List<String> unwrapOneOfReferences(Schema<?> model) {
        if (model == null || model.getOneOf() == null) {
            return null;
        }

        List<Schema> entries = new ArrayList<>();
        List<String> descriptions = new ArrayList<>();
        boolean changed = false;
        for (Schema<?> entry : model.getOneOf()) {
            if (isWrappedReference(entry)) {
                entries.add(plainReference(entry));
                descriptions.add(entry.getDescription());
                changed = true;
            } else {
                entries.add(entry);
                descriptions.add(null);
            }
        }

        if (!changed) {
            return null;
        }

        model.setOneOf(entries);
        return descriptions;
    }

    /**
     * Whether the schema is a reference that had something beside it, a description usually: the normalizer of an
     * OpenAPI 3.1 document turns such a schema into an {@code allOf} of that one reference.
     */
    private static boolean isWrappedReference(Schema<?> schema) {
        return schema.get$ref() == null
            && schema.getAllOf() != null && schema.getAllOf().size() == 1
            && schema.getAllOf().get(0).get$ref() != null
            && (schema.getProperties() == null || schema.getProperties().isEmpty())
            && schema.getOneOf() == null && schema.getAnyOf() == null;
    }

    private static Schema<?> plainReference(Schema<?> wrapped) {
        Schema<Object> reference = new Schema<>();
        reference.set$ref(wrapped.getAllOf().get(0).get$ref());
        reference.setNullable(wrapped.getNullable());
        reference.setDefault(wrapped.getDefault());
        reference.setExtensions(wrapped.getExtensions());

        return reference;
    }

    /**
     * Reads a parameter whose reference has a description beside it like one with the reference alone. The base class
     * knows the type of the former only as "any": it wrote {@code models::models::Name}, or a plain string when the
     * operation has a path parameter. The description beside the reference is not written: the parameter has its own.
     */
    @Override
    public CodegenParameter fromParameter(Parameter parameter, Set<String> imports) {
        if (parameter.getSchema() != null && isWrappedReference(parameter.getSchema())) {
            parameter.setSchema(plainReference(parameter.getSchema()));
        }

        // A query has no way to write a null entry, so the entries of a parameter stay plain values.
        Schema<?> entry = containerEntry(parameter.getSchema());
        if (entry != null) {
            entry.setNullable(null);
        }

        return super.fromParameter(parameter, imports);
    }

    /**
     * Finishes what the operation answers with: {@code Option} where the document allows null, the response itself for
     * a stream, and a mark on the errors whose body is plain text.
     */
    @Override
    public CodegenOperation fromOperation(String path, String httpMethod, Operation operation, List<Server> servers) {
        CodegenOperation result = super.fromOperation(path, httpMethod, operation, servers);

        for (CodegenResponse response : result.responses) {
            Set<String> mediaTypes = response.getContent() == null
                ? Collections.emptySet()
                : response.getContent().keySet();

            if (!response.is2xx) {
                if ("String".equals(response.dataType) && mediaTypes.contains("text/plain")) {
                    response.vendorExtensions.put("x-rust-plain-text", true);
                }
            } else if (mediaTypes.contains(NDJSON) || mediaTypes.contains(SERVER_SENT_EVENTS)) {
                returnStream(result, mediaTypes.contains(NDJSON));
            } else if (result.returnType != null && result.returnType.equals(response.dataType)
                && ModelUtils.isNullable((Schema<?>) response.schema)) {
                result.returnType = "Option<" + result.returnType + ">";
            }
        }

        checkParameters(result, operation.getOperationId());
        dropFormPrefix(result);
        groupOptionalParameters(result);
        ThirdPartyVariants.attach(this, result, path, httpMethod, operation, servers, ThirdPartyVariants.Naming.SIBLING);

        return result;
    }

    /** Stops at a parameter that {@code api.mustache} has no right way to write (see {@link #unwritable}). */
    private void checkParameters(CodegenOperation operation, String operationId) {
        for (CodegenParameter parameter : operation.allParams) {
            String place = unwritable(parameter, operation.isMultipart);
            if (place != null) {
                throw new IllegalStateException("The parameter " + parameter.baseName + " of the operation " + operationId
                    + " is " + place + ", which api.mustache cannot write.");
            }
        }
    }

    /**
     * Why {@code api.mustache} cannot write the parameter; null when it can. For what is named here its code does not compile,
     * panics in a call, or sends the request without the parameter, with a value that the server does not read there, or with a
     * media type that the document does not name.
     *
     * <p>The template writes a plain value (see {@link #isPlain}) in a query, a path, a header and a form, but neither null nor a
     * string in the format byte or number in a path, and no required null in a form that is not multipart. Besides it, it writes:
     * in a query, an object with the style {@code deepObject} and an array of plain values; in a header, an array of strings or
     * of dates; in a multipart form, files; as a body, one file, and any other value when one of the media
     * types of the body is {@code application/json} or the range of all types (see {@link #JSON_BODY}).
     */
    private String unwritable(CodegenParameter parameter, boolean multipart) {
        boolean requiredOrNull = parameter.required && parameter.isNullable;
        boolean plain = !parameter.isArray && isPlain(parameter.dataType, parameter.isEnum || parameter.isEnumRef);

        if (parameter.isCookieParam) {
            return "sent in a cookie";
        }
        if (parameter.isBodyParam) {
            if (FILE_UPLOAD.equals(parameter.dataType)) {
                return requiredOrNull ? "a required file that may be null" : null;
            }
            if (parameter.dataType.contains(FILE_UPLOAD)) {
                return "a body of several files";
            }
            boolean json = parameter.getContent() == null
                || parameter.getContent().keySet().stream().anyMatch(type -> JSON_BODY.matcher(type).matches());

            return json ? null : "a body without the media type application/json";
        }
        if (parameter.isFormParam) {
            if (parameter.isFile) {
                return !multipart ? "a file in a form that is not multipart/form-data"
                    : requiredOrNull ? "a required file that may be null" : null;
            }
            if (parameter.isArray) {
                return "an array in a form";
            }
            if (!plain) {
                return "an object in a form";
            }

            return !multipart && requiredOrNull ? "a required value that may be null in a form that is not multipart/form-data" : null;
        }

        if (parameter.getContent() != null) {
            return "described by a media type";
        }
        String style = parameter.style;
        if (style != null && !style.equals(parameter.isQueryParam ? "form" : "simple")
            && !(parameter.isQueryParam && parameter.isDeepObject)) {
            return "in the style " + style;
        }
        if (parameter.isQueryParam) {
            return unwritableInQuery(parameter, plain, requiredOrNull);
        }
        if (parameter.isPathParam) {
            // The template encodes a text by isString, which the formats byte and number do not have.
            boolean encoded = !"String".equals(parameter.dataType) || parameter.isString;

            return !plain ? "an array or an object in a path"
                : parameter.isNullable ? "a part of a path that may be null"
                : encoded ? null : "a string in a path in a format that is not encoded there";
        }
        if (parameter.isArray) {
            boolean texts = "Vec<String>".equals(parameter.dataType)
                || ("Vec<" + typeMapping.get("DateTime") + ">").equals(parameter.dataType);

            return texts ? null : "an array in a header of something else than strings and dates";
        }

        return plain ? null : "an object in a header";
    }

    private String unwritableInQuery(CodegenParameter parameter, boolean plain, boolean requiredOrNull) {
        if (parameter.isDeepObject) {
            if (plain || parameter.isArray) {
                return "in the style deepObject without being an object";
            }

            // The template has the style for an optional object, and for a required one only in the branch of null.
            return parameter.required && !(requiredOrNull && parameter.isModel) ? "a required object in the style deepObject" : null;
        }
        if (parameter.isArray) {
            CodegenProperty entry = parameter.items;
            if (entry == null || !isPlain(entry.dataType, entry.isEnum || entry.isEnumRef)) {
                return "an array in a query of something else than plain values";
            }

            return requiredOrNull ? "a required array in a query that may be null" : null;
        }

        return plain ? null : "an object in a query without the style deepObject";
    }

    /** Whether {@code Display} of the type gives the text the server reads: a string, a number, a boolean, a date or an enum. */
    private boolean isPlain(String type, boolean isEnum) {
        String name = type.startsWith(MODELS_PREFIX) ? type.substring(MODELS_PREFIX.length()) : type;

        return isEnum || PLAIN_TYPES.contains(name) || PLAIN_VALUES.contains(name) || typeMapping.get("DateTime").equals(name);
    }

    /** Lists the fields of {@code Configuration} the operation accepts. */
    private void nameCredentials(CodegenOperation operation) {
        if (operation.authMethods == null) {
            return;
        }

        Set<String> fields = new LinkedHashSet<>();
        for (CodegenSecurity scheme : operation.authMethods) {
            fields.add(credentialField(scheme.name, securitySchemes(openAPI).get(scheme.name)));
        }

        List<Map<String, Object>> credentials = new ArrayList<>();
        for (String field : fields) {
            Map<String, Object> credential = new HashMap<>();
            credential.put("field", field);
            credential.put("credential", camelize(field));
            credentials.add(credential);
        }
        operation.vendorExtensions.put("x-rust-credentials", credentials);
    }

    /**
     * Names the parameters of a form without the part that all of its fields begin with: {@code file} for
     * {@code insertFile.file}. The names inside the request stay as they are.
     */
    private void dropFormPrefix(CodegenOperation operation) {
        Set<String> prefixes = new HashSet<>();
        for (CodegenParameter parameter : operation.formParams) {
            prefixes.add(parameter.baseName.substring(0, parameter.baseName.indexOf('.') + 1));
        }
        if (prefixes.size() != 1 || prefixes.contains("")) {
            return;
        }

        int prefix = prefixes.iterator().next().length();
        Set<String> names = new HashSet<>();
        for (CodegenParameter parameter : operation.allParams) {
            names.add(parameter.isFormParam ? toParamName(parameter.baseName.substring(prefix)) : parameter.paramName);
        }
        if (names.size() < operation.allParams.size()) {
            return;
        }

        for (List<CodegenParameter> parameters : Arrays.asList(operation.allParams, operation.formParams)) {
            for (CodegenParameter parameter : parameters) {
                if (parameter.isFormParam) {
                    parameter.paramName = toParamName(parameter.baseName.substring(prefix));
                }
            }
        }
    }

    /**
     * Marks the parameters that go into the {@code Params} struct of the operation: the optional ones, apart from the
     * body. An operation has one body at most, and nearly every call sends it, so it stays an argument.
     */
    private static void groupOptionalParameters(CodegenOperation operation) {
        for (CodegenParameter parameter : operation.allParams) {
            if (!parameter.required && !parameter.isBodyParam) {
                parameter.vendorExtensions.put("x-rust-optional", true);
            }
        }
    }

    /**
     * Writes the third-party twin of a generic action (see {@link ThirdPartyVariants}) as a function of its own, right
     * after the one for a numeric id: Rust has no overloads. The two share their error type and their {@code Params}
     * struct where these are the same.
     */
    @Override
    public OperationsMap postProcessOperationsWithModels(OperationsMap objs, List<ModelMap> allModels) {
        ThirdPartyVariants.insert(this, objs);
        OperationsMap result = super.postProcessOperationsWithModels(objs, allModels);

        Set<String> models = new HashSet<>();
        for (ModelMap model : allModels) {
            models.add(model.getModel().classname);
        }

        CodegenOperation original = null;
        for (CodegenOperation operation : result.getOperations().getOperation()) {
            nameTypes(operation);
            nameCredentials(operation);
            linkDocs(operation, models);
            if (operation.vendorExtensions.containsKey(ThirdPartyVariants.IS_VARIANT)) {
                shareTypes(original, operation);
            } else {
                original = operation;
            }
        }

        if (snippetsOnly) {
            attachSnippets(result, allModels);
        }

        return result;
    }

    /** Gives every operation what its call snippet needs. */
    private void attachSnippets(OperationsMap objs, List<ModelMap> allModels) {
        if (snippets == null) {
            snippets = new Snippets(openAPI, allModels, String.valueOf(additionalProperties.get("externCrateName")),
                typeMapping.get("DateTime"), this::toModelFilename);
        }

        CallSnippets.attach(this, objs, operation -> snippets.attach(operation, toApiFilename(operation.baseName)));
    }

    /**
     * Names the docs pages of the models the operation takes and returns. The base class links every type, and
     * {@code Vec<String>} led to {@code String.md}, which nothing writes.
     */
    private static void linkDocs(CodegenOperation operation, Set<String> models) {
        for (CodegenParameter parameter : operation.allParams) {
            String page = docsPage(parameter.dataType, models);
            if (page != null) {
                parameter.vendorExtensions.put("x-rust-doc-page", page);
            }
        }

        String page = docsPage(operation.returnType, models);
        if (page != null) {
            operation.vendorExtensions.put("x-rust-return-page", page);
        }
    }

    /** The model the type names, by itself or as the entry of an array or a map; null when it names none. */
    private static String docsPage(String type, Set<String> models) {
        if (type == null) {
            return null;
        }

        Matcher model = MODEL_IN_TYPE.matcher(type);
        String name = model.find() ? model.group(1) : type;

        return models.contains(name) ? name : null;
    }

    /** Gives the operation the names of its types, and the marks to declare them. */
    private static void nameTypes(CodegenOperation operation) {
        operation.vendorExtensions.put("x-rust-error", operation.operationIdCamelCase + "Error");
        operation.vendorExtensions.put("x-rust-declares-error", true);
        if (!optionalParameters(operation).isEmpty()) {
            operation.vendorExtensions.put("x-rust-params", operation.operationIdCamelCase + "Params");
            operation.vendorExtensions.put("x-rust-declares-params", true);
        }
    }

    private static void shareTypes(CodegenOperation original, CodegenOperation twin) {
        original.vendorExtensions.put("x-rust-twin", twin.operationId);
        twin.vendorExtensions.put("x-rust-twin", original.operationId);

        if (errors(original).equals(errors(twin))) {
            shareType("error", original, twin);
        }
        if (!optionalParameters(original).isEmpty() && optionalParameters(original).equals(optionalParameters(twin))) {
            shareType("params", original, twin);
        }
    }

    private static void shareType(String type, CodegenOperation original, CodegenOperation twin) {
        original.vendorExtensions.put("x-rust-shares-" + type, twin.operationId);
        twin.vendorExtensions.put("x-rust-" + type, original.vendorExtensions.get("x-rust-" + type));
        twin.vendorExtensions.remove("x-rust-declares-" + type);
    }

    /** The name and the type of each field of the {@code Params} struct. */
    private static List<String> optionalParameters(CodegenOperation operation) {
        List<String> parameters = new ArrayList<>();
        for (CodegenParameter parameter : operation.allParams) {
            if (parameter.vendorExtensions.containsKey("x-rust-optional")) {
                parameters.add(parameter.paramName + ": " + parameter.dataType);
            }
        }

        return parameters;
    }

    /** The status, the type and the way of reading of each error. */
    private static List<String> errors(CodegenOperation operation) {
        List<String> errors = new ArrayList<>();
        for (CodegenResponse response : operation.responses) {
            if (!response.is2xx) {
                errors.add(response.code + ": " + response.dataType + " "
                    + response.vendorExtensions.containsKey("x-rust-plain-text"));
            }
        }

        return errors;
    }

    /**
     * Makes the operation return the response with its body unread. The body is not one JSON value, and it is of use
     * while it still arrives.
     */
    private static void returnStream(CodegenOperation operation, boolean ndjson) {
        String note = "Returns the response with its body unread: take the body with `chunk()` or `bytes_stream()`. "
            + "A chunk can end in the middle of a line. ";
        note += ndjson
            ? "Each line is one `" + operation.returnType + "` in JSON; an empty line only keeps the connection open."
            : "Each `data:` line holds one `" + operation.returnType + "` in JSON, except `data: [DONE]`, which closes a "
                + "complete stream; a line that starts with `:` only keeps the connection open.";

        operation.notes = operation.notes == null || operation.notes.isEmpty() ? note : operation.notes + " " + note;
        operation.unescapedNotes = operation.notes;
        // The templates return reqwest::Response for a file as well.
        operation.isResponseFile = true;
        operation.returnType = "reqwest::Response";
        operation.returnTypeIsPrimitive = true;
    }

    /**
     * The API templates write {@code models::} in front of the type of a parameter that is a model or an enum of the
     * document, and expect the bare name. The type of a form field already has the prefix, and came out as
     * {@code models::models::Name}.
     */
    @Override
    public void postProcessParameter(CodegenParameter parameter) {
        super.postProcessParameter(parameter);

        // The condition the templates put the prefix under.
        boolean prefixedByTemplate = !parameter.isString && !parameter.isUuid
            && !parameter.isPrimitiveType && !parameter.isContainer;

        if (prefixedByTemplate && parameter.dataType != null && parameter.dataType.startsWith(MODELS_PREFIX)) {
            parameter.dataType = parameter.dataType.substring(MODELS_PREFIX.length());
        }

        if (parameter.isBodyParam) {
            return;
        }

        // Outside of a body in JSON it is written as its text, the way the templates write an enum. The base class takes a
        // choice of types for any value at all, and turns that into a string.
        if (PLAIN_VALUES.contains(parameter.dataType)) {
            parameter.isModel = false;
            parameter.isAnyType = false;
            parameter.isEnumRef = true;
        }

        // A date, or an array or a map of dates: the text is made in the same way for all of them.
        if (parameter.dataType != null && parameter.dataType.contains(typeMapping.get("DateTime"))) {
            parameter.vendorExtensions.put("x-rust-date", true);
        }
    }

    /**
     * Reads an integer without a format as {@code i64}. The base class takes {@code i32}, and the document leaves the
     * format out for values that do not fit it, such as a quota in bytes.
     */
    @Override
    public String getSchemaType(Schema schema) {
        boolean hasFormat = schema.getFormat() != null && !schema.getFormat().isEmpty();

        return "integer".equals(schema.getType()) && !hasFormat ? "i64" : super.getSchemaType(schema);
    }

    /** Writes the entries of an array or a map as {@code Option} where the document allows null for them. */
    @Override
    public String getTypeDeclaration(Schema schema) {
        String type = super.getTypeDeclaration(schema);
        Schema<?> entry = containerEntry(unaliasSchema(schema));
        if (entry == null || !ModelUtils.isNullable(entry)) {
            return type;
        }

        String entryType = getTypeDeclaration(entry);
        if (ANY_TYPE.equals(entryType)) {
            return type;
        }

        String container = type.substring(0, type.lastIndexOf(entryType));

        return container + "Option<" + entryType + ">>";
    }

    /** The schema of the entries of an array or a map; null for any other schema. */
    private static Schema<?> containerEntry(Schema<?> schema) {
        if (schema == null) {
            return null;
        }
        if (ModelUtils.isArraySchema(schema)) {
            return ModelUtils.getSchemaItems(schema);
        }

        return ModelUtils.isMapSchema(schema) ? ModelUtils.getAdditionalProperties(schema) : null;
    }

    /**
     * Gives each enum, of the document or of a property, what {@code enum.mustache} needs to write it, and marks what
     * {@code model.mustache} reads in a way of its own: the properties that hold dates and {@code ApiDateTime}.
     */
    @Override
    public ModelsMap postProcessModels(ModelsMap objs) {
        ModelsMap result = super.postProcessModels(objs);

        for (ModelMap entry : result.getModels()) {
            CodegenModel model = entry.getModel();
            if (model.isEnum) {
                model.vendorExtensions.put("x-rust-enum",
                    enumContext(model.classname, model.isInteger, true, model.allowableValues, model.vendorExtensions));
            }

            // The document describes it as an object, but the server writes and reads one string.
            if ("ApiDateTime".equals(model.classname)) {
                model.vendorExtensions.put("x-is-api-date-time", true);
            }

            for (CodegenProperty property : model.vars) {
                // The template puts a Box around a model, and only a model that can hold itself needs one.
                if (property.isModel && property.dataType != null
                    && PLAIN_VALUES.contains(property.dataType.replace(MODELS_PREFIX, ""))) {
                    property.isModel = false;
                }

                // A date, or an array or a map of dates: the reader is the same for all of them.
                if (property.dataType != null && property.dataType.contains(typeMapping.get("DateTime"))) {
                    property.vendorExtensions.put("x-rust-date", true);
                }

                if (property.isEnum) {
                    // The enum of an array is the one of its entries: the array itself is never an integer.
                    CodegenProperty value = property.mostInnerItems != null ? property.mostInnerItems : property;
                    // An enum of one value is a constant that tells the variants of a union apart: it stays strict.
                    boolean open = enumVars(property.allowableValues).size() > 1;
                    property.vendorExtensions.put("x-rust-enum",
                        enumContext(property.enumName, value.isInteger, open, property.allowableValues, value.vendorExtensions));
                }
            }
        }

        return result;
    }

    /**
     * Gives each union without a discriminator what {@code union.mustache} needs to tell the variants apart. That takes
     * the fields of other models, so all of them have to be ready.
     */
    @Override
    public Map<String, ModelsMap> postProcessAllModels(Map<String, ModelsMap> objs) {
        Map<String, ModelsMap> result = super.postProcessAllModels(objs);

        Map<String, CodegenModel> models = new HashMap<>();
        for (ModelsMap entry : result.values()) {
            for (ModelMap model : entry.getModels()) {
                models.put(MODELS_PREFIX + model.getModel().classname, model.getModel());
            }
        }

        Set<String> names = new HashSet<>();
        models.values().forEach(model -> names.add(model.classname));

        for (CodegenModel model : models.values()) {
            for (CodegenProperty property : model.vars) {
                String page = docsPage(property.dataType, names);
                if (page != null) {
                    property.vendorExtensions.put("x-rust-doc-page", page);
                }
            }

            if (INTEGER_OR_STRING.equals(model.classname)) {
                model.vendorExtensions.put("x-is-integer-or-string", true);
            } else if (model.discriminator != null) {
                // Inside {{#discriminator}} the templates see the extensions of the discriminator, not of the model.
                model.discriminator.getVendorExtensions().put("x-rust-common-fields", commonFields(model, models));
            } else if (model.discriminator == null && model.getComposedSchemas() != null
                && model.getComposedSchemas().getOneOf() != null) {
                describeVariants(model, models);
            }
        }

        return result;
    }

    /**
     * The fields every variant of the model has, for a method that reads the field whichever variant it is. A field whose
     * type differs between the variants is left out, unless the types are a number and a string, as the ids are.
     */
    private static List<Map<String, Object>> commonFields(CodegenModel union, Map<String, CodegenModel> models) {
        List<CodegenModel> variants = new ArrayList<>();
        union.discriminator.getMappedModels().forEach(mapped -> variants.add(models.get(MODELS_PREFIX + mapped.getModelName())));

        List<Map<String, Object>> fields = new ArrayList<>();
        if (variants.isEmpty() || variants.contains(null)) {
            return fields;
        }

        for (CodegenProperty first : variants.get(0).vars) {
            // The variant itself says what this one holds.
            if (first.baseName.equals(union.discriminator.getPropertyBaseName())) {
                continue;
            }

            List<CodegenProperty> properties = new ArrayList<>();
            Set<String> types = new HashSet<>();
            for (CodegenModel variant : variants) {
                for (CodegenProperty property : variant.vars) {
                    // An enum described in place is a type of its own in each of the variants.
                    if (property.baseName.equals(first.baseName) && !property.isEnum && !property.isByteArray) {
                        properties.add(property);
                        types.add(property.dataType);
                    }
                }
            }

            boolean mixed = types.size() > 1;
            if (properties.size() < variants.size()
                || mixed && !(INTEGERS_AND_STRINGS.containsAll(types) && models.containsKey(MODELS_PREFIX + INTEGER_OR_STRING))) {
                continue;
            }

            List<Map<String, Object>> readers = new ArrayList<>();
            for (int i = 0; i < variants.size(); i++) {
                Map<String, Object> reader = new HashMap<>();
                reader.put("variant", variants.get(i).classname);
                reader.put("read", readField(properties.get(i), mixed, models));
                readers.add(reader);
            }

            Map<String, Object> field = new HashMap<>();
            field.put("method", first.name);
            field.put("type", mixed ? MODELS_PREFIX + INTEGER_OR_STRING : borrowedType(first, models));
            field.put("description", first.description);
            field.put("readers", readers);
            fields.add(field);
        }

        return fields;
    }

    /** The type a method returns for the field: a number, a flag or a date itself, anything else by reference. */
    private static String borrowedType(CodegenProperty field, Map<String, CodegenModel> models) {
        String type = field.dataType;
        if (isCopied(type, models)) {
            return type;
        }
        if ("String".equals(type)) {
            return "&str";
        }

        return type.startsWith("Vec<") ? "&[" + type.substring("Vec<".length(), type.length() - 1) + "]" : "&" + type;
    }

    private static boolean isCopied(String type, Map<String, CodegenModel> models) {
        CodegenModel model = models.get(type);

        return COPIED_TYPES.contains(type) || model != null && model.isEnum && model.isInteger;
    }

    /** The expression that reads the field of {@code value} as an {@code Option}, with an explicit null as {@code None}. */
    private static String readField(CodegenProperty field, boolean mixed, Map<String, CodegenModel> models) {
        String value = "value." + field.name;
        boolean optional = !field.required;
        boolean copied = isCopied(field.dataType, models);

        if (mixed || copied) {
            String own = copied ? value : value + ".clone()";
            String option = !optional && !field.isNullable ? "Some(" + own + ")"
                : own + (optional && field.isNullable ? ".flatten()" : "");
            return mixed ? option + ".map(Into::into)" : option;
        }
        if (!optional && !field.isNullable) {
            return "Some(&" + value + ")";
        }

        boolean dereferenced = field.isModel || "String".equals(field.dataType) || field.dataType.startsWith("Vec<");
        String read = dereferenced ? ".as_deref()" : ".as_ref()";

        return value + (optional && field.isNullable ? ".as_ref()?" : "") + read;
    }

    private static void describeVariants(CodegenModel union, Map<String, CodegenModel> models) {
        List<CodegenProperty> variants = union.getComposedSchemas().getOneOf();
        boolean takesAnyString = variants.stream().anyMatch(variant -> variant.isString);
        boolean takesNumbers = variants.stream().anyMatch(variant -> variant.isInteger || variant.isLong || variant.isNumeric
            || models.containsKey(variant.dataType) && models.get(variant.dataType).isEnum && models.get(variant.dataType).isInteger);
        Map<Set<String>, String> firstWithFields = new HashMap<>();
        List<String> notes = new ArrayList<>();

        for (CodegenProperty variant : variants) {
            CodegenModel model = models.get(variant.dataType);
            List<Map<String, Object>> constants = new ArrayList<>();
            // A field of the same name with another type, or with other values, tells two variants apart as well.
            Set<String> fields = new HashSet<>();
            int required = 0;

            if (model != null && !model.isEnum) {
                for (CodegenProperty field : model.vars) {
                    fields.add(field.baseName + " " + field.required + " " + field.dataType + " " + field.allowableValues);
                    required += field.required ? 1 : 0;
                    if (field.isEnum && field.isString && enumVars(field.allowableValues).size() == 1) {
                        Map<String, Object> constant = new HashMap<>();
                        constant.put("field", field.baseName);
                        constant.put("value", enumVars(field.allowableValues).get(0).get("value"));
                        constants.add(constant);
                    }
                }
                variant.vendorExtensions.put("x-rust-fields", model.vars);

                String first = firstWithFields.putIfAbsent(fields, variant.name);
                if (first != null) {
                    notes.add("`" + variant.name + "` has the same fields as `" + first
                        + "`, so nothing in the JSON tells the two apart: it is always read as `" + first + "`.");
                }
            }

            // An open enum takes any string, and a plain string has a variant of its own here.
            if (model != null && model.isEnum && takesAnyString) {
                variant.vendorExtensions.put("x-rust-named-only", model.vendorExtensions.get("x-rust-enum"));
            } else if (model != null && model.isEnum && !model.isInteger && takesNumbers) {
                // An open enum of strings takes a number as well, and here a number has a variant of its own.
                variant.vendorExtensions.put("x-rust-text-only", true);
            }
            if (model != null) {
                variant.vendorExtensions.put("x-rust-doc-page", model.classname);
            }
            variant.vendorExtensions.put("x-rust-constants", constants);
            variant.vendorExtensions.put("x-rust-required", required);
        }

        if ("EditorToolCallParametersDto".equals(union.classname)) {
            notes.add("The `toolName` beside the parameters, in `EditorToolCallStateDto`, says which generation they are for.");
        }
        union.vendorExtensions.put("x-rust-notes", notes);
    }

    private static Map<String, Object> enumContext(String type, boolean numeric, boolean open,
        Map<String, Object> allowableValues, Map<String, Object> extensions) {
        capitalizeVariants(enumVars(allowableValues));

        // The names of the variants are the ones of Rust, and a value is read from its name on the server.
        List<?> serverNames = (List<?>) extensions.get("x-enum-varnames");
        boolean named = numeric && serverNames != null && !serverNames.isEmpty();
        if (named) {
            List<Map<String, Object>> variants = enumVars(allowableValues);
            for (int i = 0; i < variants.size() && i < serverNames.size(); i++) {
                variants.get(i).put("serverName", serverNames.get(i));
            }
        }

        // The variant for the values without a name; the document may use the name for a value of its own.
        String catchAll = "Unknown";
        for (Map<String, Object> variant : enumVars(allowableValues)) {
            if (catchAll.equals(variant.get("name"))) {
                catchAll = "UnknownValue";
                break;
            }
        }

        Map<String, Object> context = new HashMap<>();
        context.put("enumType", type);
        context.put("numeric", numeric);
        context.put("open", open);
        context.put("catchAll", catchAll);
        context.put("named", named);
        // The derives of serde read a string and nothing else.
        context.put("manual", numeric || open);

        return context;
    }

    /** Writes {@code Linked} for a value the document names {@code linked}, unless another value has that name. */
    private static void capitalizeVariants(List<Map<String, Object>> variants) {
        Set<Object> names = new HashSet<>();
        for (Map<String, Object> variant : variants) {
            names.add(variant.get("name"));
        }
        for (Map<String, Object> variant : variants) {
            String name = variant.get("name").toString();
            String capitalized = Character.toUpperCase(name.charAt(0)) + name.substring(1);
            if (names.add(capitalized)) {
                variant.put("name", capitalized);
            }
        }
    }

    /**
     * What the tables of {@code README.mustache} list: the modules of the operations by the section of the document, and
     * the headers the document shares between the operations, which are the ones of the rate limits.
     */
    @Override
    public Map<String, Object> postProcessSupportingFileData(Map<String, Object> objs) {
        Map<String, Object> result = super.postProcessSupportingFileData(objs);
        if (snippetsOnly) {
            return result;
        }

        Map<String, List<OperationsMap>> sections = new LinkedHashMap<>();
        for (OperationsMap api : ((ApiInfoMap) result.get("apiInfo")).getApis()) {
            String tag = api.getOperations().getOperation().get(0).tags.get(0).getName();
            sections.computeIfAbsent(tag.split(" / ", 2)[0], section -> new ArrayList<>()).add(api);
        }

        List<Map<String, Object>> customApis = new ArrayList<>();
        sections.forEach((section, apis) -> {
            Map<String, Object> entry = new HashMap<>();
            entry.put("folder", section);
            entry.put("apis", apis);
            customApis.add(entry);
        });
        result.put("customApis", customApis);

        List<Map<String, Object>> rateLimitHeaders = new ArrayList<>();
        if (openAPI.getComponents() != null && openAPI.getComponents().getHeaders() != null) {
            openAPI.getComponents().getHeaders().forEach((name, header) -> {
                Map<String, Object> entry = new HashMap<>();
                entry.put("name", name);
                entry.put("description", header.getDescription());
                rateLimitHeaders.add(entry);
            });
        }
        result.put("rateLimitHeaders", rateLimitHeaders);

        return result;
    }

    @SuppressWarnings("unchecked")
    private static List<Map<String, Object>> enumVars(Map<String, Object> allowableValues) {
        return (List<Map<String, Object>>) allowableValues.get("enumVars");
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
     * Builds the call snippets of the endpoint pages, in the snippet mode only (see CallSnippets): the arguments of the call,
     * the body and the optional parameters it is given, and what the snippet imports.
     * <p>
     * A model is written as a struct with the names of its fields: the required ones, with the values the document states for
     * them, and, where the value is built from an example that is an object, every field that example names too. The other
     * fields come from {@code Default}. An optional parameter of a call is left out, but for a file and the body. What a value
     * looks like follows from its Rust type, as the templates write it.
     */
    private static final class Snippets {

        static final String IMPORTS = "x-snippet-imports";
        static final String BEARER = "x-snippet-bearer";
        static final String COOKIE = "x-snippet-cookie";
        static final String BODY = "x-snippet-body";
        static final String PARAMS = "x-snippet-params";
        static final String CALL = "x-snippet-call";

        private static final int MAX_DEPTH = 4;

        private static final String DEFAULT = "Default::default()";
        private static final String API_DATE_TIME = "ApiDateTime";
        private static final String NIL_UUID = "00000000-0000-0000-0000-000000000000";
        private static final String ANY_DATE = "2026-01-01T00:00:00Z";
        private static final String HASH_MAP = "std::collections::HashMap<";
        private static final String HASH_SET = "std::collections::HashSet<";

        private static final Pattern UUID_TEXT =
            Pattern.compile("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

        private final OpenAPI openAPI;
        private final Map<String, CodegenModel> models;

        /** The name of the crate as Rust code writes it. */
        private final String crate;

        /** The type {@code date-time} has in the SDK. */
        private final String dateTime;

        /** The module of a model, which its enums described in place are in. */
        private final UnaryOperator<String> moduleOf;

        /** The values of the enums described in place, by their type. */
        private final Map<String, Map<String, Object>> enumsInPlace = new HashMap<>();

        /** Values the document states no example for, as "operationId: name", for the run's log. */
        private final List<String> placeholders = new ArrayList<>();

        /** What the snippet being built imports: the names under the models module, and the full paths of the rest. */
        private Set<String> usedModels;
        private Set<String> usedPaths;

        /** The name of the file the snippet being built uploads (see CallSnippets.fileName). */
        private String fileName;

        Snippets(OpenAPI openAPI, List<ModelMap> allModels, String crate, String dateTime, UnaryOperator<String> moduleOf) {
            this.openAPI = openAPI;
            this.models = CallSnippets.models(allModels);
            this.crate = crate;
            this.dateTime = dateTime;
            this.moduleOf = moduleOf;
        }

        List<String> placeholders() {
            return placeholders;
        }

        void attach(CodegenOperation operation, String apiModule) {
            fileName = CallSnippets.fileName(operation);
            usedModels = new HashSet<>();
            usedPaths = new HashSet<>();

            List<String> arguments = new ArrayList<>();
            arguments.add("&config");
            List<Code> params = new ArrayList<>();

            for (CodegenParameter parameter : operation.allParams) {
                String where = operation.operationIdOriginal + ": " + parameter.baseName;

                if (parameter.isBodyParam) {
                    operation.vendorExtensions.put(BODY, body(operation, parameter, where).statement("body"));
                    arguments.add(parameter.required && !parameter.isNullable ? "body" : "Some(body)");
                } else if (parameter.vendorExtensions.containsKey("x-rust-optional")) {
                    if (parameter.isFile) {
                        params.add(some(value(operation, parameter, "String", where)).labelled(parameter.paramName));
                    }
                } else {
                    Code value = value(operation, parameter, "&str", where);
                    arguments.add((parameter.isNullable ? some(value) : value).flat());
                }
            }

            Object paramsType = operation.vendorExtensions.get("x-rust-params");
            Set<String> functions = new HashSet<>(Collections.singleton(operation.operationId));
            if (paramsType != null) {
                arguments.add(params.isEmpty() ? DEFAULT : "params");
                if (!params.isEmpty()) {
                    functions.add(paramsType.toString());
                    // With the default even where every field is set: the struct may get new ones (see README.mustache).
                    operation.vendorExtensions.put(PARAMS,
                        Code.struct(paramsType.toString(), params, true).statement("params"));
                }
            }

            CallSnippets.Credential credential = CallSnippets.credential(operation);
            if (credential.isBearer()) {
                operation.vendorExtensions.put(BEARER, true);
            } else if (credential.isCookie()) {
                Map<String, Object> cookie = new HashMap<>();
                cookie.put("field", cookieField(credential.cookie));
                cookie.put("value", quote(credential.cookieValue()));
                operation.vendorExtensions.put(COOKIE, cookie);
            }

            String result = operation.isResponseFile ? "let mut response = "
                : operation.returnType != null ? "let result = " : "";
            operation.vendorExtensions.put(CALL, call(result, operation.operationId, arguments));

            if (operation.isResponseFile) {
                usedPaths.add("std::io::Write");
            }
            operation.vendorExtensions.put(IMPORTS, imports(apiModule, functions));
        }

        /** The statement of the call, broken into lines the way rustfmt does it. */
        private static String call(String result, String function, List<String> arguments) {
            String await = ".await?;";
            String joined = String.join(", ", arguments);
            String line = function + "(" + joined + ")";
            String next = "\n" + Code.INDENT + Code.INDENT;

            if (joined.length() <= Code.CALL_WIDTH) {
                if (Code.INDENT.length() + result.length() + line.length() + await.length() < Code.LINE_WIDTH) {
                    return result + line + await;
                }
                if (result.isEmpty()) {
                    return line + next + await;
                }

                boolean fits = 2 * Code.INDENT.length() + line.length() + await.length() < Code.LINE_WIDTH;

                return result.trim() + next + line + (fits ? "" : next + Code.INDENT) + await;
            }

            return result + function + "(" + next + String.join("," + next, arguments) + ",\n" + Code.INDENT + ")\n"
                + Code.INDENT + await;
        }

        /** The paths of the {@code use} lines, in the order rustfmt puts them: modules before types. */
        private List<String> imports(String apiModule, Set<String> functions) {
            Map<String, Set<String>> names = new HashMap<>();
            names.put(crate + "::apis::configuration", Collections.singleton("Configuration"));
            names.put(crate + "::apis::" + apiModule, functions);
            if (!usedModels.isEmpty()) {
                names.put(crate + "::models", usedModels);
            }

            List<String> paths = new ArrayList<>(usedPaths);
            for (Map.Entry<String, Set<String>> module : names.entrySet()) {
                List<String> sorted = new ArrayList<>(module.getValue());
                sorted.sort(Comparator.comparing(Snippets::importOrder));
                paths.add(module.getKey() + "::" + (sorted.size() == 1 ? sorted.get(0) : braces(module.getKey(), sorted)));
            }
            paths.sort(Comparator.comparing(Snippets::importOrder));

            return paths;
        }

        private static String importOrder(String path) {
            return path.replaceAll("(^|::)([A-Z{])", "$1~$2");
        }

        private static String braces(String module, List<String> names) {
            String line = "{" + String.join(", ", names) + "}";
            if ("use ".length() + module.length() + "::".length() + line.length() + ";".length() < Code.LINE_WIDTH - 1) {
                return line;
            }

            StringBuilder lines = new StringBuilder("{");
            int column = Code.LINE_WIDTH;
            for (String name : names) {
                if (column + " ".length() + name.length() + ",".length() > Code.LINE_WIDTH) {
                    lines.append("\n").append(Code.INDENT);
                    column = Code.INDENT.length();
                } else {
                    lines.append(" ");
                    column++;
                }
                lines.append(name).append(",");
                column += name.length() + ",".length();
            }

            return lines.append("\n}").toString();
        }

        /**
         * The body. A model gets its required fields only, whatever the document states for the body as a whole, so that it is
         * the body the cURL tab sends; any other body takes the example the document states for it.
         */
        private Code body(CodegenOperation operation, CodegenParameter parameter, String where) {
            Object example = CallSnippets.plain(SpecExamples.requestBody(openAPI, operation));
            String type = parameterType(parameter, "&str");
            CodegenModel model = model(type);

            // The SDK takes a body that is an enum schema as a string.
            CodegenModel enumBody = "&str".equals(type) || "String".equals(type)
                ? CallSnippets.enumBody(openAPI, operation, models) : null;
            if (enumBody != null) {
                example = memberValue(member(enumBody.allowableValues, example, where));
            }

            return model == null || model.isEnum || isUnion(model)
                ? value(type, example, "body", where, 0, parameter.minItems)
                : struct(model, null, where, 0);
        }

        private Code value(CodegenOperation operation, CodegenParameter parameter, String stringType, String where) {
            if (parameter.isFile) {
                return parameter.isArray ? Code.list("vec![", Collections.singletonList(file())) : file();
            }

            Object example = CallSnippets.plain(parameter.isFormParam
                ? SpecExamples.formField(openAPI, operation, parameter.baseName)
                : SpecExamples.parameter(openAPI, operation, parameter.baseName, SpecExamples.location(parameter)));

            // An enum described in place in a parameter is a string in the SDK.
            if (parameter.isEnum && !parameter.isArray && parameter.isString) {
                example = memberValue(member(parameter.allowableValues, example, where));
            }
            if (parameter.isUuid && !parameter.isArray) {
                example = uuid(example, where);
            }

            return value(parameterType(parameter, stringType), example, parameter.baseName, where, 0, parameter.minItems);
        }

        /** The type of the parameter in the function; a text is borrowed there, and owned in the {@code Params} struct. */
        private static String parameterType(CodegenParameter parameter, String stringType) {
            if (parameter.isString || parameter.isUuid) {
                return parameter.isArray ? "Vec<" + stringType + ">" : stringType;
            }

            return parameter.isPrimitiveType || parameter.isContainer || parameter.dataType.startsWith(MODELS_PREFIX)
                ? parameter.dataType : MODELS_PREFIX + parameter.dataType;
        }

        /** The type of the field, without the {@code Option} around it. */
        private String fieldType(CodegenProperty field, CodegenModel owner) {
            if (field.isEnum) {
                String type = moduleOf.apply(owner.name) + "::" + field.enumName;
                enumsInPlace.put(type, field.allowableValues);

                return !field.isArray ? type : (field.getUniqueItems() ? HASH_SET : "Vec<") + type + ">";
            }
            if (field.isByteArray) {
                return "Vec<u8>";
            }

            return field.isModel ? "Box<" + field.dataType + ">" : field.dataType;
        }

        private Code file() {
            usedPaths.add(crate + "::apis::" + FILE_UPLOAD);

            return Code.text(FILE_UPLOAD + "::from_path(" + quote(fileName) + ")");
        }

        private static Code some(Code value) {
            return Code.call("Some", value);
        }

        /** The model a type names, not counting the two the SDK writes as plain values; null when it names none. */
        private CodegenModel model(String type) {
            String name = type.startsWith(MODELS_PREFIX) ? type.substring(MODELS_PREFIX.length()) : null;

            return name == null || PLAIN_VALUES.contains(name) ? null : models.get(name);
        }

        /** Whether the SDK writes the model as an enum of its variants. */
        private static boolean isUnion(CodegenModel model) {
            return model.discriminator != null
                || model.getComposedSchemas() != null && model.getComposedSchemas().getOneOf() != null;
        }

        private static String entryType(String container, String type) {
            return type.substring(container.length(), type.length() - 1).trim();
        }

        /** The value of the type, built from the example; where the document states none, a stand-in, which the log notes. */
        private Code value(String type, Object example, String name, String where, int depth, Integer minItems) {
            if (type.startsWith("Option<")) {
                return some(value(entryType("Option<", type), example, name, where, depth, minItems));
            }
            if (type.startsWith("Box<")) {
                return Code.call("Box::new", value(entryType("Box<", type), example, name, where, depth, minItems));
            }
            if (type.startsWith("Vec<") && !"Vec<u8>".equals(type)) {
                return Code.list("vec![", entries(entryType("Vec<", type), example, name, where, depth, minItems));
            }
            if (type.startsWith(HASH_SET)) {
                usedPaths.add("std::collections::HashSet");
                return Code.call("HashSet::from",
                    Code.list("[", entries(entryType(HASH_SET, type), example, name, where, depth, minItems)));
            }
            if (type.startsWith(HASH_MAP)) {
                return map(entryType(HASH_MAP + "String,", type), example, name, where, depth, minItems);
            }
            if (ANY_TYPE.equals(type)) {
                return json(example, where);
            }
            if (enumsInPlace.containsKey(type)) {
                usedModels.add(type.substring(0, type.indexOf("::")));
                return Code.text(type + "::" + member(enumsInPlace.get(type), example, where).get("name"));
            }

            if ((MODELS_PREFIX + API_DATE_TIME).equals(type)) {
                usedModels.add(API_DATE_TIME);
                String text = dateTime(example == null ? null : SpecExamples.text(example), where);
                return Code.call(API_DATE_TIME + "::from", Code.text(quote(text) + ".parse::<" + dateTime + ">()?"));
            }

            CodegenModel model = model(type);
            if (model == null) {
                return Code.text(scalar(type, example, name, where));
            }

            usedModels.add(model.classname);
            if (model.isEnum) {
                return Code.text(model.classname + "::" + member(model.allowableValues, example, where).get("name"));
            }

            return isUnion(model) ? union(model, example, name, where, depth) : struct(model, example, where, depth);
        }

        /** The entries of a list. One the document requires entries in gets one, standing in for them. */
        private List<Code> entries(String type, Object example, String name, String where, int depth, Integer minItems) {
            List<Code> entries = new ArrayList<>();
            if (example instanceof List) {
                for (Object entry : (List<?>) example) {
                    entries.add(entry(type, CallSnippets.plain(entry), name, where, depth));
                }
            }
            if (entries.isEmpty()) {
                if (minItems != null && minItems > 0) {
                    entries.add(value(type, null, name, where, depth + 1, null));
                } else {
                    placeholders.add(where);
                }
            }

            return entries;
        }

        private Code entry(String type, Object example, String name, String where, int depth) {
            return example == null && takesNull(type)
                ? nothing(type) : value(type, example, name, where, depth + 1, null);
        }

        private static boolean takesNull(String type) {
            return type.startsWith("Option<") || ANY_TYPE.equals(type);
        }

        /** The null the example states, as a value of a type that has one. */
        private Code nothing(String type) {
            if (!ANY_TYPE.equals(type)) {
                return Code.text("None");
            }
            usedPaths.add("serde_json::json");

            return Code.text("json!(null)");
        }

        private Code map(String type, Object example, String name, String where, int depth, Integer minProperties) {
            usedPaths.add("std::collections::HashMap");

            List<Code> entries = new ArrayList<>();
            if (example instanceof Map) {
                for (Map.Entry<?, ?> entry : ((Map<?, ?>) example).entrySet()) {
                    Code key = Code.text(quote(String.valueOf(entry.getKey())) + ".into()");
                    entries.add(Code.list("(",
                        Arrays.asList(key, entry(type, CallSnippets.plain(entry.getValue()), name, where, depth))));
                }
            }
            if (entries.isEmpty() && minProperties != null && minProperties > 0) {
                int logged = placeholders.size();
                entries.add(Code.list("(",
                    Arrays.asList(Code.text("\"YOUR_KEY\".into()"), value(type, null, name, where, depth + 1, null))));
                if (placeholders.size() == logged) {
                    placeholders.add(where);
                }
            }

            return entries.isEmpty() ? Code.text("HashMap::new()") : Code.call("HashMap::from", Code.list("[", entries));
        }

        /** The model as a struct with the names of its fields. One that can hold itself is not built past the depth. */
        private Code struct(CodegenModel model, Object example, String where, int depth) {
            usedModels.add(model.classname);

            Map<?, ?> named = example instanceof Map ? (Map<?, ?>) example : Collections.emptyMap();
            List<Code> fields = new ArrayList<>();
            for (CodegenProperty field : model.vars) {
                boolean stated = named.containsKey(field.baseName);
                if (!field.required && !stated) {
                    continue;
                }
                if (depth >= MAX_DEPTH) {
                    placeholders.add(where);
                    return Code.text(model.classname + "::default()");
                }

                Object given = CallSnippets.plain(stated
                    ? named.get(field.baseName)
                    : SpecExamples.inheritedProperty(openAPI, model.name, field.baseName));
                String path = where + "." + field.baseName;
                String type = fieldType(field, model);
                Code value;
                if (stated && given == null && (field.isNullable || takesNull(type))) {
                    value = nothing(field.isNullable ? "Option<" + type + ">" : type);
                } else {
                    Integer least = type.startsWith(HASH_MAP) ? field.getMinProperties() : field.minItems;
                    value = value(type, given, field.baseName, path, depth + 1, least);
                    value = field.isNullable ? some(value) : value;
                }
                fields.add((field.required ? value : some(value)).labelled(field.name));
            }

            return fields.isEmpty()
                ? Code.text(model.classname + "::default()")
                : Code.struct(model.classname, fields, fields.size() < model.vars.size());
        }

        /** A oneOf or an anyOf: the variant the example fits (see CallSnippets.variant), with its value. */
        private Code union(CodegenModel model, Object example, String name, String where, int depth) {
            Map<String, String> types = new LinkedHashMap<>();
            Map<String, String> kinds = new HashMap<>();
            if (model.discriminator != null) {
                Object kind = example instanceof Map
                    ? ((Map<?, ?>) example).get(model.discriminator.getPropertyBaseName()) : null;
                for (CodegenDiscriminator.MappedModel mapped : model.discriminator.getMappedModels()) {
                    if (kind == null || kind.equals(mapped.getMappingName())) {
                        types.put(mapped.getModelName(), "Box<" + MODELS_PREFIX + mapped.getModelName() + ">");
                        kinds.put(mapped.getModelName(), mapped.getMappingName());
                    }
                }
            } else {
                for (CodegenProperty variant : model.getComposedSchemas().getOneOf()) {
                    types.put(variant.name, variant.isModel ? "Box<" + variant.dataType + ">" : variant.dataType);
                }
            }

            // A variant that is a model can lead back here, so at the depth only one that is not ends the chain.
            boolean stopped = depth + 1 >= MAX_DEPTH;
            if (stopped) {
                types.values().removeIf(type -> type.startsWith("Box<"));
            }
            if (types.isEmpty()) {
                placeholders.add(where);
                return Code.text(model.classname + "::default()");
            }

            CallSnippets.Choice<String> choice = CallSnippets.variant(openAPI, model, new ArrayList<>(types.keySet()), example,
                (variant, stated) -> fits(types.get(variant), stated));
            Object chosen = choice.example;
            if (model.discriminator != null) {
                // The field that names the variant holds its name, whether or not the example says so.
                Map<Object, Object> fields = new LinkedHashMap<>(chosen instanceof Map ? (Map<?, ?>) chosen : Collections.emptyMap());
                fields.put(model.discriminator.getPropertyBaseName(), kinds.get(choice.variant));
                chosen = fields;
            }

            return Code.call(model.classname + "::" + choice.variant,
                value(types.get(choice.variant), chosen, name, where, depth + 1, null));
        }

        /** Whether the example is a value of the type. An enum takes only one that names a member of it. */
        private boolean fits(String type, Object example) {
            if (example == null) {
                return false;
            }

            String plain = type.startsWith("Box<") ? entryType("Box<", type) : type;
            if (plain.startsWith("Vec<") || plain.startsWith(HASH_SET)) {
                return example instanceof List;
            }
            if (plain.startsWith(HASH_MAP)) {
                return example instanceof Map;
            }

            CodegenModel model = model(plain);
            if (model != null) {
                return model.isEnum ? findMember(model.allowableValues, example) != null
                    : isUnion(model) || example instanceof Map;
            }

            switch (plain) {
                case ANY_TYPE:
                    return true;
                case "i32":
                case "i64":
                    return example instanceof Integer || example instanceof Long;
                case "f32":
                case "f64":
                    return example instanceof Number;
                case "bool":
                    return example instanceof Boolean;
                case MODELS_PREFIX + INTEGER_OR_STRING:
                    return example instanceof Integer || example instanceof Long || example instanceof String;
                default:
                    return example instanceof String;
            }
        }

        /** The member of an enum the example names, or else the first one, which the log notes. */
        private Map<?, ?> member(Map<String, Object> allowableValues, Object example, String where) {
            Map<?, ?> member = findMember(allowableValues, example);
            if (member == null) {
                placeholders.add(where);
                return enumVars(allowableValues).get(0);
            }

            return member;
        }

        /** The member the example names by its value, or by its name in the document or in Rust, which differ in case. */
        private static Map<?, ?> findMember(Map<String, Object> allowableValues, Object example) {
            Map<?, ?> member = CallSnippets.member(allowableValues, example);
            if (member != null || example == null) {
                return member;
            }

            String text = SpecExamples.text(example).replace("_", "");
            for (Map<String, Object> candidate : enumVars(allowableValues)) {
                if (text.equalsIgnoreCase(String.valueOf(candidate.get("name")).replace("_", ""))) {
                    return candidate;
                }
            }

            return null;
        }

        /** A string literal: a raw one for a text with quotes or backslashes, such as JSON, which would need escapes. */
        private static String quote(String text) {
            boolean raw = (text.contains("\"") || text.contains("\\")) && !text.contains("\"#")
                && text.chars().noneMatch(Character::isISOControl);

            return raw ? "r#\"" + text + "\"#" : CallSnippets.quote(text);
        }

        private static String memberValue(Map<?, ?> member) {
            return CallSnippets.unquote(String.valueOf(member.get("value")));
        }

        private String scalar(String type, Object example, String name, String where) {
            String text = example == null ? null : SpecExamples.text(example);

            if (type.equals(dateTime)) {
                return quote(dateTime(text, where)) + ".parse()?";
            }

            switch (type) {
                case "uuid::Uuid":
                    return quote(uuid(example, where)) + ".parse()?";
                case "chrono::NaiveDate":
                    return quote(dateTime(text, where).substring(0, 10)) + ".parse()?";
                default:
                    break;
            }

            if (text == null) {
                placeholders.add(where);
            }

            switch (type) {
                case "bool":
                    return text == null ? "false" : text.toLowerCase(Locale.ROOT);
                case "i32":
                case "i64":
                    return text == null ? "0" : text;
                case "f32":
                case "f64":
                    return text == null ? "0.0" : text.matches("-?\\d+") ? text + ".0" : text;
                case MODELS_PREFIX + INTEGER_OR_STRING:
                    if (example == null || example instanceof String) {
                        return quote(text == null ? CallSnippets.placeholderName(name) : text) + ".into()";
                    }
                    // A number without a suffix is an i32, unless its place says otherwise, and here it does not.
                    return text + (example instanceof Integer ? "" : "i64") + ".into()";
                case "&str":
                    return quote(text == null ? CallSnippets.placeholderName(name) : text);
                case "String":
                    return quote(text == null ? CallSnippets.placeholderName(name) : text) + ".into()";
                default:
                    // No literal is written for the type, such as bytes, so an example is not used either.
                    if (text != null) {
                        placeholders.add(where);
                    }
                    return DEFAULT;
            }
        }

        /** The example as RFC 3339 has it, which is what {@code parse} of chrono reads. */
        private String dateTime(String text, String where) {
            if (text != null) {
                for (String candidate : Arrays.asList(text, text + "Z", text + "T00:00:00Z")) {
                    try {
                        OffsetDateTime.parse(candidate);
                        return candidate;
                    } catch (DateTimeParseException notADate) {
                        // The next one, and then the stand-in.
                    }
                }
            }
            placeholders.add(where);

            return ANY_DATE;
        }

        /** An example such as "1" is no UUID, and counts as none. */
        private String uuid(Object example, String where) {
            String text = example == null ? "" : SpecExamples.text(example);
            if (UUID_TEXT.matcher(text).matches()) {
                return text;
            }
            placeholders.add(where);

            return NIL_UUID;
        }

        private Code json(Object example, String where) {
            usedPaths.add("serde_json::json");
            if (example == null) {
                placeholders.add(where);
                return Code.text("json!({})");
            }

            return Code.text("json!(" + literal(example) + ")");
        }

        private static String literal(Object example) {
            if (example == null) {
                return "null";
            }
            if (example instanceof String) {
                return CallSnippets.quote((String) example);
            }

            List<String> entries = new ArrayList<>();
            if (example instanceof List) {
                ((List<?>) example).forEach(entry -> entries.add(literal(CallSnippets.plain(entry))));
                return "[" + String.join(", ", entries) + "]";
            }
            if (example instanceof Map) {
                ((Map<?, ?>) example).forEach((key, entry) -> entries.add(
                    quote(String.valueOf(key)) + ": " + literal(CallSnippets.plain(entry))));
                return "{" + String.join(", ", entries) + "}";
            }

            return SpecExamples.text(example);
        }

        /** An expression, and how rustfmt breaks it into lines with its default settings. */
        private static final class Code {

            static final int LINE_WIDTH = 100;

            /** The widths of what is between the brackets that rustfmt still leaves on one line. */
            static final int CALL_WIDTH = 60;
            private static final int STRUCT_WIDTH = 18;

            static final String INDENT = "    ";

            private final String label;
            private final String open;
            private final String close;
            private final int width;

            /** What is between the brackets; null for a text without any. */
            private final List<Code> entries;

            private Code(String label, String open, String close, int width, List<Code> entries) {
                this.label = label;
                this.open = open;
                this.close = close;
                this.width = width;
                this.entries = entries;
            }

            static Code text(String text) {
                return new Code("", text, "", 0, null);
            }

            static Code call(String function, Code argument) {
                return new Code("", function + "(", ")", CALL_WIDTH, Collections.singletonList(argument));
            }

            /** A list, an array or a tuple, by the bracket it opens with. */
            static Code list(String open, List<Code> entries) {
                return new Code("", open, open.endsWith("(") ? ")" : "]", CALL_WIDTH, entries);
            }

            static Code struct(String type, List<Code> fields, boolean partial) {
                List<Code> entries = new ArrayList<>(fields);
                if (partial) {
                    entries.add(text(".." + DEFAULT));
                }

                return new Code("", type + " { ", " }", STRUCT_WIDTH, entries);
            }

            Code labelled(String name) {
                return new Code(name + ": ", open, close, width, entries);
            }

            private boolean isStruct() {
                return width == STRUCT_WIDTH;
            }

            /** The expression on one line. */
            String flat() {
                return entries == null ? label + open : label + open + inside() + close;
            }

            private String inside() {
                List<String> texts = new ArrayList<>();
                entries.forEach(entry -> texts.add(entry.flat()));

                return String.join(", ", texts);
            }

            private boolean staysOnOneLine() {
                // The width does not count for a text that is the only argument.
                return entries == null
                    || (inside().length() <= width || !isStruct() && entries.size() == 1 && entries.get(0).entries == null)
                        && entries.stream().allMatch(Code::staysOnOneLine);
            }

            /** The statement that names the expression, inside of a function. */
            String statement(String variable) {
                String start = "let " + variable + " = ";

                return start + lines(INDENT, INDENT.length() + start.length()) + ";";
            }

            /** A text that does not fit the line: its conversion goes to the next one, when the literal itself fits. */
            private String brokenText(String indent, int column) {
                int conversion = open.endsWith(".into()") ? open.lastIndexOf(".into()") : -1;

                return conversion < 0 || column + label.length() + conversion > LINE_WIDTH ? flat()
                    : label + open.substring(0, conversion) + "\n" + indent + INDENT + open.substring(conversion);
            }

            /** The expression from the column on, in a statement or a list with this indent. */
            private String lines(String indent, int column) {
                String flat = flat();
                if (entries == null && column + flat.length() >= LINE_WIDTH) {
                    return brokenText(indent, column);
                }
                if (entries == null || staysOnOneLine() && column + flat.length() < LINE_WIDTH) {
                    return flat;
                }

                // The only argument keeps the brackets around it on its own first and last line.
                if (!isStruct() && entries.size() == 1 && entries.get(0).entries != null) {
                    String start = label + open;
                    return start + entries.get(0).lines(indent, column + start.length()) + close;
                }

                String inner = indent + INDENT;
                StringBuilder lines = new StringBuilder(label + open.trim());
                for (Code entry : entries) {
                    lines.append("\n").append(inner).append(entry.lines(inner, inner.length()));
                    if (!entry.open.startsWith("..")) {
                        lines.append(",");
                    }
                }

                return lines.append("\n").append(indent).append(close.trim()).toString();
            }
        }
    }
}
