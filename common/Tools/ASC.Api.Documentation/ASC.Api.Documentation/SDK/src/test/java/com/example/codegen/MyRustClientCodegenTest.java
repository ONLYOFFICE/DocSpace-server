package com.example.codegen;

import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Comparator;
import java.util.Map;
import java.util.TreeMap;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import java.util.stream.Collectors;
import java.util.stream.IntStream;
import java.util.stream.Stream;

import io.swagger.parser.OpenAPIParser;
import junit.framework.TestCase;
import org.openapitools.codegen.ClientOptInput;
import org.openapitools.codegen.DefaultGenerator;
import org.openapitools.codegen.config.CodegenConfigurator;

/** The Rust the generator writes for a reference that has a description beside it, which OpenAPI 3.1 allows. */
public class MyRustClientCodegenTest extends TestCase {

    private static final String DESCRIBED_ENUM =
            "{\"$ref\": \"#/components/schemas/Conflict\", \"description\": \"What to do.\"}";
    private static final String DESCRIBED_MODEL =
            "{\"$ref\": \"#/components/schemas/User\", \"description\": \"Who.\"}";

    private static final String DOCUMENT = ""
            + "{\"openapi\": \"3.1.1\", \"info\": {\"title\": \"test\", \"version\": \"1\"}, \"paths\": {\n"
            + "  \"/check/{kind}\": {\"get\": {\"operationId\": \"check\", \"tags\": [\"AI / BYOK\"], \"parameters\": [\n"
            + "    {\"name\": \"kind\", \"in\": \"path\", \"required\": true, \"schema\": " + DESCRIBED_ENUM + "},\n"
            + "    {\"name\": \"described\", \"in\": \"query\", \"schema\": " + DESCRIBED_ENUM + "},\n"
            + "    {\"name\": \"plain\", \"in\": \"query\", \"schema\": {\"$ref\": \"#/components/schemas/Conflict\"}},\n"
            + "    {\"name\": \"filter\", \"in\": \"query\", \"style\": \"deepObject\", \"schema\": " + DESCRIBED_MODEL + "},\n"
            + "    {\"name\": \"list\", \"in\": \"query\", \"schema\": {\"type\": \"array\", \"items\": " + DESCRIBED_ENUM + "}},\n"
            + "    {\"name\": \"X-Mode\", \"in\": \"header\", \"schema\": " + DESCRIBED_ENUM + "}],\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\"}}}},\n"
            + "  \"/body\": {\"post\": {\"operationId\": \"sendBody\", \"tags\": [\"Backup\"],\n"
            + "    \"requestBody\": {\"content\": {\"application/json\": {\"schema\": " + DESCRIBED_MODEL + "}}},\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\", \"content\": {\"application/json\": {\"schema\":\n"
            + "      {\"$ref\": \"#/components/schemas/Entry\"}}}}}}},\n"
            + "  \"/form\": {\"post\": {\"operationId\": \"sendForm\", \"tags\": [\"Backup\"],\n"
            + "    \"requestBody\": {\"content\": {\"multipart/form-data\": {\"schema\": {\"type\": \"object\", \"properties\": {\n"
            + "      \"mode\": " + DESCRIBED_ENUM + ", \"plainMode\": {\"$ref\": \"#/components/schemas/Conflict\"}}}}}},\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\"}}}}},\n"
            + "  \"components\": {\"schemas\": {\n"
            + "    \"Conflict\": {\"type\": \"string\", \"enum\": [\"Skip\", \"Overwrite\"]},\n"
            + "    \"User\": {\"type\": \"object\", \"properties\": {\"name\": {\"type\": \"string\"}}},\n"
            + "    \"Group\": {\"type\": \"object\", \"properties\": {\"title\": {\"type\": \"string\"}}},\n"
            + "    \"Entry\": {\"oneOf\": [" + DESCRIBED_MODEL + ", {\"$ref\": \"#/components/schemas/Group\"}]}}}}\n";

    private static final String TYPES_DOCUMENT = ""
            + "{\"openapi\": \"3.1.1\", \"info\": {\"title\": \"test\", \"version\": \"1\"}, \"paths\": {\n"
            + "  \"/size/{kind}\": {\"get\": {\"operationId\": \"size\", \"tags\": [\"Types\"], \"parameters\": [\n"
            + "    {\"name\": \"kind\", \"in\": \"path\", \"required\": true, \"schema\": {\"$ref\": \"#/components/schemas/Kind\"}},\n"
            + "    {\"name\": \"bytes\", \"in\": \"query\", \"schema\": {\"type\": \"integer\"}},\n"
            + "    {\"name\": \"count\", \"in\": \"query\", \"schema\": {\"type\": \"integer\", \"format\": \"int32\"}},\n"
            + "    {\"name\": \"metadata\", \"in\": \"query\", \"style\": \"deepObject\", \"schema\": {\"type\": \"object\",\n"
            + "      \"additionalProperties\": {\"type\": [\"null\", \"string\"]}}}],\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\", \"content\": {\"application/json\": {\"schema\": {\"type\": \"integer\"}}}}}}}},\n"
            + "  \"components\": {\"schemas\": {\n"
            + "    \"Flags\": {\"type\": \"integer\", \"format\": \"int32\", \"enum\": [0, 2], \"x-enum-varnames\": [\"None\", \"IsNew\"]},\n"
            + "    \"Kind\": {\"type\": \"string\", \"enum\": [\"File\", \"Folder\"]},\n"
            + "    \"FileType\": {\"type\": \"integer\", \"enum\": [0, 1], \"x-enum-varnames\": [\"Unknown\", \"Archive\"]},\n"
            + "    \"Holder\": {\"type\": \"object\", \"required\": [\"name\", \"title\"], \"properties\": {\n"
            + "      \"name\": {\"type\": [\"null\", \"string\"]}, \"title\": {\"type\": \"string\"},\n"
            + "      \"mode\": {\"type\": \"string\", \"enum\": [\"Append\", \"Replace\"]},\n"
            + "      \"marker\": {\"type\": \"string\", \"enum\": [\"error\"]},\n"
            + "      \"rights\": {\"type\": \"array\", \"items\": {\"type\": \"integer\", \"enum\": [0, 1], \"x-enum-varnames\": [\"None\", \"Read\"]}},\n"
            + "      \"bytes\": {\"type\": \"integer\"}, \"count\": {\"type\": \"integer\", \"format\": \"int32\"},\n"
            + "      \"editing\": {\"type\": \"object\", \"additionalProperties\": {\"type\": [\"null\", \"string\"]}},\n"
            + "      \"names\": {\"type\": \"array\", \"items\": {\"type\": [\"null\", \"string\"]}},\n"
            + "      \"strict\": {\"type\": \"object\", \"additionalProperties\": {\"type\": \"string\"}}}}}}}\n";

    private static final String DATES_DOCUMENT = ""
            + "{\"openapi\": \"3.1.1\", \"info\": {\"title\": \"test\", \"version\": \"1\"}, \"paths\": {\n"
            + "  \"/log\": {\"get\": {\"operationId\": \"log\", \"tags\": [\"Dates\"], \"parameters\": [\n"
            + "    {\"name\": \"from\", \"in\": \"query\", \"schema\": {\"type\": \"string\", \"format\": \"date-time\"}},\n"
            + "    {\"name\": \"since\", \"in\": \"query\", \"required\": true, \"schema\": {\"type\": \"string\", \"format\": \"date-time\"}},\n"
            + "    {\"name\": \"count\", \"in\": \"query\", \"schema\": {\"type\": \"integer\", \"format\": \"int32\"}}],\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\"}}}}},\n"
            + "  \"components\": {\"schemas\": {\n"
            + "    \"ApiDateTime\": {\"type\": \"object\", \"properties\": {\"utcTime\": {\"type\": \"string\", \"format\": \"date-time\"}, \"timeZoneOffset\": {\"type\": \"string\"}}},\n"
            + "    \"Dates\": {\"type\": \"object\", \"required\": [\"must\", \"mustOrNull\"], \"properties\": {\n"
            + "      \"must\": {\"type\": \"string\", \"format\": \"date-time\"}, \"mustOrNull\": {\"type\": [\"null\", \"string\"], \"format\": \"date-time\"},\n"
            + "      \"may\": {\"type\": \"string\", \"format\": \"date-time\"}, \"mayOrNull\": {\"type\": [\"null\", \"string\"], \"format\": \"date-time\"},\n"
            + "      \"map\": {\"type\": \"object\", \"additionalProperties\": {\"type\": \"string\", \"format\": \"date-time\"}},\n"
            + "      \"list\": {\"type\": \"array\", \"items\": {\"type\": \"string\", \"format\": \"date-time\"}}, \"title\": {\"type\": \"string\"}}},\n"
            + "    \"Entry\": {\"type\": \"object\", \"properties\": {\"title\": {\"type\": \"string\"}, \"kind\": {\"type\": \"string\"}},\n"
            + "      \"discriminator\": {\"propertyName\": \"kind\", \"mapping\": {\n"
            + "        \"file\": \"#/components/schemas/FileEntry\", \"folder\": \"#/components/schemas/FolderEntry\"}}},\n"
            + "    \"FileEntry\": {\"allOf\": [{\"$ref\": \"#/components/schemas/Entry\"}, {\"type\": \"object\", \"properties\": {\"id\": {\"type\": \"string\"}}}]},\n"
            + "    \"FolderEntry\": {\"allOf\": [{\"$ref\": \"#/components/schemas/Entry\"}, {\"type\": \"object\", \"properties\": {\"size\": {\"type\": \"string\"}}}]}}}}\n";

    private static final String SNIPPETS_DOCUMENT = ""
            + "{\"openapi\": \"3.1.1\", \"info\": {\"title\": \"test\", \"version\": \"1\"},\n"
            + " \"servers\": [{\"url\": \"https://example.com\"}],\n"
            + " \"paths\": {\n"
            + "  \"/dates/{day}\": {\"post\": {\"operationId\": \"sendDates\", \"tags\": [\"Probe / Values\"], \"parameters\": [\n"
            + "    {\"name\": \"day\", \"in\": \"path\", \"required\": true, \"schema\": {\"type\": \"string\", \"format\": \"date\", \"example\": \"2026-03-04\"}},\n"
            + "    {\"name\": \"since\", \"in\": \"query\", \"required\": true, \"schema\": {\"type\": \"string\", \"format\": \"date-time\", \"example\": \"2026-03-04T05:06:07\"}},\n"
            + "    {\"name\": \"mode\", \"in\": \"query\", \"required\": true, \"schema\": {\"type\": \"string\", \"enum\": [\"fast\", \"slow\"], \"example\": \"slow\"}},\n"
            + "    {\"name\": \"owner\", \"in\": \"query\", \"required\": true, \"schema\": {\"type\": \"string\", \"format\": \"uuid\", \"example\": \"1\"}},\n"
            + "    {\"name\": \"count\", \"in\": \"query\", \"schema\": {\"type\": \"integer\", \"example\": 5}}],\n"
            + "    \"requestBody\": {\"required\": true, \"content\": {\"application/json\": {\"schema\": {\"$ref\": \"#/components/schemas/Dates\"}}}},\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\"}}}},\n"
            + "  \"/values\": {\"put\": {\"operationId\": \"sendValues\", \"tags\": [\"Probe / Values\", \"Other\"], \"security\": [{\"signature\": []}],\n"
            + "    \"requestBody\": {\"content\": {\"application/json\": {\"schema\": {\"$ref\": \"#/components/schemas/Values\"}}}},\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\", \"content\": {\"application/json\": {\"schema\": {\"type\": \"string\"}}}}}}},\n"
            + "  \"/unions\": {\"put\": {\"operationId\": \"sendUnions\", \"tags\": [\"Probe / Values\"], \"security\": [{\"token\": []}],\n"
            + "    \"requestBody\": {\"content\": {\"application/json\": {\"schema\": {\"$ref\": \"#/components/schemas/Unions\"}}}},\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\"}}}},\n"
            + "  \"/list\": {\"put\": {\"operationId\": \"sendList\", \"tags\": [\"Probe / Values\"],\n"
            + "    \"requestBody\": {\"required\": true, \"content\": {\"application/json\": {\"schema\": {\"type\": \"array\", \"minItems\": 1, \"items\": {\"$ref\": \"#/components/schemas/Point\"}}}}},\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\"}}}},\n"
            + "  \"/color\": {\"put\": {\"operationId\": \"sendColor\", \"tags\": [\"Probe / Values\"],\n"
            + "    \"requestBody\": {\"required\": true, \"content\": {\"application/json\": {\"schema\": {\"$ref\": \"#/components/schemas/Color\"}}}},\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\"}}}},\n"
            + "  \"/logo\": {\"post\": {\"operationId\": \"sendLogo\", \"tags\": [\"Probe / Values\"],\n"
            + "    \"requestBody\": {\"content\": {\"multipart/form-data\": {\"schema\": {\"type\": \"object\", \"properties\": {\n"
            + "      \"file\": {\"type\": \"string\", \"format\": \"binary\"}}}}}},\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\"}}}},\n"
            + "  \"/files\": {\"post\": {\"operationId\": \"sendFiles\", \"tags\": [\"Probe / Values\"], \"summary\": \"Upload a photo\",\n"
            + "    \"requestBody\": {\"content\": {\"multipart/form-data\": {\"schema\": {\"type\": \"object\", \"required\": [\"title\"], \"properties\": {\n"
            + "      \"title\": {\"type\": \"string\", \"example\": \"Me\"}, \"files\": {\"type\": \"array\", \"items\": {\"type\": \"string\", \"format\": \"binary\"}},\n"
            + "      \"note\": {\"type\": \"string\", \"example\": \"left out\"}}}}}},\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\"}}}}},\n"
            + " \"components\": {\n"
            + "  \"securitySchemes\": {\"token\": {\"type\": \"http\", \"scheme\": \"bearer\"}, \"signature\": {\"type\": \"apiKey\", \"in\": \"cookie\", \"name\": \"x-signature\"}},\n"
            + "  \"schemas\": {\n"
            + "   \"ApiDateTime\": {\"type\": \"object\", \"properties\": {\"utcTime\": {\"type\": \"string\", \"format\": \"date-time\"}, \"timeZoneOffset\": {\"type\": \"string\"}}},\n"
            + "   \"Color\": {\"type\": \"string\", \"enum\": [\"red\", \"darkBlue\"]},\n"
            + "   \"Level\": {\"type\": \"integer\", \"format\": \"int32\", \"enum\": [0, 2], \"x-enum-varnames\": [\"None\", \"ReadOnly\"]},\n"
            + "   \"Dates\": {\"type\": \"object\", \"required\": [\"at\", \"atOrNull\", \"shown\", \"id\", \"days\"], \"properties\": {\n"
            + "     \"at\": {\"type\": \"string\", \"format\": \"date-time\", \"example\": \"2026-03-04T05:06:07+03:00\"},\n"
            + "     \"atOrNull\": {\"type\": [\"null\", \"string\"], \"format\": \"date-time\", \"example\": \"2026-03-04\"},\n"
            + "     \"shown\": {\"$ref\": \"#/components/schemas/ApiDateTime\"},\n"
            + "     \"id\": {\"type\": \"string\", \"format\": \"uuid\", \"example\": \"11111111-2222-3333-4444-555555555555\"},\n"
            + "     \"days\": {\"type\": \"array\", \"items\": {\"type\": \"string\", \"format\": \"date-time\"}, \"example\": [\"2026-03-04T05:06:07Z\"]},\n"
            + "     \"optional\": {\"type\": \"string\", \"example\": \"left out\"}}},\n"
            + "   \"Values\": {\"type\": \"object\", \"required\": [\"text\", \"ratio\", \"big\", \"colors\", \"color\", \"level\", \"marks\", \"labels\", \"limits\", \"empty\", \"names\", \"any\", \"nothing\", \"point\", \"node\"], \"properties\": {\n"
            + "     \"text\": {\"type\": \"string\", \"example\": \"{\\\"a\\\": \\\"C:\\\\\\\\b\\\"}\"},\n"
            + "     \"ratio\": {\"type\": \"number\", \"format\": \"double\", \"example\": 2},\n"
            + "     \"big\": {\"type\": \"integer\", \"format\": \"int64\", \"example\": 5000000000},\n"
            + "     \"colors\": {\"type\": \"array\", \"items\": {\"$ref\": \"#/components/schemas/Color\"}, \"example\": [\"darkBlue\"]},\n"
            + "     \"color\": {\"type\": \"string\", \"enum\": [\"warm\", \"cold\"], \"example\": \"cold\"},\n"
            + "     \"level\": {\"$ref\": \"#/components/schemas/Level\"},\n"
            + "     \"marks\": {\"type\": \"array\", \"items\": {\"type\": \"string\", \"enum\": [\"low\", \"high\"]}, \"example\": [\"high\", \"low\"]},\n"
            + "     \"labels\": {\"type\": \"object\", \"additionalProperties\": {\"type\": [\"null\", \"string\"]}, \"example\": {\"a\": \"b\", \"c\": null}},\n"
            + "     \"limits\": {\"type\": \"object\", \"additionalProperties\": {\"type\": \"integer\", \"format\": \"int32\"}, \"minProperties\": 1},\n"
            + "     \"empty\": {\"type\": \"object\", \"additionalProperties\": {\"type\": \"string\"}},\n"
            + "     \"names\": {\"type\": \"array\", \"minItems\": 1, \"items\": {\"type\": \"string\"}},\n"
            + "     \"any\": {\"example\": {\"on\": true, \"list\": [1, null, \"x\\\"y\"]}},\n"
            + "     \"nothing\": {},\n"
            + "     \"point\": {\"$ref\": \"#/components/schemas/Point\"},\n"
            + "     \"node\": {\"$ref\": \"#/components/schemas/Node\"}}},\n"
            + "   \"Point\": {\"type\": \"object\", \"required\": [\"x\"], \"properties\": {\"x\": {\"type\": \"integer\", \"format\": \"int32\", \"example\": 1}, \"type\": {\"type\": \"string\"}}},\n"
            + "   \"Node\": {\"type\": \"object\", \"required\": [\"next\"], \"properties\": {\"next\": {\"$ref\": \"#/components/schemas/Node\"}}},\n"
            + "   \"Shape\": {\"type\": \"object\", \"required\": [\"kind\"], \"properties\": {\"kind\": {\"type\": \"string\"}}, \"discriminator\": {\"propertyName\": \"kind\", \"mapping\": {\n"
            + "     \"circle\": \"#/components/schemas/Circle\", \"square\": \"#/components/schemas/Square\"}}},\n"
            + "   \"Circle\": {\"allOf\": [{\"$ref\": \"#/components/schemas/Shape\"}, {\"type\": \"object\", \"properties\": {\"radius\": {\"type\": \"integer\", \"format\": \"int32\"}}}]},\n"
            + "   \"Square\": {\"allOf\": [{\"$ref\": \"#/components/schemas/Shape\"}, {\"type\": \"object\", \"properties\": {\"side\": {\"type\": \"integer\", \"format\": \"int32\"}}}]},\n"
            + "   \"Unions\": {\"type\": \"object\", \"required\": [\"id\", \"large\", \"noId\", \"content\", \"shape\", \"shapes\"], \"properties\": {\n"
            + "     \"id\": {\"oneOf\": [{\"type\": \"integer\", \"example\": 7}, {\"type\": \"string\", \"example\": \"some text\"}]},\n"
            + "     \"large\": {\"oneOf\": [{\"type\": \"integer\"}, {\"type\": \"string\"}], \"example\": 5000000000},\n"
            + "     \"noId\": {\"oneOf\": [{\"type\": \"integer\"}, {\"type\": \"string\"}]},\n"
            + "     \"content\": {\"oneOf\": [{\"$ref\": \"#/components/schemas/Point\"}, {\"type\": \"array\", \"items\": {\"type\": \"string\"}}], \"example\": [\"a\", \"b\"]},\n"
            + "     \"shape\": {\"$ref\": \"#/components/schemas/Shape\"},\n"
            + "     \"shapes\": {\"type\": \"array\", \"items\": {\"$ref\": \"#/components/schemas/Shape\"}, \"example\": [{\"kind\": \"square\", \"side\": 3}]}}}}}}\n";

