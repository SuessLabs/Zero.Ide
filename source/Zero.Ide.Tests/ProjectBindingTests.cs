// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Zero.Ide.Addins;
using Zero.Ide.Addins.NsisLanguage;
using Zero.Ide.Addins.ZeroLanguage;
using Zero.Ide.Extensibility;
using Zero.Ide.Services;

namespace Zero.Ide.Tests;

/// <summary>Checks registration and routing with the packaged add-ins in an isolated registry.</summary>
[TestClass]
public class ProjectBindingTests
{
  private static DirectoryInfo? _directory;

  /// <summary>Releases the shared test registry and its temporary cache.</summary>
  [AssemblyCleanup]
  public static void CloseRegistry()
  {
    AddinHost.Default.Dispose();
    _directory?.Delete(true);
  }

  /// <summary>Loads bundled extensions without reading or updating the user's installed packages.</summary>
  /// <param name="context">Test assembly context supplied by MSTest.</param>
  [AssemblyInitialize]
  public static void InitializeRegistry(TestContext context)
  {
    _directory = Directory.CreateTempSubdirectory("zero-test-registry-");
    AddinHost.Default.Discover(Path.Combine(_directory.FullName, "registry"), AppContext.BaseDirectory,
      Path.Combine(_directory.FullName, "packages"));
    _ = AddinHost.Default.Workspaces;
  }

  /// <summary>Checks that only registered compiler inputs are buildable and project matching ignores case.</summary>
  [TestMethod]
  public void BundledBindingsDistinguishBuildAndEditorInputs()
  {
    var loader = AddinHost.Default.Workspaces;
    var bindings = loader.Bindings;
    Assert.IsInstanceOfType<ZeroProjectBinding>(bindings.DefaultBinding);
    Assert.IsInstanceOfType<ZeroProjectBinding>(bindings.RequireCompiler("MAIN.ZASM"));
    Assert.IsInstanceOfType<NsisProjectBinding>(bindings.RequireCompiler("Setup.NSI"));
    Assert.IsTrue(loader.IsProject("Demo.ZPROJ"));
    Assert.IsTrue(loader.IsProject("Demo.NSISPROJ"));
    Assert.IsTrue(bindings.RequireCompiler("demo.zasm").SupportsDebugging);
    Assert.IsTrue(bindings.RequireCompiler("demo.nsi").RunsInstaller);
    Assert.IsFalse(bindings.RequireCompiler("demo.nsi").SupportsDebugging);

    foreach (var extension in new[] { ".zh", ".zsrc", ".nsh", ".nsl" })
    {
      Assert.IsNotNull(bindings.FileType(extension));
      Assert.IsNull(bindings.Compiler("input" + extension));
    }

    Assert.ThrowsExactly<InvalidOperationException>(() => bindings.RequireCompiler("example.txt"));
  }

  /// <summary>Proves an independent binding can replace both bundled formats without fallback rules in the host.</summary>
  [TestMethod]
  public void CustomBindingLoadsProjectsAndDiscoversLooseSources()
  {
    var binding = new ExampleBinding();
    var loader = new ProjectWorkspaceLoader(new ProjectBindings([binding]));
    Assert.IsFalse(loader.IsProject("Test.zproj"));
    Assert.IsFalse(loader.IsProject("Test.nsisproj"));
    Assert.IsNull(loader.Bindings.Compiler("sample.zasm"));
    Assert.AreSame(binding, loader.Bindings.Compiler("sample.EXAMPLE"));
    Assert.Contains("*.exampleproj", loader.ManifestPatterns);

    var folder = Directory.CreateTempSubdirectory();
    try
    {
      var project = folder.CreateSubdirectory("src");
      var manifest = Path.Combine(project.FullName, "Demo.exampleproj");
      File.WriteAllText(manifest, """<Project><Main Path="code.example" /></Project>""");
      File.WriteAllText(Path.Combine(folder.FullName, "loose.EXAMPLE"), "");
      File.WriteAllText(Path.Combine(folder.FullName, "unregistered.nsi"), "");

      var solution = Path.Combine(folder.FullName, "Demo.zero");
      var workspace = loader.SaveFolderAsSolution(folder.FullName, solution);

      Assert.HasCount(2, workspace.Root.Children);
      Assert.AreEqual(Path.Combine(project.FullName, "code.example"), loader.Load(solution).StartupProject!.EntryPath);
    }
    finally
    {
      folder.Delete(true);
    }
  }

