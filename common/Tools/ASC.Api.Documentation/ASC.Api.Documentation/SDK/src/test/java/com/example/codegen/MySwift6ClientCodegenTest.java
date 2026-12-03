package com.example.codegen;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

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
        model.allVars = new ArrayList<>(model.vars);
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
        CodegenProperty cause = property("Payload");
        model("Payload", cause);

        MySwift6ClientCodegen.markClasses(models);

        assertTrue(isClass("Payload"));
        assertEquals(true, cause.vendorExtensions.get(MySwift6ClientCodegen.SWIFT_PRIVATE_SET));
    }

    public void testModelWithoutACycleStaysAStruct() {
        CodegenProperty inner = property("Inner");
        model("Outer", inner);
        model("Inner", property("Leaf"));
        model("Leaf");

        MySwift6ClientCodegen.markClasses(models);

        assertFalse(isClass("Outer"));
        assertFalse(isClass("Inner"));
        assertFalse(isClass("Leaf"));
        assertNull(inner.vendorExtensions.get(MySwift6ClientCodegen.SWIFT_PRIVATE_SET));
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