    /** What tools/toolsRust.json sets; null leaves the setting out. */
    private static String licenseName;

    private static Map<String, String> sdk() throws Exception {
        return sdk(DOCUMENT);
    }

    /** The files the generator writes for the document, by name, into a folder of the test, not the SDK checkout. */
    private static Map<String, String> sdk(String document) throws Exception {
        Path directory = Files.createTempDirectory("rust-sdk");
        try {
            MyRustClientCodegen codegen = new MyRustClientCodegen() {
                @Override
                public void processOpts() {
                    super.processOpts();
                    outputFolder = directory.toString();
                }
            };

            if (licenseName != null) {
                codegen.additionalProperties().put("licenseName", licenseName);
            }

            ClientOptInput input = new ClientOptInput()
                    .openAPI(new OpenAPIParser().readContents(document, null, null).getOpenAPI())
                    .config(codegen);
            DefaultGenerator generator = new DefaultGenerator();
            generator.setGenerateMetadata(false);
            generator.opts(input).generate();

            Map<String, String> files = new TreeMap<>();
            try (Stream<Path> paths = Files.walk(directory)) {
                for (Path path : (Iterable<Path>) paths.filter(Files::isRegularFile)::iterator) {
                    String name = path.getFileName().toString();
                    // Each folder has a mod.rs of its own, and the sample is a package with its own Cargo.toml.
                    String key = name.equals("mod.rs") || path.startsWith(directory.resolve("samples")) ? path.getParent().getFileName() + "/" + name : name;
                    files.put(key, Files.readString(path, StandardCharsets.UTF_8));
                }
            }
            return files;
        } finally {
            try (Stream<Path> paths = Files.walk(directory)) {
                paths.sorted(Comparator.reverseOrder()).forEach(path -> path.toFile().delete());
            }
        }
    }

    private static void assertContains(String text, String expected) {
        assertTrue("No \"" + expected + "\" in:\n" + text, text != null && text.contains(expected));
    }

    /** The base class fails on such an entry with a NullPointerException, and no SDK is written at all. */
    public void testDescribedOneOfReferenceIsAVariantNamedAfterTheModel() throws Exception {
        String entry = sdk().get("entry.rs");

        assertContains(entry, "    /// Who.\n    User(Box<models::User>),\n    Group(Box<models::Group>),\n");
    }

    /** The template writes the module of the models itself, so the type of a parameter must not carry it as well. */
    public void testTypeOfADescribedParameterNamesTheModelsModuleOnce() throws Exception {
        Map<String, String> sdk = sdk();
        String api = sdk.get("ai_byok_api.rs") + sdk.get("backup_api.rs");

        assertFalse(api, api.contains("models::models::"));
        assertContains(api, "kind: models::Conflict,");
        assertContains(api, "pub described: Option<models::Conflict>,");
        assertContains(api, "pub plain: Option<models::Conflict>,");
        assertContains(api, "pub filter: Option<models::User>,");
        assertContains(api, "pub list: Option<Vec<models::Conflict>>,");
        assertContains(api, "pub x_mode: Option<models::Conflict>,");
        assertContains(api, "user: Option<models::User>)");
        assertContains(api, "    pub mode: Option<models::Conflict>,\n    pub plain_mode: Option<models::Conflict>,\n");
    }

    /** The docs page of a model is named after the model alone. */
    public void testDocsLinkOfADescribedParameterLeadsToThePageOfTheModel() throws Exception {
        Map<String, String> sdk = sdk();
        String docs = sdk.get("AiByokApi.md") + sdk.get("BackupApi.md");

        assertTrue(sdk.keySet().toString(), sdk.containsKey("Conflict.md"));
        assertContains(docs, "**params.described** | Option<[**Conflict**](Conflict.md)>");
        assertContains(docs, "**params.mode** | Option<[**Conflict**](Conflict.md)>");
    }

    /** The section of the tag stays a word of its own in the names of the module and of the docs page. */
    public void testModuleIsNamedAfterTheSectionAndTheGroup() throws Exception {
        Map<String, String> sdk = sdk();

        assertTrue(sdk.keySet().toString(), sdk.containsKey("ai_byok_api.rs"));
        assertTrue(sdk.keySet().toString(), sdk.containsKey("AiByokApi.md"));
        assertContains(sdk.get("apis/mod.rs") + sdk.keySet(), "backup_api.rs");
    }

    /** The text of the enum up to the brace that closes its variants, with the attributes in front of it. */
    private static String enumText(String file, String name) {
        int start = file.indexOf("pub enum " + name + " {");
        assertTrue("No enum " + name + " in:\n" + file, start >= 0);

        return file.substring(file.lastIndexOf("#[derive", start), file.indexOf("\n}\n", start));
    }

    /** A combination of flags or a value of a newer server must not fail the whole response. */
    public void testEnumHasAVariantForTheValuesWithoutAName() throws Exception {
        Map<String, String> sdk = sdk(TYPES_DOCUMENT);

        assertContains(enumText(sdk.get("flags.rs"), "Flags"), "    None,\n    IsNew,\n    Unknown(i64),");
        assertContains(sdk.get("flags.rs"), "            2 => Self::IsNew,\n");
        assertContains(enumText(sdk.get("kind.rs"), "Kind"), "    File,\n    Folder,\n    Unknown(String),");
        assertContains(enumText(sdk.get("holder.rs"), "Mode"), "    Append,\n    Replace,\n    Unknown(String),");
    }

    /** The document names a value of its own "Unknown": two variants of that name do not compile. */
    public void testVariantForOtherValuesGivesWayToADocumentedUnknown() throws Exception {
        String fileType = sdk(TYPES_DOCUMENT).get("file_type.rs");

        assertContains(enumText(fileType, "FileType"), "    Unknown,\n    Archive,\n    UnknownValue(i64),");
        assertContains(fileType, "`UnknownValue` holds");
    }

    /** An enum of one value tells the variants of a union apart, so it accepts nothing else. */
    public void testInlineEnumOfOneValueStaysStrict() throws Exception {
        String marker = enumText(sdk(TYPES_DOCUMENT).get("holder.rs"), "Marker");

        assertContains(marker, "Serialize, Deserialize");
        assertContains(marker, "    #[serde(rename = \"error\")]\n    Error,");
        assertFalse(marker, marker.contains("Unknown"));
    }

    /** The base templates write the numbers of such an enum as strings. */
    public void testArrayOfAnInlineNumericEnumHoldsNumbers() throws Exception {
        String holder = sdk(TYPES_DOCUMENT).get("holder.rs");

        assertContains(holder, "pub rights: Option<Vec<Rights>>,");
        assertContains(enumText(holder, "Rights"), "    None,\n    Read,\n    Unknown(i64),");
    }

    /** The server leaves out the fields that are null, the required ones too. */
    public void testRequiredNullableFieldMayBeAbsent() throws Exception {
        String holder = sdk(TYPES_DOCUMENT).get("holder.rs");

        assertContains(holder,
                "#[serde(rename = \"name\", default, deserialize_with = \"Option::deserialize\")]\n    pub name: Option<String>,");
        assertContains(holder, "#[serde(rename = \"title\")]\n    pub title: String,");
    }

    public void testIntegerWithoutAFormatIsI64() throws Exception {
        Map<String, String> sdk = sdk(TYPES_DOCUMENT);
        String api = sdk.get("types_api.rs");

        assertContains(sdk.get("holder.rs"), "pub bytes: Option<i64>,");
        assertContains(sdk.get("holder.rs"), "pub count: Option<i32>,");
        assertContains(api, "    pub bytes: Option<i64>,\n    pub count: Option<i32>,\n");
        assertContains(api, "-> Result<i64, Error<SizeError>>");
    }

    public void testNullableEntriesOfMapsAndArraysAreOptions() throws Exception {
        Map<String, String> sdk = sdk(TYPES_DOCUMENT);

        assertContains(sdk.get("holder.rs"), "pub editing: Option<std::collections::HashMap<String, Option<String>>>,");
        assertContains(sdk.get("holder.rs"), "pub names: Option<Vec<Option<String>>>,");
        assertContains(sdk.get("holder.rs"), "pub strict: Option<std::collections::HashMap<String, String>>,");
    }

    /** A query cannot carry a null entry. */
    public void testNullableEntriesOfAParameterStayPlain() throws Exception {
        assertContains(sdk(TYPES_DOCUMENT).get("types_api.rs"),
                "metadata: Option<std::collections::HashMap<String, String>>");
    }

    /** Any string can be the value of an open enum, one with a slash too. */
    public void testEnumInThePathIsEncoded() throws Exception {
        assertContains(sdk(TYPES_DOCUMENT).get("types_api.rs"),
                "kind=crate::apis::urlencode(p_path_kind.to_string()));");
    }

    private static final String READ_DATE = "deserialize_with = \"crate::date_time::deserialize\"";
    private static final String SKIP_NONE = "skip_serializing_if = \"Option::is_none\"";

    /** The server writes some dates without an offset, which chrono does not read. */
    public void testEveryFormOfADateIsReadByTheSdk() throws Exception {
        Map<String, String> sdk = sdk(DATES_DOCUMENT);
        String dates = sdk.get("dates.rs");

        assertContains(sdk.get("date_time.rs"), "pub(crate) fn deserialize<");
        assertContains(sdk.get("lib.rs"), "mod date_time;");
        assertContains(dates, "#[serde(rename = \"must\", " + READ_DATE + ")]");
        assertContains(dates, "#[serde(rename = \"mustOrNull\", default, " + READ_DATE + ")]");
        assertContains(dates, "#[serde(rename = \"may\", default, " + READ_DATE + ", " + SKIP_NONE + ")]");
        assertContains(dates, "#[serde(rename = \"mayOrNull\", default, "
                + "deserialize_with = \"crate::date_time::deserialize_nullable\", " + SKIP_NONE + ")]");
        assertContains(dates, "#[serde(rename = \"map\", default, " + READ_DATE + ", " + SKIP_NONE + ")]");
        assertContains(dates, "#[serde(rename = \"list\", default, " + READ_DATE + ", " + SKIP_NONE + ")]");
        assertContains(dates, "#[serde(rename = \"title\", " + SKIP_NONE + ")]");
    }

