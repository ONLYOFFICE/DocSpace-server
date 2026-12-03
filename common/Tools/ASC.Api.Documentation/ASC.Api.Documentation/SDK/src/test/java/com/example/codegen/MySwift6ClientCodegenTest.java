package com.example.codegen;

import java.io.IOException;
import java.io.InputStream;
import java.io.StringReader;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

import com.samskivert.mustache.Mustache;
import junit.framework.TestCase;
import org.openapitools.codegen.CodegenModel;
import org.openapitools.codegen.CodegenProperty;
import org.openapitools.codegen.languages.Swift6ClientCodegen;

/** Which models MySwift6ClientCodegen makes classes, and the names it gives the cases of a oneOf. */
public class MySwift6ClientCodegenTest extends TestCase {

    private final Map<String, CodegenModel> models = new HashMap<>();

    private CodegenModel model(String name, CodegenProperty... properties) {
        CodegenModel model = new CodegenModel();
        model.classname = name;
        model.vars = new ArrayList<>(Arrays.asList(properties));
        // as the generator does: allVars holds copies of the properties, not the objects in vars
        model.allVars = new ArrayList<>();
        for (CodegenProperty property : properties) {
            model.allVars.add(property.clone());
        }
        models.put(name, model);
        return model;
    }

    private static CodegenProperty property(String complexType) {
        CodegenProperty property = new CodegenProperty();
        property.complexType = complexType;
        return property;
    }

    private static CodegenProperty array(String complexType) {
        CodegenProperty property = property(complexType);
        property.isContainer = true;
        return property;
    }

    private boolean isClass(String name) {
        return Boolean.TRUE.equals(models.get(name).vendorExtensions.get(MySwift6ClientCodegen.SWIFT_CLASS));
    }

    public void testModelThatHoldsItselfIsAClassWithPrivateSetters() {
        CodegenModel payload = model("Payload", property("Payload"));

        MySwift6ClientCodegen.markClasses(models);

        assertTrue(isClass("Payload"));
        assertEquals(true, payload.allVars.get(0).vendorExtensions.get(MySwift6ClientCodegen.SWIFT_PRIVATE_SET));
    }

    public void testModelWithoutACycleStaysAStruct() {
        CodegenModel outer = model("Outer", property("Inner"));
        model("Inner", property("Leaf"));
        model("Leaf");

        MySwift6ClientCodegen.markClasses(models);

        assertFalse(isClass("Outer"));
        assertFalse(isClass("Inner"));
        assertFalse(isClass("Leaf"));
        assertNull(outer.allVars.get(0).vendorExtensions.get(MySwift6ClientCodegen.SWIFT_PRIVATE_SET));
    }

    public void testCycleThroughAnArrayIsNotFollowed() {
        model("Node", array("Node"));

        MySwift6ClientCodegen.markClasses(models);

        assertFalse(isClass("Node"));
    }

    public void testCycleThroughAnotherModelMakesBothClasses() {
        model("A", property("B"));
        model("B", property("A"));

        MySwift6ClientCodegen.markClasses(models);

        assertTrue(isClass("A"));
        assertTrue(isClass("B"));
    }

    public void testCycleThroughAOneOfMakesTheModelAClass() {
        model("A", property("U"));
        model("B");
        CodegenModel union = model("U");
        union.oneOf.add("A");
        union.oneOf.add("B");

        MySwift6ClientCodegen.markClasses(models);

        assertTrue(isClass("A"));
        assertFalse(isClass("B"));
    }

    public void testCycleThroughAnAllOfParentIsFollowed() {
        CodegenModel child = model("Child");
        child.allVars = new ArrayList<>(List.of(property("Child")));

        MySwift6ClientCodegen.markClasses(models);

        assertTrue(isClass("Child"));
    }

    public void testStringEnumIsNotFollowed() {
        model("A", property("E"));
        CodegenModel e = model("E", property("A"));
        e.isEnum = true;

        MySwift6ClientCodegen.markClasses(models);

        assertFalse(isClass("A"));
    }

    private static String render(boolean swiftClass) throws Exception {
        String template = resource("modelObject");

        Map<String, Object> property = new HashMap<>();
        property.put("name", "cause");
        property.put("datatype", "Payload");
        property.put("datatypeWithEnum", "Payload");
        property.put("vendorExtensions", swiftClass ? Map.of(MySwift6ClientCodegen.SWIFT_PRIVATE_SET, true) : Map.of());

        Map<String, Object> kind = new HashMap<>();
        kind.put("name", "kind");
        kind.put("isEnum", true);
        kind.put("datatypeWithEnum", "Kind");
        kind.put("vendorExtensions", property.get("vendorExtensions"));

        Map<String, Object> model = new HashMap<>();
        model.put("classname", "Payload");
        model.put("allVars", List.of(property, kind));
        model.put("vendorExtensions", swiftClass ? Map.of(MySwift6ClientCodegen.SWIFT_CLASS, true) : Map.of());

        return Mustache.compiler().defaultValue("")
                .withLoader(name -> new StringReader(resource(name)))
                .compile(template).execute(model);
    }

    /** A template of the SDK's swift6 folder, the way the generator loads one and its partials. */
    private static String resource(String name) throws IOException {
        try (InputStream in = MySwift6ClientCodegenTest.class.getResourceAsStream("/templates/swift6/" + name + ".mustache")) {
            return new String(in.readAllBytes(), StandardCharsets.UTF_8);
        }
    }

    public void testTemplateDeclaresAMarkedModelAClassWithPrivateSetters() throws Exception {
        String swift = render(true);

        assertTrue(swift, swift.contains("public final class Payload: @unchecked Sendable, Codable"));
        assertTrue(swift, swift.contains("public private(set) var cause: Payload?"));
        assertTrue(swift, swift.contains("public private(set) var kind: Kind?"));
    }

    public void testTemplateDeclaresAnUnmarkedModelAStructWithPublicSetters() throws Exception {
        String swift = render(false);

        assertTrue(swift, swift.contains("public struct Payload: Sendable, Codable"));
        assertTrue(swift, swift.contains("public var cause: Payload?"));
        assertTrue(swift, swift.contains("public var kind: Kind?"));
        assertFalse(swift, swift.contains("private(set)"));
    }

    public void testCaseNameOfAnArrayAndOfADictionary() {
        MySwift6ClientCodegen codegen = new MySwift6ClientCodegen();

        assertEquals("ArrayOfItem", codegen.transformArrayTypeName("[Item]"));
        assertEquals("DictionaryOfString", codegen.transformArrayTypeName("[String: String]"));
        assertEquals("DictionaryOfArrayOfItem", codegen.transformArrayTypeName("[String: [Item]]"));
    }

    /** Characterization of openapi-generator's Swift6ClientCodegen, the reason for the override. */
    public void testBaseKeepsTheKeyOfADictionary() {
        assertEquals("ArrayOfString: String", new Swift6ClientCodegen().transformArrayTypeName("[String: String]"));
    }
}
