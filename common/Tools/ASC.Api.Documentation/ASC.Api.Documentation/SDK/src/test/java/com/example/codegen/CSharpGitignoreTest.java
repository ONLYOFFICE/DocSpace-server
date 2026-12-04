package com.example.codegen;

import java.io.InputStream;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Comparator;
import java.util.concurrent.TimeUnit;
import java.util.stream.Stream;

import junit.framework.TestCase;

/**
 * Which files of the C# SDK the .gitignore it is generated with (templates/csharp/gitignore.mustache, which has no
 * tags and is written as it is) keeps out of the SDK's repository, as git itself decides it.
 */
public class CSharpGitignoreTest extends TestCase {

    private Path repository;

    @Override
    protected void setUp() throws Exception {
        repository = Files.createTempDirectory("csharp-gitignore");
        try (InputStream template = CSharpGitignoreTest.class.getResourceAsStream("/templates/csharp/gitignore.mustache")) {
            Files.write(repository.resolve(".gitignore"), template.readAllBytes());
        }
        assertEquals(0, git("init", "-q"));
    }

    @Override
    protected void tearDown() throws Exception {
        try (Stream<Path> paths = Files.walk(repository)) {
            paths.sorted(Comparator.reverseOrder()).forEach(path -> path.toFile().delete());
        }
    }

    private int git(String... arguments) throws Exception {
        String[] command = new String[arguments.length + 1];
        command[0] = "git";
        System.arraycopy(arguments, 0, command, 1, arguments.length);
        Process process = new ProcessBuilder(command).directory(repository.toFile()).redirectErrorStream(true).start();
        process.getInputStream().readAllBytes();
        assertTrue("git did not finish", process.waitFor(30, TimeUnit.SECONDS));
        return process.exitValue();
    }

    /** git check-ignore exits with 0 for an ignored path and with 1 for one it keeps. */
    private boolean ignored(String path) throws Exception {
        int exit = git("check-ignore", "-q", "--no-index", path);
        assertTrue("git check-ignore failed on " + path, exit == 0 || exit == 1);
        return exit == 0;
    }

    /** The API class of the Backup tag: the Visual Studio pattern for upgrade backups used to keep it out. */
    public void testBackupApiOfTheSdkIsKept() throws Exception {
        assertFalse(ignored("src/DocSpace.API.SDK/Api/Backup/BackupApi.cs"));
    }

    /** What the pattern is for: the backup Visual Studio writes next to the solution when it converts a project. */
    public void testUpgradeBackupNextToTheSolutionIsIgnored() throws Exception {
        assertTrue(ignored("Backup/DocSpace.API.SDK.csproj"));
        assertTrue(ignored("Backup1/DocSpace.API.SDK.csproj"));
    }
}