    /** The server accepts 0, 3 or 7 digits of a second in a query, and refuses what chrono prints. */
    public void testDateInTheQueryHasAFormatOfItsOwn() throws Exception {
        String api = sdk(DATES_DOCUMENT).get("dates_api.rs");

        assertContains(api, "let p_query_from = crate::date_time::Dates::text(&params.from);\n");
        assertContains(api, "let p_query_since = crate::date_time::Dates::text(&since);\n");
        assertContains(api, "let p_query_count = params.count;\n");
        assertContains(api, "(\"from\", &param_value.to_string())");
    }

    /** The document describes ApiDateTime as an object of two fields, and the server writes one string. */
    public void testApiDateTimeIsOneString() throws Exception {
        Map<String, String> sdk = sdk(DATES_DOCUMENT);
        String type = sdk.get("api_date_time.rs");

        assertContains(type, "pub utc_time: chrono::DateTime<chrono::Utc>,");
        assertContains(type, "serializer.collect_str(self)");
        assertFalse(type, type.contains("#[serde("));
        assertContains(sdk.get("ApiDateTime.md"), "as one string");
        assertFalse(sdk.get("ApiDateTime.md"), sdk.get("ApiDateTime.md").contains("Option<"));
    }

    /** The base templates give every variant the fields of the base alone, so an entry of a list had no id. */
    public void testDiscriminatedVariantHoldsTheWholeModel() throws Exception {
        Map<String, String> sdk = sdk(DATES_DOCUMENT);
        String entry = sdk.get("entry.rs");

        assertContains(entry, "    FileEntry(Box<models::FileEntry>),\n");
        assertContains(entry, "    FolderEntry(Box<models::FolderEntry>),\n    Unknown(serde_json::Value),\n}");
        assertContains(entry, "Some(\"folder\") => serde_json::from_value(value).map(Self::FolderEntry),");
        assertContains(entry, "_ => Ok(Self::Unknown(value)),");
        assertContains(sdk.get("Entry.md"), "| FileEntry | file | [**FileEntry**](FileEntry.md) |");
    }

    private static final String UNIONS_DOCUMENT = ("{'openapi': '3.1.1', 'info': {'title': 'test', 'version': '1'}, 'paths': {\n"
            + "  '/try': {'get': {'operationId': 'try', 'tags': ['Unions'], 'responses': {'200': {'description': 'ok',\n"
            + "    'content': {'application/json': {'schema': {'anyOf': [{'type': 'boolean', 'const': true},\n"
            + "      {'type': 'object', 'properties': {'reason': {'type': 'string'}}}]}}}}}}}},\n"
            + "  'components': {'schemas': {\n"
            + "    'BatchRequest': {'type': 'object', 'properties': {\n"
            + "      'fileIds': {'type': ['null', 'array'], 'items': {'anyOf': [{'type': 'integer', 'example': 1}, {'type': 'string'}]}},\n"
            + "      'folderId': {'oneOf': [{'type': 'integer', 'example': 2}, {'type': 'string'}]},\n"
            + "      'roomId': {'type': ['string', 'number']}}},\n"
            + "    'Content': {'anyOf': [{'type': 'string'}, {'type': 'array', 'items': {'$ref': '#/components/schemas/Event'}}]},\n"
            + "    'Event': {'type': 'object', 'required': ['type'], 'properties': {\n"
            + "      'type': {'type': 'string', 'enum': ['start', 'end']}, 'message': {'type': 'object'}}},\n"
            + "    'Failure': {'type': 'object', 'required': ['type', 'message'], 'properties': {\n"
            + "      'type': {'type': 'string', 'const': 'error'}, 'message': {'type': 'string'}}},\n"
            + "    'Line': {'anyOf': [{'$ref': '#/components/schemas/Event'}, {'$ref': '#/components/schemas/Failure'}]},\n"
            + "    'Docx': {'type': 'object', 'properties': {'text': {'type': 'string'}}},\n"
            + "    'Form': {'type': 'object', 'properties': {'text': {'type': 'string'}}},\n"
            + "    'Tool': {'oneOf': [{'$ref': '#/components/schemas/Docx'}, {'$ref': '#/components/schemas/Form'}]},\n"
            + "    'AiBuiltinProvider': {'type': 'string', 'enum': ['one', 'two']},\n"
            + "    'AiProvider': {'anyOf': [{'$ref': '#/components/schemas/AiBuiltinProvider'}, {'type': 'string'}]}}}}\n")
            .replace('\'', '"');

    /** The base class glued the fields of the variants of an anyOf together, or lost them all. */
    public void testAnyOfHasVariants() throws Exception {
        Map<String, String> sdk = sdk(UNIONS_DOCUMENT);

        assertContains(sdk.get("line.rs"),
                "pub enum Line {\n    Event(Box<models::Event>),\n    Failure(Box<models::Failure>),\n}");
        assertContains(sdk.get("content.rs"),
                "pub enum Content {\n    String(String),\n    Array(Vec<models::Event>),\n}");
        assertContains(sdk.get("try_200_response.rs"),
                "pub enum Try200Response {\n    Boolean(bool),\n    Object(Box<models::Try200ResponseAnyOf>),\n}");
        // The enums of the fields belong to the models of the variants.
        assertFalse(sdk.get("line.rs"), sdk.get("line.rs").contains("pub enum Type"));
        assertContains(sdk.get("Content.md"), "| Array | **Vec<models::Event>** |");
        assertContains(sdk.get("Line.md"), "| Event | [**models::Event**](Event.md) |");
    }

    /** The derived reader of serde takes the first variant that ignores the fields it does not know. */
    public void testVariantsAreToldApartByTheirFields() throws Exception {
        Map<String, String> sdk = sdk(UNIONS_DOCUMENT);
        String line = sdk.get("line.rs");

        assertContains(sdk.get("lib.rs"), "mod one_of;");
        assertContains(sdk.get("one_of.rs"), "pub(crate) fn read<T>(");
        assertContains(line, "#[derive(Clone, Debug, PartialEq, Serialize)]");
        assertContains(line, "name: \"Event\",\n                fields: &[\"type\", \"message\"],\n"
                + "                required: 1,\n                constants: &[],\n");
        assertContains(line, "name: \"Failure\",\n                fields: &[\"type\", \"message\"],\n"
                + "                required: 2,\n                constants: &[(\"type\", \"error\")],\n"
                + "                read: |value| Deserialize::deserialize(value).map(Self::Failure),\n");
    }

    public void testVariantsWithTheSameFieldsAreNamedInTheDocs() throws Exception {
        Map<String, String> sdk = sdk(UNIONS_DOCUMENT);
        String note = "`Form` has the same fields as `Docx`, so nothing in the JSON tells the two apart: "
                + "it is always read as `Docx`.";

        assertContains(sdk.get("tool.rs"), "/// " + note);
        assertContains(sdk.get("Tool.md"), note);
        assertFalse(sdk.get("line.rs"), sdk.get("line.rs").contains("tells the two apart"));
    }

    /** The enum is open and would take every string before the variant for them is tried. */
    public void testStringWithoutANameIsNotReadAsTheEnum() throws Exception {
        String provider = sdk(UNIONS_DOCUMENT).get("ai_provider.rs");

        assertContains(provider, "    Builtin(models::AiBuiltinProvider),\n    String(String),\n");
        assertContains(provider, "models::AiBuiltinProvider::Unknown(_) => Err(");
        assertContains(sdk(UNIONS_DOCUMENT).get("AiProvider.md"),
                "| Builtin | [**models::AiBuiltinProvider**](AiBuiltinProvider.md) |");
    }

    /** Each field of the kind had a model of its own with the same two variants, or an empty one. */
    public void testNumberOrStringIsOneModel() throws Exception {
        Map<String, String> sdk = sdk(UNIONS_DOCUMENT);
        String batch = sdk.get("batch_request.rs");
        String model = sdk.get("integer_or_string.rs");

        assertContains(batch, "pub file_ids: Option<Option<Vec<models::IntegerOrString>>>,");
        assertContains(batch, "pub folder_id: Option<models::IntegerOrString>,");
        assertContains(batch, "pub room_id: Option<models::IntegerOrString>,");
        assertContains(model, "pub enum IntegerOrString {\n    Integer(i64),\n    String(String),\n}");
        for (String type : new String[] {"i32", "i64", "&str", "String"}) {
            assertContains(model, "impl From<" + type + "> for IntegerOrString {");
        }
        assertNotNull(sdk.get("IntegerOrString.md"));
        for (String file : sdk.keySet()) {
            assertFalse(file, file.matches("(?i)batch_?request_?\\w+\\.(rs|md)"));
        }
        assertFalse(sdk(TYPES_DOCUMENT).containsKey("integer_or_string.rs"));
    }

    private static String response(String status, String mediaType, String schema) {
        return "'" + status + "': {'description': 'x', 'content': {'" + mediaType + "': {'schema': " + schema + "}}}";
    }

    private static String operation(String id, String responses) {
        return "'/" + id + "': {'get': {'operationId': '" + id + "', 'tags': ['Answers'], 'description': 'About " + id
                + ".', 'responses': {" + responses + "}}}";
    }

    private static final String USER = "{'$ref': '#/components/schemas/User'}";
    private static final String USER_OR_NULL = "{'anyOf': [" + USER + ", {'type': 'null'}]}";
    private static final String ANSWERS_DOCUMENT = (""
            + "{'openapi': '3.1.1', 'info': {'title': 'test', 'version': '1'}, 'paths': {\n"
            + operation("one", response("200", "application/json", USER) + ", '304': {'description': 'x'}, "
                + "'400': {'description': 'x'}, " + response("404", "application/json", "{'type': 'string'}") + ", "
                + response("413", "text/plain", "{'type': 'string'}") + ", " + response("500", "application/json", USER)) + ",\n"
            + operation("maybe", response("200", "application/json", USER_OR_NULL)) + ",\n"
            + operation("many", response("200", "application/json", "{'type': 'array', 'items': " + USER_OR_NULL + "}")) + ",\n"
            + operation("name", response("200", "application/json", "{'type': ['string', 'null']}")) + ",\n"
            + operation("anything", response("200", "application/json",
                "{'anyOf': [{'$ref': '#/components/schemas/Open'}, {'type': 'null'}]}")) + ",\n"
            + operation("lines", response("200", "application/x-ndjson", USER) + ", "
                + response("413", "text/plain", "{'type': 'string'}") + ", " + response("500", "application/json", USER)) + ",\n"
            + operation("events", response("200", "text/event-stream", USER)) + "},\n"
            + "  'components': {'schemas': {'Open': {'type': 'object'},\n"
            + "    'User': {'type': 'object', 'properties': {'name': {'type': 'string'}}}}}}\n")
            .replace('\'', '"');

    /** The error was read as the first of the listed types that takes the body, whatever the status. */
    public void testErrorIsReadByItsStatus() throws Exception {
        String api = sdk(ANSWERS_DOCUMENT).get("answers_api.rs");

        assertContains(api, "#[derive(Debug, Clone, Serialize)]\n#[serde(untagged)]\npub enum OneError {\n    Status304(),\n");
        assertContains(api, "        match status.as_u16() {\n"
                + "            304 => Some(Self::Status304()),\n"
                + "            400 => Some(Self::Status400()),\n"
                + "            404 => serde_json::from_str(content).ok().map(Self::Status404),\n"
                + "            413 => Some(Self::Status413(content.to_owned())),\n"
                + "            500 => serde_json::from_str(content).ok().map(Self::Status500),\n"
                + "            _ => None,\n        }\n");
        assertContains(api, "let entity = Some(OneError::from_response(status, &content));");
        assertContains(api, "    if status.is_success() {\n");
        assertFalse(api, api.contains("is_client_error"));
    }

    public void testNullAnswerIsOptional() throws Exception {
        String api = sdk(ANSWERS_DOCUMENT).get("answers_api.rs");

        assertContains(api, "-> Result<models::User, Error<OneError>> {");
        assertContains(api, "-> Result<Option<models::User>, Error<MaybeError>> {");
        assertContains(api, "-> Result<Vec<Option<models::User>>, Error<ManyError>> {");
        assertContains(api, "-> Result<Option<String>, Error<NameError>> {");
        assertContains(api, "-> Result<Option<serde_json::Value>, Error<AnythingError>> {");
    }

    /** The whole stream was read to its end and then as one JSON value, which it is not. */
    public void testStreamIsReturnedUnread() throws Exception {
        Map<String, String> sdk = sdk(ANSWERS_DOCUMENT);
        String api = sdk.get("answers_api.rs");

        assertContains(api, "-> Result<reqwest::Response, Error<LinesError>> {");
        assertContains(api, "-> Result<reqwest::Response, Error<EventsError>> {");
        assertContains(api, "/// About lines. Returns the response with its body unread");
        assertContains(api, "Each line is one `models::User` in JSON; an empty line");
        assertContains(api, "Each `data:` line holds one `models::User` in JSON, except `data: [DONE]`");
        assertContains(api, "500 => serde_json::from_str(content).ok().map(Self::Status500),");
        assertContains(sdk.get("AnswersApi.md"), "**reqwest::Response**");
    }

    public void testHelpersOfTheRequestsDoNotPanic() throws Exception {
        String helpers = sdk(ANSWERS_DOCUMENT).get("apis/mod.rs");

        assertFalse(helpers, helpers.contains("unimplemented!"));
        assertContains(helpers, "form.replace('+', \"%20\")");
    }

    private static String parameter(String name, String in, boolean required, String schema) {
        return "{'name': '" + name + "', 'in': '" + in + "', 'required': " + required + ", 'schema': " + schema + "}";
    }

    private static String call(String method, String id, String parameters, String mediaType, String body) {
        return "'/" + id + "': {'" + method + "': {'operationId': '" + id + "', 'tags': ['Calls'], 'parameters': ["
                + parameters + "]" + (body == null ? "" : ", 'requestBody': {'content': {'" + mediaType + "': {'schema': "
                + body + "}}}") + ", 'responses': {'200': {'description': 'ok'}}}}";
    }

    private static final String STRING = "{'type': 'string'}";
    private static final String FILE = "{'type': 'string', 'format': 'binary'}";
    private static final String CALLS_DOCUMENT = (""
            + "{'openapi': '3.1.1', 'info': {'title': 'test', 'version': '1'}, 'paths': {\n"
            + call("get", "find", parameter("text", "query", false, STRING) + ", " + parameter("place", "query", true, STRING)
                + ", " + parameter("type", "query", false, "{'type': 'array', 'items': " + STRING + "}")
                + ", " + parameter("X-Id", "header", false, "{'type': 'string', 'format': 'uuid'}"), null, null) + ",\n"
            + call("get", "count", "", null, null) + ",\n"
            + call("post", "save", parameter("dry", "query", false, "{'type': 'boolean'}"), "application/json", USER) + ",\n"
            + call("post", "drop", "", "application/json", USER) + ",\n"
            + call("post", "send", "", "multipart/form-data", "{'type': 'object', 'required': ['photo', 'pages'], 'properties': {"
                + "'photo': " + FILE + ", 'pages': {'type': 'array', 'items': " + FILE + "}, 'cover': " + FILE
                + ", 'extra': {'type': 'array', 'items': " + FILE + "}, 'title': " + STRING + "}}") + "},\n"
            + "  'components': {'schemas': {'User': {'type': 'object', 'properties': {'name': {'type': 'string'}}}}}}\n")
            .replace('\'', '"');

