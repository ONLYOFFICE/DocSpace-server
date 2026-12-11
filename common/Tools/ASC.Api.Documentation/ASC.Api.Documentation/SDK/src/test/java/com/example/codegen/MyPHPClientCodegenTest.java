package com.example.codegen;

import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Comparator;
import java.util.stream.Collectors;
import java.util.stream.Stream;

import io.swagger.parser.OpenAPIParser;
import junit.framework.TestCase;
import org.openapitools.codegen.ClientOptInput;
import org.openapitools.codegen.DefaultGenerator;

/** The names of the parts of a form request in the PHP SDK, rendered from templates/php/api.mustache. */
public class MyPHPClientCodegenTest extends TestCase {

    private static final String DOCUMENT = ""
            + "{\"openapi\": \"3.0.1\", \"info\": {\"title\": \"test\", \"version\": \"1\"}, \"paths\": {\n"
            + "  \"/api/2.0/files/{folderId}/insert\": {\"post\": {\"operationId\": \"insertFile\", \"tags\": [\"Folders\"],\n"
            + "    \"parameters\": [{\"name\": \"folderId\", \"in\": \"path\", \"required\": true, \"schema\": {\"type\": \"integer\"}}],\n"
            + "    \"requestBody\": {\"content\": {\"multipart/form-data\": {\"schema\": {\"type\": \"object\", \"properties\": {\n"
            + "      \"insertFile.file\": {\"type\": \"string\", \"format\": \"binary\"},\n"
            + "      \"fileExtension\": {\"type\": \"string\"}}}}}},\n"
            + "    \"responses\": {\"200\": {\"description\": \"ok\"}}}}}}\n";

    /** The API classes the generator writes for DOCUMENT, into a folder of the test rather than the SDK checkout. */
    private static String api() throws Exception {
        Path directory = Files.createTempDirectory("php-sdk");
        try {
            MyPHPClientCodegen codegen = new MyPHPClientCodegen() {
                @Override
                public void processOpts() {
                    super.processOpts();
                    outputFolder = directory.toString();
                    supportingFiles.clear();
                    modelTemplateFiles().clear();
                    apiDocTemplateFiles().clear();
                    modelDocTemplateFiles().clear();
                    apiTestTemplateFiles().clear();
                    modelTestTemplateFiles().clear();
                }
            };
            codegen.additionalProperties().put("library", "guzzle");

            ClientOptInput input = new ClientOptInput()
                    .openAPI(new OpenAPIParser().readContents(DOCUMENT, null, null).getOpenAPI())
                    .config(codegen);
            DefaultGenerator generator = new DefaultGenerator();
            generator.setGenerateMetadata(false);
            generator.opts(input).generate();

            try (Stream<Path> paths = Files.walk(directory)) {
                return paths.filter(path -> path.toString().endsWith(".php")).map(path -> {
                    try {
                        return Files.readString(path, StandardCharsets.UTF_8);
                    } catch (java.io.IOException exception) {
                        throw new RuntimeException(exception);
                    }
                }).collect(Collectors.joining("\n"));
            }
        } finally {
            try (Stream<Path> paths = Files.walk(directory)) {
                paths.sorted(Comparator.reverseOrder()).forEach(path -> path.toFile().delete());
            }
        }
    }

    /** The server binds a part by the name the document states, not by the PHP name of the argument. */
    public void testFormPartsAreNamedAsTheDocumentNamesThem() throws Exception {
        String api = api();

        assertTrue(api, api.contains("'insertFile.file' => $insert_file_file,"));
        assertTrue(api, api.contains("'fileExtension' => $file_extension,"));
    }
}
