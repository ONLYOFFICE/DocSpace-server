package com.example.codegen;

import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Comparator;
import java.util.stream.Stream;

import junit.framework.TestCase;
import org.openapitools.codegen.DefaultGenerator;
import org.openapitools.codegen.config.CodegenConfigurator;

/** The request bodies of the Ruby call examples, rendered by the generator in its snippet mode. */
public class MyRubyClientCodegenTest extends TestCase {

    private static final String DOCUMENT = ""
            + "{\n"
            + "  \"openapi\": \"3.0.1\",\n"
            + "  \"info\": {\"title\": \"test\", \"version\": \"1\"},\n"
            + "  \"paths\": {\n"
            + "    \"/api/2.0/folders\": {\"post\": {\"operationId\": \"createFolder\", \"tags\": [\"Folders\"],\n"
            + "      \"requestBody\": {\"content\": {\"application/json\": {\"schema\": {\"type\": \"string\", \"example\": \"Contract review\"}}}},\n"
            + "      \"responses\": {\"200\": {\"description\": \"ok\"}}}},\n"
            + "    \"/api/2.0/limit\": {\"put\": {\"operationId\": \"setLimit\", \"tags\": [\"Folders\"],\n"
            + "      \"requestBody\": {\"content\": {\"application/json\": {\"schema\": {\"type\": \"integer\", \"format\": \"int32\", \"example\": 5}}}},\n"
            + "      \"responses\": {\"200\": {\"description\": \"ok\"}}}},\n"
            + "    \"/api/2.0/action\": {\"put\": {\"operationId\": \"setAction\", \"tags\": [\"Folders\"],\n"
            + "      \"requestBody\": {\"content\": {\"application/json\": {\"schema\": {\"$ref\": \"#/components/schemas/ActionType\"}}}},\n"
            + "      \"responses\": {\"200\": {\"description\": \"ok\"}}}}\n"
            + "  },\n"
            + "  \"components\": {\"schemas\": {\"ActionType\": {\"type\": \"string\", \"enum\": [\"Default\", \"Other\"]}}}\n"
            + "}\n";

    private static String snippets() throws Exception {
        Path directory = Files.createTempDirectory("ruby-snippets");
        try {
            Path document = directory.resolve("document.json");
            Files.writeString(document, DOCUMENT, StandardCharsets.UTF_8);

            CodegenConfigurator configurator = new CodegenConfigurator()
                    .setGeneratorName("my-ruby")
                    .setInputSpec(document.toString())
                    .setOutputDir(directory.resolve("out").toString())
                    .setValidateSpec(false)
                    .addAdditionalProperty("moduleName", "DocspaceApiSdk")
                    .addAdditionalProperty("gemName", "docspace-api-sdk")
                    .addAdditionalProperty("snippetsOnly", "true")
                    .addAdditionalProperty("snippetsFile", "snippets.ruby.md")
                    .addAdditionalProperty("snippetsServerUrl", "https://example.com");
            new DefaultGenerator().opts(configurator.toClientOptInput()).generate();

            return Files.readString(directory.resolve("out").resolve("snippets.ruby.md"), StandardCharsets.UTF_8);
        } finally {
            try (Stream<Path> paths = Files.walk(directory)) {
                paths.sorted(Comparator.reverseOrder()).forEach(path -> path.toFile().delete());
            }
        }
    }

    private static String bodyOf(String snippets, String operationId) {
        String snippet = snippets.substring(snippets.indexOf("<!--snippet:" + operationId + "-->"));
        int start = snippet.indexOf("body = ");
        return snippet.substring(start, snippet.indexOf('\n', start)).trim();
    }

    /** The SDK sends a String body as it is: the example encodes it, or the request carries text that is not JSON. */
    public void testStringAndStringEnumBodiesAreEncodedAsJson() throws Exception {
        String snippets = snippets();

        assertEquals("body = 'Contract review'.to_json", bodyOf(snippets, "createFolder"));
        assertTrue(bodyOf(snippets, "setAction"), bodyOf(snippets, "setAction").endsWith("DEFAULT.to_json"));
    }

    /** The SDK serializes any other value itself. */
    public void testNumberBodyIsLeftToTheSdk() throws Exception {
        assertEquals("body = 5", bodyOf(snippets(), "setLimit"));
    }
}