    /** A row of optional arguments cannot be read, and one more of them broke every call of the operation. */
    public void testOptionalParametersAreOneArgument() throws Exception {
        Map<String, String> sdk = sdk(CALLS_DOCUMENT);
        String api = sdk.get("calls_api.rs");

        assertContains(api, "/// The optional parameters of [`find`].\n#[derive(Clone, Debug, Default)]\n"
                + "pub struct FindParams {\n    pub text: Option<String>,\n    pub r#type: Option<Vec<String>>,\n"
                + "    pub x_id: Option<String>,\n}\n");
        assertContains(api, "fn find(configuration: &configuration::Configuration, place: &str, params: FindParams) ->");
        assertContains(api, "= params.text;\n");
        assertContains(api, "= place;\n");
        assertContains(sdk.get("CallsApi.md"), "find(configuration, place, params)\n");
        assertContains(sdk.get("CallsApi.md"), "the fields of `FindParams`:");
        assertContains(sdk.get("CallsApi.md"), "\n**params.text** | Option<**String**>");
    }

    public void testOperationWithoutOptionalParametersHasNoStruct() throws Exception {
        Map<String, String> sdk = sdk(CALLS_DOCUMENT);

        assertContains(sdk.get("calls_api.rs"), "fn count(configuration: &configuration::Configuration) ->");
        assertFalse(sdk.get("calls_api.rs").contains("CountParams"));
        assertFalse(sdk.get("CallsApi.md").contains("CountParams"));
    }

    /** Nearly every call sends the body, whether the document requires it or not. */
    public void testOptionalBodyStaysAnArgument() throws Exception {
        String api = sdk(CALLS_DOCUMENT).get("calls_api.rs");

        assertContains(api, "fn drop(configuration: &configuration::Configuration, user: Option<models::User>) ->");
        assertContains(api, "Configuration, user: Option<models::User>, params: SaveParams) ->");
        assertContains(api, "pub struct SaveParams {\n    pub dry: Option<bool>,\n}\n");
    }

    /** The base class takes a path only, and sends the file without its type and length. */
    public void testFileIsAFileUpload() throws Exception {
        Map<String, String> sdk = sdk(CALLS_DOCUMENT);
        String api = sdk.get("calls_api.rs");

        assertContains(api, "use super::FileUpload;\n");
        assertContains(api, "photo: FileUpload, pages: Vec<FileUpload>, params: SendParams) ->");
        assertContains(api, "    pub cover: Option<FileUpload>,\n    pub extra: Option<Vec<FileUpload>>,\n");
        assertContains(api, "multipart_form.part(\"photo\", p_form_photo.into_part().await?);");
        assertContains(api, "    for value in p_form_pages {\n"
                + "        multipart_form = multipart_form.part(\"pages\", value.into_part().await?);");
        assertContains(api, "multipart_form.part(\"cover\", param_value.into_part().await?);");
        assertContains(sdk.get("CallsApi.md"), "\n**photo** | **FileUpload** |");
        assertContains(sdk.get("apis/mod.rs"), "Part::stream_with_length(");
        assertFalse(api, api.contains("PathBuf"));
    }

    /** FileUpload and {@code bytes_stream()}, which the comments of the streams name, need them in any document. */
    public void testStreamsOfReqwestAreAlwaysOn() throws Exception {
        String cargo = sdk(ANSWERS_DOCUMENT).get("Cargo.toml");

        assertContains(cargo, "\"stream\"");
        assertContains(cargo, "tokio = ");
        assertContains(cargo, "tokio-util = ");
    }

    private static final String REFERENCE = "{'$ref': '#/components/schemas/";
    private static final String NUMBER = "{'type': 'integer', 'format': 'int32'}";
    private static final String ANSWER_404 = "'404': {'description': 'no', 'content': {'application/json': {'schema': "
            + REFERENCE + "Failure'}}}}";

    private static String json(String description, String schema) {
        return "{'description': '" + description + "', 'content': {'application/json': {'schema': " + REFERENCE + schema + "'}}}}";
    }

    /** One route with the shape for an id of the portal and, in the extension, what the shape for a string id changes. */
    private static String generic(String method, String path, String id, String parameters, String body, String variant) {
        return "'" + path + "': {'" + method + "': {'operationId': '" + id + "', 'summary': 'Do it', 'description': 'Does it.', 'tags': ['Files / Files'],"
                + " 'parameters': [" + parameters + "]" + (body == null ? "" : ", 'requestBody': " + body)
                + ", 'responses': {'200': " + json("ok", "File") + ", " + ANSWER_404 + "}"
                + ", 'x-thirdparty-variant': " + variant + "}}";
    }

    private static final String ID = parameter("fileId", "path", true, NUMBER);
    private static final String STRING_ID = parameter("fileId", "path", true, STRING);
    private static final String THIRD_PARTY_DOCUMENT = (""
            + "{'openapi': '3.1.1', 'info': {'title': 'test', 'version': '1'}, 'paths': {\n"
            + generic("get", "/file/{fileId}", "getFile", ID + ", " + parameter("version", "query", false, NUMBER), null,
                "{'parameters': [" + STRING_ID + "], 'responses': {'200': " + json("ok", "ThirdPartyFile") + "}}") + ",\n"
            + generic("delete", "/file/{fileId}/part/{part}", "deletePart",
                ID + ", " + parameter("part", "path", true, STRING), null, "{'parameters': [" + STRING_ID + "]}") + ",\n"
            + generic("get", "/list/{fileId}", "list",
                ID + ", " + parameter("roomId", "query", false, NUMBER) + ", " + parameter("count", "query", false, NUMBER), null,
                "{'parameters': [" + STRING_ID + ", " + parameter("roomId", "query", false, STRING) + "],"
                + " 'responses': {'404': " + json("no", "OtherFailure") + "}}") + ",\n"
            + generic("post", "/save/{fileId}", "save", ID, json("The place.", "Place"),
                "{'parameters': [" + STRING_ID + "], 'requestBody': " + json("The place.", "ThirdPartyPlace") + "}") + "},\n"
            + "  'components': {'schemas': {\n"
            + "    'File': {'type': 'object', 'properties': {'id': " + NUMBER + "}},\n"
            + "    'ThirdPartyFile': {'type': 'object', 'properties': {'id': " + STRING + "}},\n"
            + "    'Place': {'type': 'object', 'properties': {'folderId': " + NUMBER + "}},\n"
            + "    'ThirdPartyPlace': {'type': 'object', 'properties': {'folderId': " + STRING + "}},\n"
            + "    'Failure': {'type': 'object', 'properties': {'text': " + STRING + "}},\n"
            + "    'OtherFailure': {'type': 'object', 'properties': {'reason': " + STRING + "}}}}}\n").replace('\'', '"');

    private static int count(String text, String part) {
        return text.split(java.util.regex.Pattern.quote(part), -1).length - 1;
    }

    /** The id of an entry is a number in the portal and a string in a third-party storage; Rust has no overloads. */
    public void testStringIdHasAFunctionOfItsOwn() throws Exception {
        String api = sdk(THIRD_PARTY_DOCUMENT).get("files_files_api.rs");

        assertContains(api, "fn get_file(configuration: &configuration::Configuration, file_id: i32, params: GetFileParams)"
                + " -> Result<models::File, Error<GetFileError>>");
        assertContains(api, "fn get_file_third_party(configuration: &configuration::Configuration, file_id: &str,"
                + " params: GetFileParams) -> Result<models::ThirdPartyFile, Error<GetFileError>>");
        assertContains(api, "fn delete_part_third_party(configuration: &configuration::Configuration, file_id: &str, part: &str) ->");
        assertContains(api, "\"{}/file/{fileId}/part/{part}\", configuration.base_path.trim_end_matches('/'),"
                + " fileId=crate::apis::urlencode(p_path_file_id), part=crate::apis::urlencode(p_path_part));");
        assertContains(api, "fn save_third_party(configuration: &configuration::Configuration, file_id: &str,"
                + " third_party_place: Option<models::ThirdPartyPlace>) ->");
    }

    public void testStringIdSharesTheTypesThatAreTheSame() throws Exception {
        String api = sdk(THIRD_PARTY_DOCUMENT).get("files_files_api.rs");

        assertEquals(1, count(api, "pub struct GetFile"));
        assertEquals(1, count(api, "pub enum GetFile"));
        assertContains(api, "/// The optional parameters of [`get_file`] and [`get_file_third_party`].\n");
        assertContains(api, "/// struct for typed errors of methods [`get_file`] and [`get_file_third_party`]\n");
        assertContains(api, "/// struct for typed errors of methods [`save`] and [`save_third_party`]\n");
    }

    public void testStringIdHasTypesOfItsOwnWhereTheyDiffer() throws Exception {
        String api = sdk(THIRD_PARTY_DOCUMENT).get("files_files_api.rs");

        assertContains(api, "/// The optional parameters of [`list`].\n#[derive(Clone, Debug, Default)]\npub struct ListParams {\n"
                + "    pub room_id: Option<i32>,\n    pub count: Option<i32>,\n}\n");
        assertContains(api, "pub struct ListThirdPartyParams {\n    pub room_id: Option<String>,\n    pub count: Option<i32>,\n}\n");
        assertContains(api, "pub enum ListError {\n    Status404(models::Failure),\n");
        assertContains(api, "pub enum ListThirdPartyError {\n    Status404(models::OtherFailure),\n");
        assertContains(api, "file_id: &str, params: ListThirdPartyParams) -> Result<models::File, Error<ListThirdPartyError>>");
        assertContains(api, "Some(ListThirdPartyError::from_response(status, &content))");
    }

    /** The two functions of a route name each other, in the code and in the docs. */
    public void testStringIdIsExplained() throws Exception {
        Map<String, String> sdk = sdk(THIRD_PARTY_DOCUMENT);
        String page = sdk.get("FilesFilesApi.md");

        assertContains(sdk.get("files_files_api.rs"), "///\n/// For an entry in a connected third-party storage, whose identifier is a"
                + " string such as `sbox-42`, call [`get_file_third_party`].\npub async fn get_file(");
        assertContains(sdk.get("files_files_api.rs"), "/// [`get_file`] for an entry in a connected third-party storage, whose"
                + " identifier is a string such as `sbox-42`.\npub async fn get_file_third_party(");
        assertContains(page, "\n## get_file_third_party\n");
        assertContains(page, "call [get_file_third_party](FilesFilesApi.md#get_file_third_party).\n");
        assertContains(page, "the fields of `GetFileParams`");
        assertContains(page, "the fields of `ListThirdPartyParams`");
        assertContains(page, "[**models::ThirdPartyFile**](ThirdPartyFile.md)");
    }

    private static final String API_DOCUMENT = (""
            + "{'openapi': '3.1.1', 'info': {'title': 'test', 'version': '1', 'license': {'name': 'AGPL-3.0-only'}}, 'paths': {\n"
            + "  '/portal': {'get': {'operationId': 'authorizeOAuth', 'tags': ['OAuth 2.0 / Client management'],\n"
            + "    'security': [{'cookieAuth': []}, {'asc_auth_key': []}, {'Bearer': []}, {'ApiKeyBearer': []}, {'Basic': []}, {'OAuth2': []}],\n"
            + "    'parameters': [{'name': 'names', 'in': 'query', 'schema': {'type': 'array', 'items': " + STRING + "}},\n"
            + "      {'name': 'types', 'in': 'query', 'schema': {'type': 'array', 'items': {'$ref': '#/components/schemas/Status'}}}],\n"
            + "    'responses': {'200': {'description': 'ok', 'content': {'application/json': {'schema': {'$ref': '#/components/schemas/AiMCPItem'}}}}}}},\n"
            + "  '/clients': {'get': {'operationId': 'clients', 'tags': ['Clients'], 'security': [{'x-signature': []}],\n"
            + "    'responses': {'200': {'description': 'ok'}}}},\n"
            + "  '/open': {'post': {'operationId': 'insert', 'tags': ['Open'],\n"
            + "    'requestBody': {'content': {'multipart/form-data': {'schema': {'type': 'object', 'properties': {\n"
            + "      'insert.file': {'type': 'string', 'format': 'binary'}, 'insert.stream.length': " + NUMBER + "}}}}},\n"
            + "    'responses': {'200': {'description': 'ok'}}}},\n"
            + "  '/clash/{file}': {'post': {'operationId': 'clash', 'tags': ['Open'],\n"
            + "    'parameters': [{'name': 'file', 'in': 'path', 'required': true, 'schema': " + NUMBER + "}],\n"
            + "    'requestBody': {'content': {'multipart/form-data': {'schema': {'type': 'object', 'properties': {\n"
            + "      'insert.file': {'type': 'string', 'format': 'binary'}}}}}},\n"
            + "    'responses': {'200': {'description': 'ok'}}}}},\n"
            + "  'components': {'headers': {'Retry-After': {'description': 'Seconds to wait.', 'schema': " + NUMBER + "}}, 'securitySchemes': {\n"
            + "    'cookieAuth': {'type': 'apiKey', 'in': 'cookie', 'name': 'asc_auth_key', 'description': 'The session.'},\n"
            + "    'asc_auth_key': {'type': 'apiKey', 'in': 'cookie', 'name': 'asc_auth_key'},\n"
            + "    'x-signature': {'type': 'apiKey', 'in': 'cookie', 'name': 'x-signature'},\n"
            + "    'ApiKeyBearer': {'type': 'apiKey', 'in': 'header', 'name': 'ApiKeyBearer'},\n"
            + "    'Bearer': {'type': 'http', 'scheme': 'bearer'}, 'Basic': {'type': 'http', 'scheme': 'basic'},\n"
            + "    'OAuth2': {'type': 'oauth2', 'flows': {'authorizationCode': {'authorizationUrl': 'http://a', 'tokenUrl': 'http://t', 'scopes': {}}}}},\n"
            + "  'schemas': {\n"
            + "    'Status': {'type': 'integer', 'enum': [0, 1, 2, 3], 'x-enum-varnames': ['linked', 'iOSV2', 'new', 'New']},\n"
            + "    'AiMCPItem': {'type': 'object', 'properties': {'codeOAuth': " + STRING + ", 'uiD': " + STRING + ", 'cacheWrite1H': " + NUMBER + ",\n"
            + "      'target': {'oneOf': [{'type': 'integer'}, {'type': 'string'}]}, 'created': {'$ref': '#/components/schemas/ApiDateTime'},\n"
            + "      'inner': {'$ref': '#/components/schemas/AiMCPItem'}, 'tags': {'type': 'array', 'items': " + STRING + "}}},\n"
            + "    'ApiDateTime': {'type': 'object', 'properties': {'utcTime': {'type': 'string', 'format': 'date-time'}}},\n"
            + "    'Entry': {'type': 'object', 'properties': {'title': " + STRING + ", 'kind': " + STRING + ", 'status': {'$ref': '#/components/schemas/Status'},\n"
            + "      'item': {'$ref': '#/components/schemas/AiMCPItem'}, 'created': {'$ref': '#/components/schemas/ApiDateTime'},\n"
            + "      'names': {'type': 'array', 'items': " + STRING + "}},\n"
            + "      'discriminator': {'propertyName': 'kind', 'mapping': {\n"
            + "        'file': '#/components/schemas/FileEntry', 'other': '#/components/schemas/OtherEntry'}}},\n"
            + "    'FileEntry': {'allOf': [{'$ref': '#/components/schemas/Entry'}, {'type': 'object', 'required': ['id'], 'properties': {\n"
            + "      'id': " + NUMBER + ", 'expired': {'type': 'boolean'}, 'size': " + NUMBER + "}}]},\n"
            + "    'OtherEntry': {'allOf': [{'$ref': '#/components/schemas/Entry'}, {'type': 'object', 'properties': {\n"
            + "      'id': {'type': ['null', 'string']}, 'expired': " + STRING + "}}]}}}}\n").replace('\'', '"');