  [TestMethod]
  public void ExistingFilesUseTheSelectedBindingAndValidateTheEntireBatch()
  {
    const string original = """<Project><Main Path="first.example" /></Project>""";

    var loader = new ProjectWorkspaceLoader(new ProjectBindings([new ExampleBinding()]));
    var folder = Directory.CreateTempSubdirectory();

    try
    {
      var project = Path.Combine(folder.FullName, "Demo.exampleproj");
      var valid = Path.Combine(folder.FullName, "second.EXAMPLE");
      var invalid = Path.Combine(folder.FullName, "wrong.nsi");

      File.WriteAllText(project, original);
      File.WriteAllText(valid, "");
      File.WriteAllText(invalid, "");

      Assert.ThrowsExactly<InvalidDataException>(() => loader.AddExistingFiles(project, [valid, invalid]));
      Assert.AreEqual(original, File.ReadAllText(project));
      Assert.AreEqual(valid, loader.AddExistingFiles(project, [valid])[0]);
      Assert.AreEqual(valid, loader.Load(project).StartupProject!.Files[0]);

      var entry = Path.Combine(folder.FullName, "first.example");
      Assert.ThrowsExactly<InvalidDataException>(() => loader.RemoveProjectFile(project, entry));
      Assert.AreEqual(entry, loader.RemoveProjectFile(project, valid).EntryPath);
      Assert.IsEmpty(loader.Load(project).StartupProject!.Files);
      Assert.IsTrue(File.Exists(valid));
    }
    finally
    {
      folder.Delete(true);
    }
  }

  [TestMethod]
  public void FailedDeletionRestoresOriginalManifest()
  {
    var folder = Directory.CreateTempSubdirectory();
    try
    {
      var loader = new ProjectWorkspaceLoader(new ProjectBindings([new ExampleBinding()]));
      var project = Path.Combine(folder.FullName, "Demo.exampleproj");
      var directory = folder.CreateSubdirectory("invalid.example").FullName;
      const string original = """<Project><Main Path="main.example"/><File Path="invalid.example"/></Project>""";
      File.WriteAllText(project, original);
      Assert.Throws<UnauthorizedAccessException>(() => loader.RemoveProjectFile(project, directory, deleteFromDisk: true));
      Assert.AreEqual(original, File.ReadAllText(project));
      Assert.IsTrue(Directory.Exists(directory));
    }
    finally
    {
      folder.Delete(true);
    }
  }

  /// <summary>Checks that drop validation and copy failures leave originals, existing files and project metadata intact.</summary>
  [TestMethod]
  public void ProjectDropsProtectExistingFilesAndRollBackPartialCopies()
  {
    var fixture = Directory.CreateTempSubdirectory("zero-drop-batch-");
    try
    {
      var loader = new ProjectWorkspaceLoader(new ProjectBindings([new ExampleBinding()]));
      var target = fixture.CreateSubdirectory("project").FullName;
      var project = Path.Combine(target, "App.exampleproj");
      const string original = """<Project><Main Path="main.example" /></Project>""";
      File.WriteAllText(project, original);

      var first = Path.Combine(fixture.FullName, "first.example");
      var second = Path.Combine(fixture.FullName, "second.example");
      var invalid = Path.Combine(fixture.FullName, "unsupported.txt");
      var conflict = Path.Combine(target, "second.example");
      var copy = Path.Combine(target, "first.example");

      File.WriteAllText(first, "first");
      File.WriteAllText(second, "second");
      File.WriteAllText(invalid, "unsupported");
      File.WriteAllText(conflict, "keep");

      Assert.ThrowsExactly<InvalidDataException>(() => loader.AddExistingFiles(project, [first, invalid], target));
      Assert.ThrowsExactly<IOException>(() => loader.AddExistingFiles(project, [first, second], target));
      Assert.IsFalse(File.Exists(copy));
      Assert.AreEqual("keep", File.ReadAllText(conflict));
      Assert.AreEqual(original, File.ReadAllText(project));

      File.Delete(conflict);
      using (File.Open(second, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        Assert.Throws<IOException>(() => loader.AddExistingFiles(project, [first, second], target));

      Assert.IsFalse(File.Exists(copy));
      Assert.IsFalse(File.Exists(conflict));
      Assert.AreEqual(original, File.ReadAllText(project));
      Assert.AreEqual("first", File.ReadAllText(first));
      Assert.AreEqual("second", File.ReadAllText(second));
      Assert.HasCount(1, loader.AddExistingFiles(project, [first, first], target));
      Assert.IsEmpty(loader.AddExistingFiles(project, [copy], target));
    }
    finally
    {
      fixture.Delete(true);
    }
  }

  /// <summary>Supplies a file format unrelated to either bundled language.</summary>
  private sealed class ExampleBinding : IProjectBinding
  {
    public string CompilerId => "Example.Compiler";

    public string EntryElement => "Main";

    public IReadOnlyList<ProjectFileType> FileTypes { get; } = [new(".example", true)];

    public string ProjectExtension => ".exampleproj";

    /// <inheritdoc />
    public ProjectEntry ReadEntry(XElement project) => new((string)project.Element(EntryElement)!.Attribute("Path")!);
  }
}
