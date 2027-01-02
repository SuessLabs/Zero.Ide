// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using Zero.Ide.Addins;
using Zero.Ide.Addins.NsisLanguage;
using Zero.Ide.Addins.ZeroLanguage;
using Zero.Ide.Extensibility.Editor;
using Zero.Ide.Extensibility.Projects;
using Zero.Ide.Highlighting;
using Zero.Ide.IntelliSense;
using Zero.Ide.Services.Dialogs;
using Zero.Ide.Services.Projects;
using Zero.Ide.Services.Workspace;
using Zero.Ide.Tests.Helpers;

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

  /// <summary>Checks that bundled MIME registrations drive the Open picker and resolve filenames.</summary>
  [TestMethod]
  public void BundledMimeTypesAppearInOpenFileFilters()
  {
    // Use the bundled registrations that supply the IDE's Open dialog.
    var host = AddinHost.Default;
    var types = host.GetMimeTypes();

    // Check case-insensitive filename matching and the shared MIME type for Zero sources and headers.
    Assert.AreEqual("text/x-zasm", types.FindForFile("MAIN.ZASM")?.Id);
    Assert.AreEqual("text/x-zasm", types.FindForFile("include/common.zh")?.Id);

    // NSIS scripts and headers share a grammar. The nsL dialect has its own MIME type.
    Assert.AreEqual("text/x-nsis", types.FindForFile("setup.nsi")?.Id);
    Assert.AreEqual("text/x-nsis", types.FindForFile("include/common.nsh")?.Id);
    Assert.AreEqual("text/x-nsl", types.FindForFile("setup.nsl")?.Id);

    // Verify that Zero sources are text and that the built-in XML and plain text patterns also resolve.
    Assert.IsTrue(types.FindForFile("main.zasm")!.IsText);
    Assert.AreEqual("application/xml", types.FindForFile("settings.XML")?.Id);
    Assert.AreEqual("text/plain", types.FindForFile("notes.TXT")?.Id);

    // XML inherits plain text behavior. An unknown extension has no MIME match.
    Assert.AreSequenceEqual(["application/xml", "text/plain"], [.. types.GetInheritanceChain("application/xml")]);
    Assert.IsNull(types.FindForFile("unknown.unregistered"));

    // Build the picker filters with project files enabled without opening a native dialog.
    var dialogs = new EditorDialogService(Moq.Mock.Of<Prism.Dialogs.IDialogService>(), host);
    var filters = dialogs.FileFilters(includeProjects: true);

    // Each named filter should list exactly the patterns registered for its MIME type.
    Assert.AreSequenceEqual(["*.zasm", "*.zh"], [.. filters.Single(item => item.Name == "Zero Assembly").Patterns!]);
    Assert.AreSequenceEqual(["*.nsi", "*.nsh"], [.. filters.Single(item => item.Name == "NSIS scripts and headers").Patterns!]);
    Assert.AreSequenceEqual(["*.nsl"], [.. filters.Single(item => item.Name == "NSIS installer language").Patterns!]);
    Assert.AreSequenceEqual(["*.xml"], [.. filters.Single(item => item.Name == "XML document").Patterns!]);
    Assert.AreSequenceEqual(["*.txt"], [.. filters.Single(item => item.Name == "Text file").Patterns!]);

    // The combined filter must cover both editable files and project manifests.
    foreach (var pattern in new[] { "*.zasm", "*.zh", "*.nsi", "*.nsh", "*.nsl", "*.xml", "*.txt", "*.zproj" })
      Assert.Contains(pattern, filters[0].Patterns!);

    // Keep the combined filter first and the unrestricted file picker option last.
    Assert.AreEqual("Supported files", filters[0].Name);
    Assert.AreSame(Avalonia.Platform.Storage.FilePickerFileTypes.All, filters[^1]);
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

  /// <summary>Checks MIME provider lookup, inheritance, and file-extension fallback.</summary>
  [TestMethod]
  public void EditorProvidersMatchMimeTypesThenParentsThenFileExtensions()
  {
    // Keep the test package and its discovery cache together for cleanup.
    var directory = Directory.CreateTempSubdirectory("zero-editor-mime-");
    try
    {
      // The test add-in is registered in a temporary registry and does not affect the user's installed packages.
      var packages = directory.CreateSubdirectory("packages");

      // Give several MIME types overlapping .zasm patterns so the chosen provider reveals lookup precedence.
      // The child supplies only highlighting, which lets completion follow a different inheritance path.
      File.WriteAllText(Path.Combine(packages.FullName, "EditorMimeTest.addin.xml"), """
        <Addin id="Zero.Ide.Tests.EditorMime" version="1.0">
          <Dependencies>
            <Addin id="Zero.Ide" version="1.0" />
            <Addin id="Zero.Ide.Addins.NsisLanguage" version="0.1" />
          </Dependencies>
          <Extension path="/Zero/Ide/Core/MimeTypes">
            <MimeType id="text/x-test-setup">
              <File pattern="InstallerDefinition" />
              <File pattern="*.setup.zasm" />
            </MimeType>
            <MimeType id="text/x-test-child" baseType="TEXT/X-TEST-PARENT" isText="true">
              <File pattern="*.child.zasm" />
            </MimeType>
            <MimeType id="text/x-test-parent" baseType="text/x-test-setup" />
            <MimeType id="text/x-test-inherited" baseType="text/x-test-parent">
              <File pattern="*.inherited.zasm" />
            </MimeType>
            <MimeType id="text/x-test-cycle" baseType="text/x-test-cycle-parent">
              <File pattern="*.cycle.zasm" />
            </MimeType>
            <MimeType id="text/x-test-cycle-parent" baseType="TEXT/X-TEST-CYCLE" />
            <MimeType id="text/plain" isText="true" />
            <MimeType id="text/x-test-plain-fallback" isText="true">
              <File pattern="*.plain-fallback.zasm" />
            </MimeType>
            <MimeType id="application/x-test+XML" isText="true">
              <File pattern="*.xml-fallback.zasm" />
            </MimeType>
            <MimeType id="application/x-test-explicit+xml" baseType="text/x-test-setup">
              <File pattern="*.xml-explicit.zasm" />
            </MimeType>
            <MimeType id="text/x-test-nontext" isText="false">
              <File pattern="*.nontext.zasm" />
            </MimeType>
            <MimeType id="text/x-test-unhandled" baseType="text/x-test-missing">
              <File pattern="*.unhandled.zasm" />
            </MimeType>
            <MimeType id="text/x-test-setup-alias">
              <File pattern="*.setupalias" />
            </MimeType>
          </Extension>
          <Extension path="/Zero/Ide/Editor/Bundles">
            <Bundle id="Zero.Ide.Tests.MimeBundle" mimeTypes="TEXT/X-TEST-SETUP, text/x-test-setup-alias, text/plain"
                    class="Zero.Ide.Addins.NsisLanguage.NsisHighlighting" />
            <Bundle id="Zero.Ide.Tests.ChildMimeBundle" mimeTypes="text/x-test-child"
                    class="Zero.Ide.Addins.NsisLanguage.NslHighlighting" />
          </Extension>
          <Extension path="/Zero/Ide/TextEditorExtensions">
            <Class id="Zero.Ide.Tests.MimeCompletion" mimeTypes="TEXT/X-TEST-SETUP, text/x-test-setup-alias, text/plain"
                   class="Zero.Ide.Addins.NsisLanguage.NsisIntelliSenseProvider" />
          </Extension>
        </Addin>
        """);

      // Discover the test manifest alongside the bundled language providers in a fresh registry.
      using var host = new AddinHost();
      host.Discover(Path.Combine(directory.FullName, "registry"), AppContext.BaseDirectory, packages.FullName);

      // Exact filenames, compound suffixes, aliases, inherited types, and plain text fallback
      // should all reach the NSIS providers before extension lookup.
      foreach (var file in new[]
      {
        "installerdefinition",
        "build/Example.Setup.Zasm",
        "example.setupalias",
        "example.inherited.zasm",
        "example.plain-fallback.zasm",
      })
      {
        Assert.IsInstanceOfType<NsisHighlighting>(host.GetEditorSyntaxBundleForFile(file));
        Assert.IsInstanceOfType<NsisIntelliSenseProvider>(host.GetEditorIntelliSenseProviderForFile(file));
      }

      // The child's own nsL grammar takes precedence over its inherited NSIS grammar.
      Assert.IsInstanceOfType<NslHighlighting>(host.GetEditorSyntaxBundleForFile("example.child.zasm"));

      // Completion resolves independently and follows the parent chain to the NSIS provider.
      var inheritedProvider = host.GetEditorIntelliSenseProviderForFile("example.child.zasm");
      Assert.IsNotNull(inheritedProvider);
      Assert.AreEqual(typeof(NsisIntelliSenseProvider), inheritedProvider.GetType());

      // A +xml suffix inherits the same highlighting instance as an ordinary XML file.
      var xmlBundle = host.GetEditorSyntaxBundleForFile("settings.XML");
      Assert.IsInstanceOfType<XmlHighlighting>(xmlBundle);
      Assert.AreSame(xmlBundle, host.GetEditorSyntaxBundleForFile("example.xml-fallback.zasm"));

      VerifyXmlHighlighting(xmlBundle);

      // Check that the implicit XML parent also supplies the same completion provider.
      var xmlProvider = host.GetEditorIntelliSenseProviderForFile("settings.XML");
      Assert.IsInstanceOfType<XmlIntelliSenseProvider>(xmlProvider);
      Assert.AreSame(xmlProvider, host.GetEditorIntelliSenseProviderForFile("example.xml-fallback.zasm"));

      // The self-closing item leaves only the root element open for completion.
      var closing = xmlProvider.GetCompletions(new EditorIntelliSenseQuery("<root><item/></", 15, [], false));
      Assert.AreEqual("root", closing?.Items.Single().Text);

      // An explicit base type overrides the implicit +xml parent for both editor features.
      Assert.AreEqual(typeof(NsisHighlighting), host.GetEditorSyntaxBundleForFile("example.xml-explicit.zasm")?.GetType());
      Assert.AreEqual(typeof(NsisIntelliSenseProvider), host.GetEditorIntelliSenseProviderForFile("example.xml-explicit.zasm")?.GetType());

      // Check the lookup order directly, including intermediate types without providers.
      var registry = host.GetMimeTypes();

      // Both registered and unregistered +xml types inherit XML before plain text.
      Assert.AreSequenceEqual(["application/x-test+XML", "application/xml", "text/plain"], [.. registry.GetInheritanceChain("application/x-test+XML")]);
      Assert.AreSequenceEqual(["application/x-unregistered+xml", "application/xml", "text/plain"], [.. registry.GetInheritanceChain("application/x-unregistered+xml")]);

      // Follow mixed-case parent IDs and stop a cycle before visiting a type twice.
      Assert.AreSequenceEqual(["text/x-test-child", "TEXT/X-TEST-PARENT", "text/x-test-setup"], [.. registry.GetInheritanceChain("text/x-test-child")]);
      Assert.AreSequenceEqual(["text/x-test-cycle", "text/x-test-cycle-parent"], [.. registry.GetInheritanceChain("text/x-test-cycle")]);

      // Text types without an explicit parent end at text/plain, which has no parent itself.
      Assert.AreSequenceEqual(["text/x-test-plain-fallback", "text/plain"], [.. registry.GetInheritanceChain("text/x-test-plain-fallback")]);
      Assert.AreSequenceEqual(["text/plain"], [.. registry.GetInheritanceChain("text/plain")]);

      // A missing parent, a cycle, or a non-text type leaves .zasm to select both providers.
      foreach (var file in new[] { "example.unhandled.zasm", "example.cycle.zasm", "example.nontext.zasm" })
      {
        Assert.IsInstanceOfType<ZasmHighlighting>(host.GetEditorSyntaxBundleForFile(file));
        Assert.IsInstanceOfType<ZasmIntelliSenseProvider>(host.GetEditorIntelliSenseProviderForFile(file));
      }

      // Direct extension lookup must also accept uppercase extensions.
      Assert.IsInstanceOfType<ZasmHighlighting>(host.GetEditorSyntaxBundle(".ZASM"));
      Assert.IsInstanceOfType<ZasmIntelliSenseProvider>(host.GetEditorIntelliSenseProvider(".ZASM"));

      // Return no provider when neither MIME nor extension lookup succeeds.
      Assert.IsNull(host.GetEditorSyntaxBundleForFile("unknown.unregistered"));
      Assert.IsNull(host.GetEditorIntelliSenseProviderForFile("unknown.unregistered"));
    }
    finally
    {
      // Remove the temporary manifest and registry even if an assertion fails.
      directory.Delete(true);
    }
  }

  /// <summary>Checks that removing, re-adding and deleting a discovered source preserve other items.</summary>
  /// <param name="name">Manifest filename.</param>
  /// <param name="entry">Startup declaration.</param>
  /// <param name="file">Source name containing a literal list separator.</param>
  [TestMethod]
  [DataRow("Demo.zproj", "<Entry Path='main.zasm'/>", "a;b.zasm")]
  [DataRow("Demo.nsisproj", "<Startup>setup.nsi</Startup>", "a;b.nsh")]
  public void DiscoveredFileRemovalRoundTrips(string name, string entry, string file)
  {
    using var folder = new TemporaryDirectory();
    var project = Path.Combine(folder.Path, name);
    var path = Path.Combine(folder.Path, file);
    File.WriteAllText(project, $"<Project>{entry}</Project>");
    File.WriteAllText(path, "keep");
    var loader = AddinHost.Default.Workspaces;
    Assert.Contains(path, loader.Load(project).StartupProject!.Files);
    loader.RemoveProjectFile(project, path);
    Assert.AreEqual("keep", File.ReadAllText(path));
    Assert.Contains("%3B", File.ReadAllText(project));
    Assert.DoesNotContain(path, loader.Load(project).StartupProject!.Files);
    Assert.AreEqual(path, loader.AddExistingFiles(project, [path]).Single());
    Assert.IsNull(XDocument.Load(project).Root!.Element("ItemGroup"));
    Assert.IsNull(XDocument.Load(project).Root!.Element("File"));
    loader.RemoveProjectFile(project, path, deleteFromDisk: true);
    Assert.IsFalse(File.Exists(path));
    File.WriteAllText(path, "recreated");
    Assert.Contains(path, loader.Load(project).StartupProject!.Files);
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
      Assert.IsEmpty(loader.AddExistingFiles(project, [valid]));
      Assert.AreEqual(original, File.ReadAllText(project));
      Assert.Contains(valid, loader.Load(project).StartupProject!.Files);

      var entry = Path.Combine(folder.FullName, "first.example");
      Assert.ThrowsExactly<InvalidDataException>(() => loader.RemoveProjectFile(project, entry));
      Assert.AreEqual(entry, loader.RemoveProjectFile(project, valid).EntryPath);
      Assert.AreEqual(invalid, loader.Load(project).StartupProject!.Files.Single());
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

  private static void VerifyXmlHighlighting(IEditorSyntaxBundle bundle)
  {
    const string xml = """
      <?xml version="1.0"?>
      <root key='x>y &amp; &#65; &#x42;'>text</root>
      <!-- comment
      continued -->
      <![CDATA[<node>]]>
      """;

    foreach (var darkTheme in new[] { true, false })
    {
      var definition = EditorHighlighting.GetDefinition(bundle, darkTheme);
      Assert.IsNotNull(definition);
      using var highlighter = new DocumentHighlighter(new TextDocument(xml), definition);
      Assert.Contains("Directive", highlighter.HighlightLine(1).Sections.Select(section => section.Color.Name));
      var elementColors = highlighter.HighlightLine(2).Sections.Select(section => section.Color.Name).ToArray();
      foreach (var color in new[] { "Tag", "Attribute", "String", "Entity" })
        Assert.Contains(color, elementColors);
      Assert.AreEqual(3, elementColors.Count(color => color == "Entity"));

      Assert.Contains("Comment", highlighter.HighlightLine(4).Sections.Select(section => section.Color.Name));
      Assert.Contains("CData", highlighter.HighlightLine(5).Sections.Select(section => section.Color.Name));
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