    /** The compiler warns about a variant that begins with a small letter, and the words of a name are to be told apart. */
    public void testNamesReadAsWords() throws Exception {
        Map<String, String> sdk = sdk(API_DOCUMENT);

        assertContains(sdk.get("status.rs"), "pub enum Status {\n    Linked,\n    IOSV2,\n    new,\n    New,\n    Unknown(i64),\n}");
        assertContains(sdk.get("status.rs"), "            0 => Self::Linked,\n");
        assertContains(sdk.get("oauth_2_0_client_management_api.rs"), "pub async fn authorize_oauth(");
        assertContains(sdk.get("ai_mcp_item.rs"), "    #[serde(rename = \"codeOAuth\", skip_serializing_if = \"Option::is_none\")]\n    pub code_oauth:");
        assertContains(sdk.get("ai_mcp_item.rs"), "    pub uid: Option<String>,\n");
        assertContains(sdk.get("ai_mcp_item.rs"), "    pub cache_write_1h: Option<i32>,\n");
    }

    public void testEnumWithoutADescriptionHasNoEmptyComment() throws Exception {
        assertFalse(sdk(API_DOCUMENT).get("status.rs").matches("(?s).*\\n/// *\\n.*"));
    }

    /** All the fields of the form begin with the name of the C# parameter. */
    public void testFormFieldIsNamedWithoutTheSharedPrefix() throws Exception {
        String api = sdk(API_DOCUMENT).get("open_api.rs");

        assertContains(api, "pub struct InsertParams {\n    pub file: Option<FileUpload>,\n    pub stream_length: Option<i32>,\n}");
        assertContains(api, "multipart_form.part(\"insert.file\", ");
        assertContains(api, "multipart_form.text(\"insert.stream.length\", ");
        // The path has a parameter of that name.
        assertContains(api, "pub struct ClashParams {\n    pub insert_file: Option<FileUpload>,\n}");
    }

    /** One header for every kind of token, one cookie for its two schemes, and nothing where the document asks for nothing. */
    public void testRequestCarriesTheCredentialsTheOperationAccepts() throws Exception {
        Map<String, String> sdk = sdk(API_DOCUMENT);
        String configuration = sdk.get("configuration.rs");

        assertContains(sdk.get("oauth_2_0_client_management_api.rs"), "configuration.authorize(req_builder,"
                + " &[Credential::BasicAuth, Credential::AccessToken, Credential::AscAuthKey]);");
        assertContains(sdk.get("clients_api.rs"), "configuration.authorize(req_builder, &[Credential::XSignature]);");
        assertFalse(sdk.get("open_api.rs").contains("authorize("));
        assertFalse(String.join("", sdk.values()).contains("\"ApiKeyBearer\""));

        assertContains(configuration, "    /// The `asc_auth_key` cookie. The session.\n    pub asc_auth_key: Option<String>,\n");
        assertEquals(1, count(configuration, "pub asc_auth_key:"));
        assertContains(configuration, "cookies.push(format!(\"x-signature={value}\"));");
        assertFalse(configuration, configuration.contains("derive(Debug"));
        assertContains(sdk.get("Oauth20ClientManagementApi.md"), "accepts: `basic_auth`, `access_token`, `asc_auth_key`\n");
    }

    public void testKeyInAHeaderStopsTheGenerator() throws Exception {
        String document = API_DOCUMENT.replace("'x-signature': {'type': 'apiKey', 'in': 'cookie'".replace('\'', '"'),
                "'x-signature': {'type': 'apiKey', 'in': 'header'".replace('\'', '"'));
        assertFalse(document.equals(API_DOCUMENT));

        try {
            sdk(document);
        } catch (Exception e) {
            assertContains(String.valueOf(e.getMessage()), "The security scheme x-signature is a key in a header");
            return;
        }
        fail("The key would never be sent.");
    }

    /** A model that is one plain value needs no Box; one that can hold itself does. */
    public void testPlainValueIsNotBoxed() throws Exception {
        String item = sdk(API_DOCUMENT).get("ai_mcp_item.rs");

        assertContains(item, "pub target: Option<models::IntegerOrString>,");
        assertContains(item, "pub created: Option<models::ApiDateTime>,");
        assertContains(item, "pub inner: Option<Box<models::AiMcpItem>>,");
    }

    public void testFieldThatEveryVariantHasIsReadByAMethod() throws Exception {
        String entry = sdk(API_DOCUMENT).get("entry.rs");

        assertContains(entry, "pub fn title(&self) -> Option<&str> {\n        match self {\n"
                + "            Self::FileEntry(value) => value.title.as_deref(),\n"
                + "            Self::OtherEntry(value) => value.title.as_deref(),\n"
                + "            Self::Unknown(_) => None,\n        }\n    }\n");
        assertContains(entry, "pub fn status(&self) -> Option<models::Status> {");
        assertContains(entry, "pub fn created(&self) -> Option<models::ApiDateTime> {");
        assertContains(entry, "pub fn item(&self) -> Option<&models::AiMcpItem> {");
        assertContains(entry, "pub fn names(&self) -> Option<&[String]> {");
        assertContains(entry, "pub fn id(&self) -> Option<models::IntegerOrString> {\n        match self {\n"
                + "            Self::FileEntry(value) => Some(value.id).map(Into::into),\n"
                + "            Self::OtherEntry(value) => value.id.clone().flatten().map(Into::into),\n");
        // Of two types, of one variant, and the one the variant itself stands for.
        assertFalse(entry, entry.contains("fn expired(") || entry.contains("fn size(") || entry.contains("fn kind("));
    }

    public void testDocsLinkOnlyToPagesThatExist() throws Exception {
        Map<String, String> sdk = sdk(API_DOCUMENT);
        String page = sdk.get("Oauth20ClientManagementApi.md");

        assertContains(page, "**params.names** | Option<**Vec<String>**>");
        assertContains(page, "**params.types** | Option<[**Vec<models::Status>**](Status.md)>");
        assertContains(page, "[**models::AiMcpItem**](AiMcpItem.md)");
        assertContains(sdk.get("AiMcpItem.md"), "(AiMcpItem.md)");
        assertContains(sdk.get("Status.md"), "| New | 3 |\n| Unknown(i64) | any other |\n");
        assertContains(sdk.get("Entry.md"), "| title | `Option<&str>` |");
    }

    /** The document names the license of the server. */
    public void testLicenseIsTheOneOfTheSettings() throws Exception {
        assertContains(sdk(API_DOCUMENT).get("Cargo.toml"), "license = \"AGPL-3.0-only\"");
        licenseName = "Apache-2.0";
        try {
            assertContains(sdk(API_DOCUMENT).get("Cargo.toml"), "license = \"Apache-2.0\"");
        } finally {
            licenseName = null;
        }
    }

    public void testPackageHasItsTexts() throws Exception {
        Map<String, String> sdk = sdk(API_DOCUMENT);

        assertContains(sdk.get("LICENSE"), "Apache License");
        assertContains(sdk.get("AUTHORS.md"), "Ascensio System SIA");
        assertContains(sdk.get("CHANGELOG.md"), "\n## ");
        assertFalse(sdk.containsKey("git_push.sh"));
        for (Map.Entry<String, String> file : sdk.entrySet()) {
            if (file.getKey().endsWith(".rs")) {
                assertTrue(file.getKey(), file.getValue().startsWith("// (c) Copyright Ascensio System SIA"));
            }
        }
    }

    /** The document describes the API and names the contact of the support. */
    public void testCargoDescribesTheCrate() throws Exception {
        Map<String, String> sdk = sdk(API_DOCUMENT);
        String cargo = sdk.get("Cargo.toml");

        assertContains(cargo, "authors = [\"Ascensio System SIA <integration@onlyoffice.com>\"]\ndescription = \"A simple Rust SDK");
        assertFalse(cargo, cargo.contains("serde_repr"));
        assertFalse(sdk.get("lib.rs"), sdk.get("lib.rs").contains("serde_repr"));

        Matcher version = Pattern.compile("\nrust-version = \"([\\d.]+)\"\n").matcher(cargo);
        assertTrue(cargo, version.find());
        // An older one is a promise the dependencies do not keep.
        assertEquals("1.85", version.group(1));
        assertContains(sdk.get("README.md"), "needs Rust " + version.group(1) + " or later");
    }

    public void testSampleIsAPackageOfItsOwn() throws Exception {
        Map<String, String> sdk = sdk(API_DOCUMENT);
        String cargo = sdk.get("Cargo.toml");
        String sample = sdk.get("docspace-api-sdk-rust-sample/Cargo.toml");

        Matcher crate = Pattern.compile("^name = \"([^\"]+)\"$", Pattern.MULTILINE).matcher(cargo);
        assertTrue(cargo, crate.find());
        assertContains(sample, "\n" + crate.group(1) + " = { path = \"../..\" }\n");
        assertContains(sample, "\npublish = false\n");
        assertContains(sdk.get("src/main.rs"), "\nuse " + crate.group(1).replace('-', '_') + "::apis::configuration::Configuration;\n");
        // A build of the sample leaves a target folder next to its Cargo.toml.
        assertContains("\n" + sdk.get(".gitignore"), "\ntarget/\n");
    }

    public void testReadmeListsTheOperationsByTheSection() throws Exception {
        String readme = sdk(API_DOCUMENT).get("README.md");

        assertContains(readme, "<summary>OAuth 2.0</summary>");
        assertContains(readme, "<strong>oauth_2_0_client_management_api</strong>");
        assertContains(readme, "<a href=\"docs/Oauth20ClientManagementApi.md#authorize_oauth\"><strong>authorize_oauth</strong></a>");
        assertContains(readme, "\n| `x_signature` | The `x-signature` cookie |\n");
        assertContains(readme, "\n| `Retry-After` | Seconds to wait. |\n");

        // The second function has the same route and summary, and the text above the table names it.
        String thirdParty = sdk(THIRD_PARTY_DOCUMENT).get("README.md");
        assertContains(thirdParty, "#get_file\"");
        assertFalse(thirdParty, thirdParty.contains("#get_file_third_party\""));
    }

    /** {@code Retry-After} and {@code Location} are in the headers only. */
    public void testErrorHasTheHeadersOfTheAnswer() throws Exception {
        Map<String, String> sdk = sdk(ANSWERS_DOCUMENT);

        assertContains(sdk.get("apis/mod.rs"), "    pub headers: reqwest::header::HeaderMap,\n");
        assertContains(sdk.get("answers_api.rs"), "        let headers = resp.headers().clone();\n        let content = resp.text().await?;\n");
        assertContains(sdk.get("answers_api.rs"), "Err(Error::ResponseError(ResponseContent { status, headers, content, entity }))");
    }

    private static final String NUMBER_OR_STRING = "{'type': ['integer', 'string']}";
    private static final String NAMED_NUMBERS = "'type': 'integer', 'enum': [0, 1], 'x-enum-varnames': ['iOSV2', 'kDrive']";
    private static final String ENUMS_DOCUMENT = (""
            + "{'openapi': '3.1.1', 'info': {'title': 'test', 'version': '1'}, 'paths': {\n"
            + call("get", "find", parameter("source", "query", false, REFERENCE + "Source'}"), null, null) + "},\n"
            + "  'components': {'schemas': {'Source': {" + NAMED_NUMBERS + "},\n"
            + "    'Bare': {'type': 'integer', 'enum': [1, 2]},\n"
            + "    'Holder': {'type': 'object', 'properties': {\n"
            + "      'list': {'type': 'array', 'items': {" + NAMED_NUMBERS + "}}, 'one': {'type': ['null', 'integer'], 'enum': [0, 1],\n"
            + "        'x-enum-varnames': ['Off', 'On']},\n"
            + "      'fixed': {'type': 'integer', 'enum': [7], 'x-enum-varnames': ['Seven']}, 'word': {'type': 'string', 'enum': ['a', 'b']}}}}}}\n")
            .replace('\'', '"');

    /** The server writes some of the enums that the document describes as numbers as names, and its names are not the ones of Rust. */
    public void testNumericEnumIsReadFromTheNamesOfTheServer() throws Exception {
        Map<String, String> sdk = sdk(ENUMS_DOCUMENT);
        String source = sdk.get("source.rs");
        String holder = sdk.get("holder.rs");
        String names = "|name| match name {\n"
                + "                \"iOSV2\" => Some(Self::IOSV2),\n"
                + "                \"kDrive\" => Some(Self::KDrive),\n"
                + "                _ => None,\n"
                + "            },\n";

        assertContains(sdk.get("lib.rs"), "mod numeric_enum;");
        assertContains(sdk.get("numeric_enum.rs"), "fn visit_str<");
        assertContains(source, "crate::numeric_enum::deserialize(\n            deserializer,\n            \"Source\",\n"
                + "            |number| Some(Self::from(number)),\n            " + names);
        assertContains(holder, "\"List\",\n            |number| Some(Self::from(number)),\n            " + names);
        assertContains(holder, "                \"On\" => Some(Self::On),\n");
        assertContains(sdk.get("bare.rs"), "|number| Some(Self::from(number)),\n            |_| None,\n");
        assertContains(sdk.get("Source.md"), "from its name");
        // It is still written as the number, and an enum of strings has nothing to choose from.
        assertContains(source, "self.value().serialize(serializer)");
        assertContains(holder, "crate::string_enum::deserialize(deserializer).map(Self::from)");
    }

    /** The derive of the base templates needs a crate that Cargo.toml does not have. */
    public void testNumericEnumOfOneValueStaysStrict() throws Exception {
        Map<String, String> sdk = sdk(ENUMS_DOCUMENT);
        String holder = sdk.get("holder.rs");

        assertFalse(enumText(holder, "Fixed"), enumText(holder, "Fixed").contains("Unknown"));
        assertContains(holder, "            \"Fixed\",\n            |number| match number {\n                7 => Some(Self::Seven),\n"
                + "                _ => None,\n            },\n            |name| match name {\n                \"Seven\" => Some(Self::Seven),\n");
        for (String file : sdk.values()) {
            assertFalse(file, file.contains("serde_repr"));
        }
    }

    private static final String TEXT_OR_NULL = "{'type': ['null', 'string']}";
    private static final String INHERITED_DOCUMENT = ("{'openapi': '3.1.1', 'info': {'title': 'test', 'version': '1'}, 'paths': {},\n"
            + "  'components': {'schemas': {\n"
            + "    'Base': {'type': 'object', 'required': ['name', 'title', 'features'], 'properties': {\n"
            + "      'name': " + TEXT_OR_NULL + ", 'title': " + STRING + ", 'secret': " + TEXT_OR_NULL + ", 'plain': " + STRING + ",\n"
            + "      'date': {'type': ['null', 'string'], 'format': 'date-time'}, 'features': {'type': ['null', 'array'], 'items': " + STRING + "},\n"
            + "      'owner': {'anyOf': [" + REFERENCE + "User'}, {'type': 'null'}]}, 'type': {'type': ['null', 'string'], 'enum': ['a', 'b']},\n"
            + "      'locale': {'type': ['null', 'object'], 'additionalProperties': " + TEXT_OR_NULL + "}}},\n"
            + "    'Child': {'allOf': [" + REFERENCE + "Base'}, {'type': 'object', 'required': ['own'], 'properties': {'own': " + TEXT_OR_NULL + "}}]},\n"
            + "    'Grandchild': {'allOf': [" + REFERENCE + "Child'}, {'type': 'object', 'properties': {'last': " + STRING + "}}]},\n"
            + "    'Other': {'type': 'object', 'properties': {'type': {'type': ['null', 'string'], 'enum': ['c']}}},\n"
            + "    'Both': {'allOf': [" + REFERENCE + "Base'}, " + REFERENCE + "Other'}]},\n"
            + "    'User': {'type': 'object', 'properties': {'name': " + STRING + "}}}}}\n")
            .replace('\'', '"');

    /** The base class copies the fields of a parent through JSON that has no mark for null, so an answer without such a field failed. */
    public void testInheritedFieldAllowsNullWhereTheParentDoes() throws Exception {
        Map<String, String> sdk = sdk(INHERITED_DOCUMENT);

        for (String file : new String[] {"base.rs", "child.rs", "grandchild.rs"}) {
            String model = sdk.get(file);

            assertContains(model, "#[serde(rename = \"name\", default, deserialize_with = \"Option::deserialize\")]\n    pub name: Option<String>,");
            assertContains(model, "    pub title: String,\n");
            assertContains(model, "    pub secret: Option<Option<String>>,\n");
            assertContains(model, "    pub plain: Option<String>,\n");
            assertContains(model, "    pub date: Option<Option<chrono::DateTime<chrono::FixedOffset>>>,\n");
            assertContains(model, "    pub features: Option<Vec<String>>,\n");
            assertContains(model, "    pub owner: Option<Option<Box<models::User>>>,\n");
            assertContains(model, "    pub r#type: Option<Option<Type>>,\n");
            assertContains(model, "    pub locale: Option<Option<std::collections::HashMap<String, Option<String>>>>,\n");
        }
        assertContains(sdk.get("child.rs"), "    pub own: Option<String>,\n");
        assertContains(sdk.get("grandchild.rs"), "    pub own: Option<String>,\n");
    }

    /** The values of both parents, which the base class puts together in a copy of the field. */
    public void testFieldOfTwoParentsKeepsTheValuesOfBoth() throws Exception {
        String both = sdk(INHERITED_DOCUMENT).get("both.rs");

        assertContains(enumText(both, "Type"), "    A,\n    B,\n    C,\n");
        assertContains(both, "    pub name: Option<String>,\n");
        assertContains(both, "    pub r#type: Option<Option<Type>>,\n");
    }

    /** The answers of the operation after the stream were not looked at. */
    public void testStreamKnowsTheErrorsThatFollowIt() throws Exception {
        String api = sdk(ANSWERS_DOCUMENT).get("answers_api.rs");
        String lines = api.substring(api.indexOf("impl LinesError {"), api.indexOf("impl NameError {"));

        assertContains(lines, "            413 => Some(Self::Status413(content.to_owned())),\n");
        assertEquals(api, 1, count(api, "/// About lines. Returns the response with its body unread"));
        assertEquals(api, 2, count(api, "Returns the response with its body unread"));
    }

    private static final String NUMBERS_OR_STRINGS_DOCUMENT = (""
            + "{'openapi': '3.1.1', 'info': {'title': 'test', 'version': '1'}, 'paths': {\n"
            + "  '/ids/{id}': {'post': {'operationId': 'ids', 'tags': ['Calls'], 'parameters': [\n"
            + parameter("id", "path", true, NUMBER_OR_STRING) + ", " + parameter("near", "query", false, NUMBER_OR_STRING) + ", "
            + parameter("from", "query", true, NUMBER_OR_STRING) + ", " + parameter("X-Id", "header", false, NUMBER_OR_STRING) + ", "
            + parameter("list", "query", false, "{'type': 'array', 'items': " + NUMBER_OR_STRING + "}") + "],\n"
            + "    'requestBody': {'content': {'application/json': {'schema': " + NUMBER_OR_STRING + "}}},\n"
            + "    'responses': {" + response("200", "application/json", NUMBER_OR_STRING) + ", "
            + response("409", "application/json", "{'type': 'array', 'items': " + NUMBER_OR_STRING + "}") + "}}},\n"
            + call("post", "form", "", "multipart/form-data", "{'type': 'object', 'properties': {'id': " + NUMBER_OR_STRING + "}}") + "},\n"
            + "  'components': {'schemas': {'Holder': {'type': 'object', 'properties': {\n"
            + "    'list': {'type': 'array', 'items': " + NUMBER_OR_STRING + "},\n"
            + "    'nested': {'type': 'array', 'items': {'type': 'array', 'items': " + NUMBER_OR_STRING + "}},\n"
            + "    'map': {'type': 'object', 'additionalProperties': " + NUMBER_OR_STRING + "},\n"
            + "    'maybe': {'type': ['null', 'integer', 'string']},\n"
            + "    'maybes': {'type': 'array', 'items': {'type': ['null', 'integer', 'string']}},\n"
            + "    'uuid': {'oneOf': [{'type': 'integer'}, {'type': 'string', 'format': 'uuid'}]}}}}}}\n")
            .replace('\'', '"');

    /** The base class gives an integer without a format 32 bits in such a place, and leaves the model out of the crate in others. */
    public void testNumberOrStringIsTheSameModelInEveryPlace() throws Exception {
        Map<String, String> sdk = sdk(NUMBERS_OR_STRINGS_DOCUMENT);
        String holder = sdk.get("holder.rs");
        String api = sdk.get("calls_api.rs");

        assertContains(holder, "    pub list: Option<Vec<models::IntegerOrString>>,\n");
        assertContains(holder, "    pub nested: Option<Vec<Vec<models::IntegerOrString>>>,\n");
        assertContains(holder, "    pub map: Option<std::collections::HashMap<String, models::IntegerOrString>>,\n");
        assertContains(holder, "    pub maybe: Option<Option<models::IntegerOrString>>,\n");
        assertContains(holder, "    pub maybes: Option<Vec<Option<models::IntegerOrString>>>,\n");
        assertContains(holder, "    pub uuid: Option<Box<models::HolderUuid>>,\n");
        assertContains(api, "id: models::IntegerOrString, from: models::IntegerOrString, ");
        assertContains(api, "Option<models::IntegerOrString>, params: IdsParams) -> Result<models::IntegerOrString, Error<IdsError>> {");
        assertContains(api, "    pub near: Option<models::IntegerOrString>,\n");
        assertContains(api, "    pub list: Option<Vec<models::IntegerOrString>>,\n");
        assertContains(api, "    Status409(Vec<models::IntegerOrString>),\n");
        assertEquals("[CallsApi.md, Holder.md, HolderUuid.md, IntegerOrString.md]",
                sdk.keySet().stream().filter(name -> name.matches("[A-Z][a-z]\\w+\\.md")).collect(Collectors.toList()).toString());
    }

    /** JSON puts a string into quotes, which would become a part of the value in an address, a header or a form. */
    public void testNumberOrStringOutsideOfJsonIsPlainText() throws Exception {
        Map<String, String> sdk = sdk(NUMBERS_OR_STRINGS_DOCUMENT);
        String api = sdk.get("calls_api.rs");

        assertContains(sdk.get("integer_or_string.rs"), "impl std::fmt::Display for IntegerOrString {");
        assertContains(api, "id=crate::apis::urlencode(p_path_id.to_string()));");
        assertContains(api, "(\"near\", &param_value.to_string())");
        assertContains(api, "(\"from\", &p_query_from.to_string())");
        assertContains(api, "header(\"X-Id\", param_value.to_string())");
        assertContains(api, "multipart_form.text(\"id\", param_value.to_string())");
        assertFalse(api, api.contains("serde_json::to_string("));
    }

    /** A page of a proxy, for example, is only of use with its status and its text. */
    public void testAnswerThatCannotBeReadKeepsItsBody() throws Exception {
        Map<String, String> sdk = sdk(ANSWERS_DOCUMENT);
        String mod = sdk.get("apis/mod.rs");
        String api = sdk.get("answers_api.rs");

        assertContains(mod, "pub struct DecodeError {\n    pub status: reqwest::StatusCode,\n    pub headers: reqwest::header::HeaderMap,\n");
        assertContains(mod, "    Decode(Box<DecodeError>),\n");
        assertContains(api, "            ContentType::Json => serde_json::from_str(&content),\n");
        assertContains(api, "        answer.map_err(|source| Error::Decode(Box::new(DecodeError { status, headers, content, source })))\n");
        // Every reason goes through that line.
        assertFalse(api, api.contains("Error::from("));
        assertFalse(api, api.contains("map_err(Error::from)"));
        assertContains(sdk.get("README.md"), "- `Error::Decode` is ");
    }

    public void testSampleNamesTheReasonOfAnError() throws Exception {
        assertContains(sdk(ANSWERS_DOCUMENT).get("src/main.rs"), "error.source()");
        assertContains(sdk(ANSWERS_DOCUMENT).get("README.md"), "reason.source()");
    }

    /** {@code https://user:password@host} is an address too. */
    public void testAddressIsPrintedWithoutThePassword() throws Exception {
        Map<String, String> sdk = sdk(ANSWERS_DOCUMENT);

        assertContains(sdk.get("configuration.rs"), "output.field(\"base_path\", &without_credentials(&self.base_path))");
        assertContains(sdk.get("apis/mod.rs"), "url.set_password(None)");
        // A password may have an @ of its own, so the last one ends it.
        assertContains(sdk.get("configuration.rs"), "match address.rsplit_once('@') {");
    }

    /** A password and a token of a query were in the text of an error of the connection. */
    public void testAddressOfAnErrorHasNoQuery() throws Exception {
        String mod = sdk(ANSWERS_DOCUMENT).get("apis/mod.rs");
        String conversion = mod.substring(mod.indexOf("From<reqwest::Error> for Error<T> {"), mod.indexOf("From<serde_json::Error> for Error<T> {"));

        assertContains(conversion, "url.set_query(None);\n                url.set_fragment(None);\n");
        assertContains(sdk(ANSWERS_DOCUMENT).get("README.md"), "has the address without its query");
    }

    /** The marks that keep the value of a cookie out of the logs, and a credential out of an operation that does not take it. */
    public void testCredentialIsSentOnlyWhereItBelongs() throws Exception {
        String configuration = sdk(API_DOCUMENT).get("configuration.rs");

        assertContains(configuration, "                value.set_sensitive(true);\n                request.header(reqwest::header::COOKIE, value)\n");
        assertContains(configuration, "let accepts = |credential| accepted.contains(&credential);\n");
        assertContains(configuration, "self.access_token.as_ref().filter(|_| accepts(Credential::AccessToken))");
        assertContains(configuration, "self.asc_auth_key.as_ref().filter(|_| accepts(Credential::AscAuthKey))");
        assertContains(configuration, "self.x_signature.as_ref().filter(|_| accepts(Credential::XSignature))");
    }

    /** JSON gives a number that is not negative as unsigned. */
    public void testNumericEnumReadsUnsignedNumbers() throws Exception {
        assertContains(sdk(ENUMS_DOCUMENT).get("numeric_enum.rs"), ""
                + "    fn visit_u64<E: Error>(self, value: u64) -> Result<T, E> {\n        match i64::try_from(value) {\n"
                + "            Ok(value) => self.visit_i64(value),\n");
    }

    /** The server writes the role of an invitation link as a number, and the document describes the enum as strings. */
    public void testEnumOfStringsReadsANumber() throws Exception {
        Map<String, String> sdk = sdk(TYPES_DOCUMENT);
        String reader = sdk.get("string_enum.rs");

        assertContains(sdk.get("lib.rs"), "mod string_enum;");
        assertContains(reader, "deserializer.deserialize_any(StringEnum)");
        for (String type : new String[] {"i64", "u64"}) {
            assertContains(reader, "fn visit_" + type + "<E: Error>(self, value: " + type + ") -> Result<String, E> {\n        Ok(value.to_string())\n");
        }
        assertContains(reader, "fn visit_str<E: Error>(self, value: &str) -> Result<String, E> {\n        Ok(value.to_owned())\n");
        assertContains(reader, "fn visit_string<E: Error>(self, value: String) -> Result<String, E> {\n        Ok(value)\n");
        assertFalse(reader, reader.contains("visit_bool") || reader.contains("visit_f64"));
        for (String file : new String[] {"kind.rs", "holder.rs"}) {
            assertContains(sdk.get(file), "crate::string_enum::deserialize(deserializer).map(Self::from)");
            assertContains(sdk.get(file), "/// and sent back as a string, 4 as `Unknown(\"4\")`. ");
        }
        assertFalse(sdk.get("flags.rs"), sdk.get("flags.rs").contains("sent back as a string"));
        assertContains(sdk.get("Kind.md"), "kept and sent back as a string.");
        assertContains(sdk.get("Flags.md"), "has no name here, and is sent back as it came.");
    }

    /** The enum would take the number before the variant for it is tried. */
    public void testNumberBesideAnEnumOfStringsStaysANumber() throws Exception {
        String document = UNIONS_DOCUMENT.replace("\"AiProvider\": {\"anyOf\": [{\"$ref\": \"#/components/schemas/AiBuiltinProvider\"}, {\"type\": \"string\"}]}",
                "\"AiProvider\": {\"anyOf\": [{\"$ref\": \"#/components/schemas/AiBuiltinProvider\"}, {\"type\": \"integer\"}]}");
        assertFalse(document.equals(UNIONS_DOCUMENT));
        String provider = sdk(document).get("ai_provider.rs");

        assertContains(provider, "read: |value| match value.as_str() {\n                    Some(text) => Ok(Self::Builtin(text.into())),\n");
        assertContains(provider, "read: |value| Deserialize::deserialize(value).map(Self::Integer),\n");
    }

    /** The next variant read such a value and lost the fields it does not know: a group became a user without a name. */
    public void testErrorOfTheOnlyBestVariantIsTheAnswer() throws Exception {
        assertContains(sdk(UNIONS_DOCUMENT).get("one_of.rs"), ""
                + "    if candidates.len() > 1 && known(candidates[0]) > known(candidates[1]) {\n        candidates.truncate(1);\n    }\n");
    }

    /** The table of the operations has more of them with the ids in the body than with an id in the path. */
    public void testReadmeSaysWhereAStringIdGoes() throws Exception {
        String readme = sdk(API_DOCUMENT).get("README.md");

        assertContains(readme, "The operations that take one in the path have a second function");
        assertContains(readme, "`IntegerOrString`");
    }

    /** The generator wraps what stops it, so the reason is looked for in the causes too. */
    private static void assertStops(String document, String reason) throws Exception {
        String messages = "";
        try {
            sdk(document);
        } catch (Exception e) {
            for (Throwable cause = e; cause != null; cause = cause.getCause()) {
                messages += cause.getMessage() + "\n";
            }
        }
        assertContains(messages, reason);
    }

    /** API_DOCUMENT with another scheme in the place of Basic. */
    private static String withScheme(String scheme) {
        String basic = "{'type': 'http', 'scheme': 'basic'}".replace('\'', '"');
        assertEquals(1, count(API_DOCUMENT, basic));

        return API_DOCUMENT.replace(basic, scheme.replace('\'', '"'));
    }

    /** The request went out with a token the scheme does not take, or without any credential. */
    public void testUnknownSecuritySchemeStopsTheGenerator() throws Exception {
        assertStops(withScheme("{'type': 'http', 'scheme': 'digest'}"), "The security scheme Basic is http digest,");
        assertStops(withScheme("{'type': 'http', 'scheme': 'signature'}"), "The security scheme Basic is http signature,");
        assertStops(withScheme("{'type': 'mutualTLS'}"), "The security scheme Basic is mutualTLS,");
        assertStops(API_DOCUMENT.replace("\"security\": [{\"x-signature\"", "\"security\": [{\"x-other\""),
                "The security scheme x-other of the operation clients is not described");
    }

    public void testOpenIdIsAToken() throws Exception {
        String document = withScheme("{'type': 'openIdConnect', 'openIdConnectUrl': 'http://o'}");

        assertContains(sdk(document).get("oauth_2_0_client_management_api.rs"),
                "authorize(req_builder, &[Credential::AccessToken, Credential::AscAuthKey]);");
    }

    private static final String DATE = "{'type': 'string', 'format': 'date-time'}";
    private static final String DATE_ARRAY = "{'type': 'array', 'items': " + DATE + "}";
    private static final String API_DATE = REFERENCE + "ApiDateTime'}";

    private static String parameters(String paths) {
        return ("{'openapi': '3.1.1', 'info': {'title': 'test', 'version': '1'}, 'paths': {\n" + paths + "},\n"
                + "  'components': {'schemas': {'ApiDateTime': {'type': 'object', 'properties': {'utcTime': " + DATE + "}},\n"
                + "    'Filter': {'type': 'object', 'properties': {'name': " + STRING + "}}}}}\n").replace('\'', '"');
    }

    /** What chrono prints on its own, a space before the offset, is not a date for the server. */
    public void testDateIsWrittenTheSameWayInEveryPlaceOfARequest() throws Exception {
        String form = "{'type': 'object', 'required': ['must'], 'properties': {'must': " + DATE + ", 'may': " + DATE + "}}";
        String api = sdk(parameters(""
                + "'/at/{day}': {'get': {'operationId': 'at', 'tags': ['Calls'], 'parameters': ["
                + parameter("day", "path", true, DATE) + ", " + parameter("X-Since", "header", false, DATE) + ", "
                + parameter("days", "query", false, DATE_ARRAY) + ", " + parameter("all", "query", true, DATE_ARRAY) + ", "
                + parameter("null", "query", true, "{'type': ['null', 'string'], 'format': 'date-time'}")
                + "], 'responses': {'200': {'description': 'ok'}}}},\n"
                + call("post", "part", "", "multipart/form-data", form) + ",\n"
                + call("post", "coded", "", "application/x-www-form-urlencoded", form) + ",\n"
                + call("post", "body", "", "application/json", DATE))).get("calls_api.rs");

        for (String line : new String[] {"path_day = %sday)", "header_x_since = %sparams.x_since)", "query_days = %sparams.days)",
            "query_all = %sall)", "query_null = %snull)", "form_must = %smust)", "form_may = %sparams.may)"}) {
            assertContains(api, "    let p_" + String.format(line, "crate::date_time::Dates::text(&") + ";\n");
        }
        assertEquals(api, 2, count(api, "let p_form_must = crate::"));
        // JSON has a format of its own.
        assertContains(api, "let p_body_body = body;\n");
    }

    public void testApiDateTimeOfAParameterHasNoQuotes() throws Exception {
        String api = sdk(parameters(call("get", "log", parameter("from", "query", false, API_DATE) + ", " + parameter("since", "query", true, API_DATE)
                + ", " + parameter("days", "query", false, "{'type': 'array', 'items': " + API_DATE + "}"), null, null))).get("calls_api.rs");

        assertContains(api, "    pub from: Option<models::ApiDateTime>,\n    pub days: Option<Vec<models::ApiDateTime>>,\n");
        assertContains(api, "(\"from\", &param_value.to_string())");
        assertContains(api, "(\"since\", &p_query_since.to_string())");
        assertContains(api, "(\"days\".to_owned(), p.to_string())");
        assertFalse(api, api.contains("serde_json::to_string("));
    }

    /** The names of the object went into the query without the name of the parameter. */
    public void testDeepObjectHasTheNameOfTheParameterWhetherExplodedOrNot() throws Exception {
        for (String explode : new String[] {"", ", 'explode': true", ", 'explode': false"}) {
            String filter = parameter("filter", "query", false, REFERENCE + "Filter'}").replace("'in':", "'style': 'deepObject'" + explode + ", 'in':");

            assertContains(sdk(parameters(call("get", "find", filter, null, null))).get("calls_api.rs"),
                    "let params = crate::apis::parse_deep_object(\"filter\", &serde_json::to_value(param_value)?);\n"
                    + "        req_builder = req_builder.query(&params);\n");
        }
    }

    private static final String FILTER = REFERENCE + "Filter'}";
    private static final String MAP = "{'type': 'object', 'additionalProperties': " + STRING + "}";
    private static final String INLINE_ENUM = "{'type': 'string', 'enum': ['a', 'b']}";
    private static final String BYTES = "{'type': 'string', 'format': 'byte'}";
    private static final String MULTIPART = "multipart/form-data";
    private static final String CODED = "application/x-www-form-urlencoded";

    private static String arrayOf(String schema) {
        return "{'type': 'array', 'items': " + schema + "}";
    }

    private static String orNull(String schema) {
        return "{'anyOf': [" + schema + ", {'type': 'null'}]}";
    }

    private static String withStyle(String style, String parameter) {
        return parameter.replace("'in':", "'style': '" + style + "', 'in':");
    }

    private static String get(String parameter) {
        String path = parameter.contains("'in': 'path'") ? "'/find/{value}'" : "'/find'";

        return parameters(path + ": {'get': {'operationId': 'find', 'tags': ['Calls'], 'parameters': [" + parameter
                + "], 'responses': {'200': {'description': 'ok'}}}}");
    }

    private static String form(String type, boolean required, String schema) {
        return parameters(call("post", "find", "", type, "{'type': 'object', " + (required ? "'required': ['value'], " : "")
                + "'properties': {'value': " + schema + "}}"));
    }

    private static void assertCannotWrite(String place, String document) throws Exception {
        assertStops(document, "The parameter value of the operation find is " + place + ", which api.mustache cannot write.");
    }

    /**
     * The code of such a parameter does not compile, panics in a call, or sends the request without the value or with one the
     * server cannot read. The last two are seen by nobody but the server.
     */
    public void testParameterThatCannotBeWrittenStopsTheGenerator() throws Exception {
        assertCannotWrite("sent in a cookie", get(parameter("value", "cookie", false, STRING)));
        assertCannotWrite("described by a media type",
                get("{'name': 'value', 'in': 'query', 'content': {'application/json': {'schema': " + STRING + "}}}"));
        assertCannotWrite("in the style label", get(withStyle("label", parameter("value", "path", true, STRING))));
        for (String style : new String[] {"spaceDelimited", "pipeDelimited"}) {
            assertCannotWrite("in the style " + style, get(withStyle(style, parameter("value", "query", false, arrayOf(STRING)))));
        }

        for (String object : new String[] {FILTER, MAP, "{'type': 'object'}", "{}"}) {
            for (boolean required : new boolean[] {false, true}) {
                assertCannotWrite("an object in a query without the style deepObject", get(parameter("value", "query", required, object)));
                assertCannotWrite("an array in a query of something else than plain values", get(parameter("value", "query", required, arrayOf(object))));
                assertCannotWrite("an object in a header", get(parameter("value", "header", required, object)));
                assertCannotWrite("an array in a header of something else than strings and dates", get(parameter("value", "header", required, arrayOf(object))));
                for (String type : new String[] {MULTIPART, CODED}) {
                    assertCannotWrite("an object in a form", form(type, required, object));
                    assertCannotWrite("an array in a form", form(type, required, arrayOf(object)));
                }
            }
            assertCannotWrite("an array or an object in a path", get(parameter("value", "path", true, object)));
            assertCannotWrite("a required object in the style deepObject", get(withStyle("deepObject", parameter("value", "query", true, object))));
        }

        assertCannotWrite("in the style deepObject without being an object", get(withStyle("deepObject", parameter("value", "query", false, STRING))));
        assertCannotWrite("in the style deepObject without being an object", get(withStyle("deepObject", parameter("value", "query", false, arrayOf(STRING)))));
        assertCannotWrite("an object in a query without the style deepObject", get(parameter("value", "query", false, FILE)));
        assertCannotWrite("an array in a query of something else than plain values", get(parameter("value", "query", false, arrayOf(arrayOf(STRING)))));
        assertCannotWrite("a required array in a query that may be null", get(parameter("value", "query", true, orNull(arrayOf(STRING)))));
        assertCannotWrite("an array or an object in a path", get(parameter("value", "path", true, arrayOf(STRING))));
        assertCannotWrite("an array or an object in a path", get(parameter("value", "path", true, FILE)));
        assertCannotWrite("a part of a path that may be null", get(parameter("value", "path", true, orNull(STRING))));
        assertCannotWrite("a string in a path in a format that is not encoded there", get(parameter("value", "path", true, BYTES)));
        assertCannotWrite("an array in a header of something else than strings and dates", get(parameter("value", "header", false, arrayOf(NUMBER))));

        for (String type : new String[] {MULTIPART, CODED}) {
            assertCannotWrite("an array in a form", form(type, false, arrayOf(STRING)));
        }
        for (boolean required : new boolean[] {false, true}) {
            assertCannotWrite("a file in a form that is not multipart/form-data", form(CODED, required, FILE));
            assertCannotWrite("a file in a form that is not multipart/form-data", form(CODED, required, arrayOf(FILE)));
        }
        assertCannotWrite("a required file that may be null", form(MULTIPART, true, "{'type': ['null', 'string'], 'format': 'binary'}"));
        assertCannotWrite("a required value that may be null in a form that is not multipart/form-data", form(CODED, true, "{'type': ['null', 'string']}"));
        for (String type : new String[] {"text/plain", "application/xml", "application/json-patch+json", "application/problem+json", "text/json",
            "application/vnd.api+json"}) {
            assertStops(parameters(call("post", "find", "", type, STRING)),
                    "The parameter body of the operation find is a body without the media type application/json, which api.mustache cannot write.");
        }
        String file = parameters(call("post", "find", "", "application/octet-stream", "{'type': ['null', 'string'], 'format': 'binary'}"));
        assertStops(file.replace("\"requestBody\": {", "\"requestBody\": {\"required\": true, "),
                "The parameter body of the operation find is a required file that may be null, which api.mustache cannot write.");
        for (String type : new String[] {"application/octet-stream", "application/json"}) {
            assertStops(parameters(call("post", "find", "", type, arrayOf(FILE))), " of the operation find is a body of several files, which api.mustache cannot write.");
        }
    }

    /** What the check must let through: each of these was compiled and sent. */
    public void testParameterThatCanBeWrittenDoesNotStopTheGenerator() throws Exception {
        String[] plain = {STRING, "{'type': 'string', 'format': 'uuid'}", "{'type': 'boolean'}", NUMBER, "{'type': 'integer'}", "{'type': 'number'}", DATE,
            "{'type': 'string', 'format': 'date'}", API_DATE, NUMBER_OR_STRING, INLINE_ENUM, "{'type': 'integer', 'enum': [1, 2]}"};
        StringBuilder query = new StringBuilder(withStyle("deepObject", parameter("model", "query", false, FILTER)) + ", "
                + withStyle("deepObject", parameter("map", "query", false, MAP)) + ", " + parameter("bytes", "query", false, BYTES) + ", "
                + withStyle("deepObject", parameter("modelOrNull", "query", true,
                "{'type': ['null', 'object'], 'properties': {'name': " + STRING + "}}")));
        StringBuilder headers = new StringBuilder(parameter("X-Texts", "header", false, arrayOf(STRING)) + ", " + parameter("X-Dates", "header", true, arrayOf(DATE)));
        StringBuilder path = new StringBuilder();
        StringBuilder names = new StringBuilder();
        StringBuilder fields = new StringBuilder("'bytes': " + BYTES);
        for (int i = 0; i < plain.length; i++) {
            for (boolean required : new boolean[] {false, true}) {
                String name = "p" + i + required;
                query.append(", ").append(parameter(name, "query", required, plain[i]));
                query.append(", ").append(parameter("list" + name, "query", required, arrayOf(plain[i])));
                headers.append(", ").append(parameter("X-" + name, "header", required, plain[i]));
                fields.append(", '").append(name).append("': ").append(plain[i]);
            }
            path.append(i == 0 ? "" : ", ").append(parameter("p" + i, "path", true, plain[i]));
            names.append("/{p").append(i).append("}");
        }
        String required = "'required': [" + IntStream.range(0, plain.length).mapToObj(i -> "'p" + i + "true'").collect(Collectors.joining(", ")) + "]";
        String files = ", 'file': " + FILE + ", 'files': " + arrayOf(FILE);

        String api = sdk(parameters(call("get", "query", query.toString(), null, null) + ",\n" + call("get", "header", headers.toString(), null, null) + ",\n"
                + "'/path" + names + "': {'get': {'operationId': 'path', 'tags': ['Calls'], 'parameters': [" + path + "], 'responses': {'200': {'description': 'ok'}}}},\n"
                + call("post", "multi", "", MULTIPART, "{'type': 'object', " + required + ", 'properties': {" + fields + files + "}}") + ",\n"
                + call("post", "coded", "", CODED, "{'type': 'object', " + required + ", 'properties': {" + fields + "}}") + ",\n"
                + call("post", "file", "", "application/octet-stream", FILE) + ",\n"
                + call("post", "json", "", "application/json", MAP))).get("calls_api.rs");

        assertFalse(api, api.contains("unimplemented!("));
        assertEquals(api, 7, count(api, "pub async fn "));
    }

    /** The body goes as application/json, so that type is enough, whatever stands beside it. */
    public void testBodyInJsonDoesNotStopTheGenerator() throws Exception {
        String schema = "': {'schema': " + STRING + "}, '";
        String[] types = {"application/json", "application/json; charset=utf-8", "Application/JSON", "*/*",
            String.join(schema, "application/json", "application/xml", "text/xml", "application/*+xml"),
            String.join(schema, "application/xml", "text/xml", "application/*+xml", "application/json")};

        for (String type : types) {
            assertContains(sdk(parameters(call("post", "find", "", type, STRING))).get("calls_api.rs"), "req_builder = req_builder.json(&");
        }
    }

    /** The number of cells of a row of a table: a separator is a pipe that is not escaped. A row can have one at each of its ends. */
    private static int cells(String row) {
        int separators = row.split("(?<!\\\\)\\|", -1).length - 1;

        return row.startsWith("|") ? separators - 1 : separators + 1;
    }

    /** A pipe in a text of the document ended the cell, and the rest of the row moved to the next one. */
    public void testPipeInATextStaysInItsCell() throws Exception {
        String text = "'summary': 'a | b', 'description': 'a | b'";
        Map<String, String> sdk = sdk(("{'openapi': '3.1.1', 'info': {'title': 'test', 'version': '1'}, 'paths': {\n"
                + "  '/find': {'get': {'operationId': 'find', 'tags': ['Calls'], " + text + ", 'parameters': [\n"
                + "    {'name': 'kind', 'in': 'query', 'description': 'file | image', 'schema': {'type': 'string', 'enum': ['x|y', 'z'], 'default': 'x|y'}}],\n"
                + "    'responses': {'200': {'description': 'ok'}}}}},\n"
                + "  'components': {'headers': {'Retry-After': {'description': 'a | b', 'schema': " + NUMBER + "}},\n"
                + "  'securitySchemes': {'key': {'type': 'apiKey', 'in': 'cookie', 'name': 'key', 'description': 'a | b'}},\n"
                + "  'schemas': {\n"
                + "    'Attachment': {'type': 'object', 'properties': {'kind': {'type': 'string', 'description': 'file | image.', 'enum': ['x|y', 'z'], 'default': 'x|y'}}},\n"
                + "    'Kind': {'type': 'string', 'enum': ['x|y', 'z']},\n"
                + "    'Any': {'oneOf': [{'type': 'string', 'description': 'a | b'}, {'type': 'boolean'}]},\n"
                + "    'Entry': {'type': 'object', 'properties': {'kind': " + STRING + ", 'title': {'type': 'string', 'description': 'a | b'}},\n"
                + "      'discriminator': {'propertyName': 'kind', 'mapping': {'f|g': '#/components/schemas/FileEntry'}}},\n"
                + "    'FileEntry': {'allOf': [" + REFERENCE + "Entry'}]}}}}\n").replace('\'', '"'));

        int rows = 0;
        for (Map.Entry<String, String> file : sdk.entrySet()) {
            int cells = 0;
            for (String line : file.getKey().endsWith(".md") ? file.getValue().split("\n") : new String[0]) {
                if (line.matches("\\|?[- ]*-[- |]*\\|[- |]*")) {
                    cells = cells(line);
                } else if (!line.contains("|")) {
                    cells = 0;
                } else if (cells > 0) {
                    assertEquals(file.getKey() + ": " + line, cells, cells(line));
                    rows++;
                }
            }
        }
        assertTrue(rows + " rows", rows >= 15);
        assertContains(sdk.get("Attachment.md"), "file \\| image. (enum: x\\|y, z)");
        assertContains(sdk.get("Kind.md"), "| x\\|y |\n");
        assertContains(sdk.get("Entry.md"), "| f\\|g |");
        assertContains(sdk.get("README.md"), "\n| `Retry-After` | a \\| b |\n");
        assertContains(sdk.get("README.md"), "The `key` cookie. a \\| b |\n");
        // A comment is not a table.
        assertContains(sdk.get("attachment.rs"), "    /// file | image.\n");
    }

    /** The limits are a setting of the installation, off in the default one. */
    public void testReadmePromisesNoRateLimits() throws Exception {
        String limits = sdk(API_DOCUMENT).get("README.md");
        limits = limits.substring(limits.indexOf("## Rate Limiting"), limits.indexOf("### Documentation for API Endpoints"));

        assertContains(limits, "A portal may limit the requests");
        assertFalse(limits, limits.contains("The portal limits"));
    }

    /** The order in which the variants are tried, and what leaves one out: the first that fits is not always the right one. */
    public void testVariantIsChosenByItsConstantsAndByTheNumberOfItsFields() throws Exception {
        String reader = sdk(UNIONS_DOCUMENT).get("one_of.rs");

        assertContains(reader, "value.get(field).and_then(Value::as_str) == Some(*constant);\n");
        assertContains(reader, "            !variants.iter().flat_map(|other| other.constants).any(|constant| {\n"
                + "                holds(constant) && variant.fields.contains(&constant.0) && !variant.constants.contains(constant)\n");
        assertContains(reader, "    let known = |variant: &Variant<T>| variant.fields.iter().filter(|field| value.get(field).is_some()).count();\n"
                + "    candidates.sort_by_key(|variant| std::cmp::Reverse((known(variant), variant.required)));\n");
        assertContains(sdk(UNIONS_DOCUMENT).get("line.rs"), "crate::one_of::read(\"Line\", &value, &variants)");
    }

    public void testValueWithoutANameIsKept() throws Exception {
        Map<String, String> sdk = sdk(TYPES_DOCUMENT);

        for (String file : new String[] {"flags.rs", "kind.rs"}) {
            assertContains(sdk.get(file), "            _ => Self::Unknown(value),\n        }\n");
        }
        assertContains(sdk.get("flags.rs"), "            Self::Unknown(value) => *value,\n");
        assertContains(sdk.get("kind.rs"), "            Self::Unknown(value) => value,\n");
    }

    /** A name the SDK does not know has no number to keep. */
    public void testUnknownNameOfANumericEnumIsAnError() throws Exception {
        String reader = sdk(ENUMS_DOCUMENT).get("numeric_enum.rs");

        assertContains(reader, "(self.from_name)(value).ok_or_else(|| E::invalid_value(Unexpected::Str(value), &self))");
        assertContains(reader, "(self.from_number)(value).ok_or_else(|| E::invalid_value(Unexpected::Signed(value), &self))");
    }

    /** Seven digits of a second are ticks of 100 nanoseconds. */
    public void testApiDateTimeIsWrittenAsTheServerWritesIt() throws Exception {
        assertContains(sdk(DATES_DOCUMENT).get("api_date_time.rs"), ""
                + "        let ticks = local.timestamp_subsec_nanos() / 100;\n"
                + "        write!(f, \"{}.{ticks:07}\", local.format(\"%Y-%m-%dT%H:%M:%S\"))?;\n");
    }

    public void testFormatsOfADate() throws Exception {
        String dates = sdk(DATES_DOCUMENT).get("date_time.rs");

        // Without an offset it is UTC.
        assertContains(dates, "        NaiveDateTime::parse_from_str(text, \"%Y-%m-%dT%H:%M:%S%.f\")\n"
                + "            .map(|date| date.and_utc().fixed_offset())\n");
        assertContains(dates, "self.to_rfc3339_opts(SecondsFormat::Millis, true)");
    }

    /** A variant built by hand has no kind of its own, and the server cannot read the object without it. */
    public void testDiscriminatedVariantWritesItsKind() throws Exception {
        String entry = sdk(DATES_DOCUMENT).get("entry.rs");

        assertContains(entry, "            Self::FolderEntry(value) => (\"folder\", serde_json::to_value(value)),\n");
        assertContains(entry, "        object[\"kind\"] = kind.into();\n");
    }

    public void testRequestHasOneAuthorization() throws Exception {
        assertContains(sdk(API_DOCUMENT).get("configuration.rs"), ""
                + "            request = request.bearer_auth(token);\n"
                + "        } else if let Some((user_name, password)) = self.basic_auth.as_ref().filter(|_| accepts(Credential::BasicAuth)) {\n"
                + "            request = request.basic_auth(user_name, password.as_ref());\n        }\n");
    }

    /** The answer to a sign-in has a token in its body, and an address may have a password. */
    public void testErrorsPrintNoSecrets() throws Exception {
        Map<String, String> sdk = sdk(ANSWERS_DOCUMENT);
        String mod = sdk.get("apis/mod.rs");

        assertContains(mod, "output.field(\"status\", &self.status).field(\"source\", &self.reason()).field(\"length\", &self.content.len());\n"
                + "        output.finish_non_exhaustive()\n");
        assertContains(mod, "match reason.char_indices().nth(300) {\n            Some((end, _)) => format!(\"{}...\", &reason[..end]),\n");
        assertContains(mod, "Error::Decode(e) => (\"response\", format!(\"status code {}, but the body cannot be read: {}\", e.status, e.reason())),");
        assertContains(mod, "Error::Reqwest(if hidden { e } else { e.without_url() })");
        assertContains(sdk.get("configuration.rs"), "format!(\"{}***@{host}\", scheme.unwrap_or_default())");
    }

    /** The snippet of the operation. The run writes one file, into the folder it is given. */
    private static String snippet(String operationId) throws Exception {
        Path directory = Files.createTempDirectory("rust-snippets");
        try {
            Path document = directory.resolve("document.json");
            Files.writeString(document, SNIPPETS_DOCUMENT, StandardCharsets.UTF_8);

            CodegenConfigurator configurator = new CodegenConfigurator()
                    .setGeneratorName("my-rust")
                    .setInputSpec(document.toString())
                    .setOutputDir(directory.resolve("out").toString())
                    .setValidateSpec(false)
                    .addAdditionalProperty("packageName", "docspace-api-sdk")
                    .addAdditionalProperty("library", "reqwest")
                    .addAdditionalProperty("supportAsync", "true")
                    .addAdditionalProperty("snippetsOnly", "true")
                    .addAdditionalProperty("snippetsFile", "snippets.rust.md")
                    .addAdditionalProperty("snippetsServerUrl", "https://example.com");
            new DefaultGenerator().opts(configurator.toClientOptInput()).generate();

            try (Stream<Path> files = Files.list(directory.resolve("out"))) {
                assertEquals("snippets.rust.md", files.map(file -> file.getFileName().toString())
                        .filter(name -> !name.startsWith(".")).collect(Collectors.joining(", ")));
            }

            String text = Files.readString(directory.resolve("out").resolve("snippets.rust.md"), StandardCharsets.UTF_8);
            assertTrue(text, text.endsWith("<!--/snippets-->\n"));
            String marker = "<!--snippet:" + operationId + "-->\n";
            assertEquals("one snippet of " + operationId, 2, text.split(Pattern.quote(marker), -1).length);

            String snippet = text.substring(text.indexOf(marker) + marker.length());

            return snippet.substring(0, snippet.indexOf("\n```\n"));
        } finally {
            try (Stream<Path> paths = Files.walk(directory)) {
                paths.sorted(Comparator.reverseOrder()).forEach(path -> path.toFile().delete());
            }
        }
    }

    private static void assertHas(String text, String... parts) {
        for (String part : parts) {
            assertTrue(part + "\nis not in\n" + text, text.contains(part));
        }
    }

    public void testSnippetIsAWholeProgram() throws Exception {
        assertEquals(""
                + "```rust\n"
                + "use docspace_api_sdk::apis::configuration::Configuration;\n"
                + "use docspace_api_sdk::apis::probe_values_api::{send_files, SendFilesParams};\n"
                + "use docspace_api_sdk::apis::FileUpload;\n"
                + "\n"
                + "#[tokio::main]\n"
                + "async fn main() -> Result<(), Box<dyn std::error::Error>> {\n"
                + "    let config = Configuration::new(\"https://example.com\");\n"
                + "\n"
                + "    let params = SendFilesParams {\n"
                + "        files: Some(vec![FileUpload::from_path(\"image.png\")]),\n"
                + "        ..Default::default()\n"
                + "    };\n"
                + "\n"
                + "    send_files(&config, \"Me\", params).await?;\n"
                + "\n"
                + "    Ok(())\n"
                + "}", snippet("sendFiles"));
    }

    /** Also where it has nothing to add: the struct may get new fields, as README says. */
    public void testParamsOfASnippetEndWithTheDefault() throws Exception {
        assertHas(snippet("sendLogo"), "let params = SendLogoParams {\n"
                + "        file: Some(FileUpload::from_path(\"file.docx\")),\n        ..Default::default()\n    };\n");
    }

    /** The SDK takes such a body as a string, and the value has to be one of the enum. */
    public void testSnippetBodyOfAnEnumIsAValueOfIt() throws Exception {
        assertHas(snippet("sendColor"), "let body = \"red\"");
    }

    public void testSnippetHasTheCredentialOfTheOperation() throws Exception {
        assertHas(snippet("sendUnions"), "Configuration::new(\"https://example.com\").with_access_token(\"YOUR_API_KEY\");");
        assertHas(snippet("sendValues"), "x_signature: Some(\"YOUR_X_SIGNATURE\".into()),\n");
        assertFalse(snippet("sendDates").contains("YOUR_"));
    }

    public void testSnippetReadsDatesAndIdsFromTheirText() throws Exception {
        assertHas(snippet("sendDates"),
                "at: \"2026-03-04T05:06:07+03:00\".parse()?,\n",
                "at_or_null: Some(\"2026-03-04T00:00:00Z\".parse()?),\n",
                "use docspace_api_sdk::models::{ApiDateTime, Dates};\n",
                "shown: ApiDateTime::from(\n            \"2026-01-01T00:00:00Z\".parse::<chrono::DateTime<chrono::FixedOffset>>()?,\n        ),\n",
                "id: \"11111111-2222-3333-4444-555555555555\".parse()?,\n",
                "days: vec![\"2026-03-04T05:06:07Z\".parse()?],\n",
                "        ..Default::default()\n    };\n",
                "    send_dates(\n        &config,\n        \"2026-03-04\".parse()?,\n        \"2026-03-04T05:06:07Z\".parse()?,\n"
                        + "        \"slow\",\n        \"00000000-0000-0000-0000-000000000000\",\n        body,\n"
                        + "        Default::default(),\n    )\n    .await?;\n");
    }

    public void testSnippetWritesEachValueByItsType() throws Exception {
        assertHas(snippet("sendValues"),
                "use docspace_api_sdk::models::{values, Color, Level, Node, Point, Values};\nuse serde_json::json;\n"
                        + "use std::collections::HashMap;\n",
                "text: r#\"{\"a\": \"C:\\\\b\"}\"#.into(),\n",
                "ratio: 2.0,\n",
                "big: 5000000000,\n",
                "colors: vec![Color::DarkBlue],\n",
                "color: values::Color::Cold,\n",
                "level: Level::None,\n",
                "marks: vec![values::Marks::High, values::Marks::Low],\n",
                "labels: HashMap::from([(\"a\".into(), Some(\"b\".into())), (\"c\".into(), None)]),\n",
                "limits: HashMap::from([(\"YOUR_KEY\".into(), 0)]),\n",
                "empty: HashMap::new(),\n",
                "names: vec![\"YOUR_NAMES\".into()],\n",
                "json!({\"on\": true, \"list\": [1, null, \"x\\\"y\"]})",
                "point: Box::new(Point {\n            x: 1,\n            ..Default::default()\n        }),\n",
                "node: Box::new(Node {\n            next: Box::new(Node {\n                next: Box::new(Node {\n"
                        + "                    next: Box::new(Node::default()),\n                }),\n",
                "send_values(&config, Some(body)).await?;\n    println!(\"{result:#?}\");\n");
    }

    /** A value that is a number or a string has one model for all places, and each place keeps its own example. */
    public void testSnippetTakesTheVariantOfTheExample() throws Exception {
        assertHas(snippet("sendUnions"),
                " id: 7.into(),\n",
                "large: 5000000000i64.into(),\n",
                "no_id: \"YOUR_NO_ID\".into(),\n",
                "content: Box::new(UnionsContent::Array(vec![\"a\".into(), \"b\".into()])),\n",
                "shape: Box::new(Shape::Circle(Box::new(Circle {\n            kind: \"circle\".into(),\n",
                "shapes: vec![Shape::Square(Box::new(Square {\n            kind: \"square\".into(),\n            side: Some(3),\n        }))],\n");
        assertHas(snippet("sendList"), "let body = vec![Point {\n        x: 1,\n        ..Default::default()\n    }];\n");
    }
}
