// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: Program.cs

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Lite.Addins;
using Lite.Addins.Setup;

namespace Zero.Ide.Addin.Sdk;

/// <summary>
/// Packages a compiled Zero IDE add-in for installation through the Add-in Manager.
/// The PackZeroAddin MSBuild target invokes this tool during <c>dotnet pack</c>.
/// </summary>
internal static class Program
{
  // Manifest elements shared by the IDE, the add-in and the package header.
  private const string AddinElement = "Addin";
  private const string DependenciesElement = "Dependencies";
  private const string ExtensionElement = "Extension";
  private const string ExtensionNodeElement = "ExtensionNode";
  private const string ExtensionPointElement = "ExtensionPoint";
  private const string ImportElement = "Import";
  private const string RuntimeElement = "Runtime";

  // XML attribute names are case-sensitive.
  private const string AssemblyAttribute = "assembly";
  private const string ClassAttribute = "class";
  private const string FileAttribute = "file";
  private const string IdAttribute = "id";
  private const string NameAttribute = "name";
  private const string NamespaceAttribute = "namespace";
  private const string PathAttribute = "path";
  private const string VersionAttribute = "version";

  // Host identity and package naming rules.
  private const string HostId = "Zero.Ide";
  private const string AddinIdPattern = @"\A[A-Za-z0-9_][A-Za-z0-9_.-]*\z";
  private const string VersionPattern = @"\A[0-9]+(\.[0-9]+)*\z";
  private const string ManifestExtension = ".addin.xml";
  private const string AssemblyExtension = ".dll";
  private const string HostManifestFileName = HostId + ManifestExtension;
  private const string PackageHeaderFileName = "addin.info";

  // Staging directories and relative path components.
  private const string TempDirectoryPrefix = "zero-addin-";
  private const string PayloadDirectory = "payload";
  private const string RegistryDirectory = "registry";
  private const string CurrentDirectory = ".";
  private const string ParentDirectory = "..";
  private const char Backslash = '\\';
  private const char ForwardSlash = '/';
  private const char Colon = ':';
  private const char Period = '.';
  private const char Space = ' ';
  private const char AddinVersionSeparator = ',';

  // Messages reported to MSBuild and the command line.
  private const string ErrorFormat = "Zero.Ide.Addin.Sdk : error ZERO001: {0}";
  private const string CreatedFormat = "Created {0}";
  private const string InvalidIdError = "Use a unique, fully qualified Addin id without a separate namespace.";
  private const string InvalidVersionError = "Zero IDE requires a numeric project Version such as 1.0.0.";
  private const string MissingRuntimeError = "Missing Runtime.";
  private const string MissingAssemblyFormat = "Runtime must import assembly '{0}'.";
  private const string InvalidPathFormat = "Invalid add-in file path '{0}'.";
  private const string PackageCreationError = "Lite.Addins did not create a package.";
  private const string MissingHeaderError = "Missing " + PackageHeaderFileName + ".";
  private const string PackageVerificationError = "Could not verify the generated add-in package.";
  private const string HostDependencyFormat = "Declare a dependency on " + HostId + " version {0}.";
  private const string UnknownNodeFormat = "Unknown extension node '{0}' at '{1}'.";
  private const string MissingClassFormat = "Missing public concrete class '{0}' in {1}.";

  /// <summary>Runs the packager and reports failures to MSBuild as <c>ZERO001</c>.</summary>
  /// <param name="args">
  ///   In order, the source manifest, compiled assembly, file list, package output directory
  ///   and add-in version supplied by MSBuild.
  /// </param>
  /// <returns>Zero on success or one if packaging failed.</returns>
  public static int Main(string[] args)
  {
    try
    {
      Pack(args[0], args[1], args[2], args[3], args[4]);
      return 0;
    }
    catch (Exception ex)
    {
      Console.Error.WriteLine(ErrorFormat, ex.Message);
      return 1;
    }
  }

  /// <summary>Checks whether the manifest explicitly imports the main add-in assembly.</summary>
  /// <param name="runtime">The manifest's <c>Runtime</c> element.</param>
  /// <param name="assembly">The compiled assembly file name, including its extension.</param>
  /// <returns>True if a direct <c>Import</c> child has an exact, case-sensitive assembly name match.</returns>
  private static bool ExistsImport(this XElement runtime, string assembly)
  {
    // Only direct assembly imports satisfy the main DLL requirement.
    foreach (var import in runtime.Elements(ImportElement))
    {
      if ((string?)import.Attribute(AssemblyAttribute) == assembly)
        return true;
    }

    return false;
  }

  /// <summary>
  ///   Validates the add-in, stages its files and a versioned manifest, then creates and verifies
  ///   the Lite.Addins package before replacing any package of the same name.
  /// </summary>
  /// <param name="manifest">Path to the source <c>.addin.xml</c> file, which remains unchanged.</param>
  /// <param name="assembly">Path to the main DLL. All imports are relative to its directory.</param>
  /// <param name="files">Path to the MSBuild file list, with one relative output path per line.</param>
  /// <param name="output">Directory that receives the verified <c>.mpack</c> file.</param>
  /// <param name="version">Numeric project version written into the staged manifest and package header.</param>
  /// <exception cref="InvalidDataException">The manifest, version, extension registration, import path or generated package is invalid.</exception>
  /// <exception cref="IOException">An input cannot be read or a package file cannot be written.</exception>
  private static void Pack(string manifest, string assembly, string files, string output, string version)
  {
    var root = XElement.Load(manifest);
    var id = (string?)root.Attribute(IdAttribute) ?? string.Empty;

    if (root.Name != AddinElement || !Regex.IsMatch(id, AddinIdPattern) ||
        root.Attribute(NamespaceAttribute) != null || id == HostId)
      throw new InvalidDataException(InvalidIdError);

    if (!Regex.IsMatch(version, VersionPattern))
      throw new InvalidDataException(InvalidVersionError);

    root.SetAttributeValue(VersionAttribute, version);

    var host = XElement.Load(Path.Combine(AppContext.BaseDirectory, HostManifestFileName));

    ValidateExtensions(root, host, assembly);

    var runtime = root.Element(RuntimeElement) ?? throw new InvalidDataException(MissingRuntimeError);
    var imports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // Normalize explicit imports first so MSBuild items cannot add duplicate paths.
    foreach (var import in root.Descendants(ImportElement))
    {
      var path = (string?)import.Attribute(AssemblyAttribute) ?? (string?)import.Attribute(FileAttribute) ?? string.Empty;
      imports.Add(path.Replace(Backslash, ForwardSlash));
    }

    var dll = Path.GetFileName(assembly);
    if (!runtime.ExistsImport(dll))
      throw new InvalidDataException(string.Format(MissingAssemblyFormat, dll));

    var temp = Directory.CreateTempSubdirectory(TempDirectoryPrefix);
    try
    {
      var stage = temp.CreateSubdirectory(PayloadDirectory).FullName;
      var stagedManifest = Path.Combine(stage, Path.GetFileName(manifest));

      // Register private DLLs and resources from MSBuild in the staged manifest.
      foreach (var line in File.ReadLines(files))
      {
        var path = line.Replace(Backslash, ForwardSlash);
        if (path.Length == 0 || path == Path.GetFileName(manifest) || !imports.Add(path))
          continue;

        var attribute = path.EndsWith(AssemblyExtension, StringComparison.OrdinalIgnoreCase) ? AssemblyAttribute : FileAttribute;
        runtime.Add(new XElement(ImportElement, new XAttribute(attribute, path)));
      }

      // Reproduce each import's relative directory structure in the package payload.
      foreach (var path in imports)
      {
        // Reject traversal and ambiguous file names before constructing the destination.
        foreach (var segment in path.Split(ForwardSlash))
        {
          if (segment.Length == 0 || segment is CurrentDirectory or ParentDirectory ||
              segment.Contains(Colon) ||
              segment.EndsWith(Period) ||
              segment.EndsWith(Space))
          {
            throw new InvalidDataException(string.Format(InvalidPathFormat, path));
          }
        }

        var destination = Path.Combine(stage, path);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(Path.Combine(Path.GetDirectoryName(assembly)!, path), destination);
      }

      root.Save(stagedManifest);
      using var registry = new AddinRegistry(Path.Combine(temp.FullName, RegistryDirectory));
      var service = new SetupService(registry);
      var packages = service.BuildPackage(new ConsoleProgressStatus(false), temp.FullName, stagedManifest);

      if (packages.Length != 1)
        throw new InvalidDataException(PackageCreationError);

      // Lite.Addins 1.5 can omit XML dependencies when serializing addin.info.
      // The manager checks this header before extracting the full manifest.
      using (var archive = ZipFile.Open(packages[0], ZipArchiveMode.Update))
      {
        var entry = archive.GetEntry(PackageHeaderFileName) ?? throw new InvalidDataException(MissingHeaderError);
        XElement header;
        using (var stream = entry.Open())
          header = XElement.Load(stream);

        header.Element(DependenciesElement)?.Remove();
        header.Add(root.Element(DependenciesElement));
        entry.Delete();
        using var writer = archive.CreateEntry(PackageHeaderFileName).Open();
        header.Save(writer);
      }

      var info = SetupService.ReadAddinHeader(packages[0]);
      if (info.Id != id + AddinVersionSeparator + version || info.Dependencies.Count == 0)
        throw new InvalidDataException(PackageVerificationError);

      Directory.CreateDirectory(output);

      var target = Path.GetFullPath(Path.Combine(output, Path.GetFileName(packages[0])));
      File.Move(packages[0], target, true);
      Console.WriteLine(CreatedFormat, target);
    }
    finally
    {
      temp.Delete(true);
    }
  }

  /// <summary>
  /// Checks the host API dependency and extension registrations against the bundled IDE manifest.
  /// Resolves declared class names from metadata without executing the add-in.
  /// </summary>
  /// <param name="root">The add-in manifest's root element.</param>
  /// <param name="host">The IDE manifest declaring the API version, extension paths and allowed nodes.</param>
  /// <param name="assembly">Path to the main add-in assembly containing the registered types.</param>
  /// <exception cref="InvalidDataException">
  /// The host dependency is missing or incompatible, a path and node pair is unknown,
  /// or a declared class does not name a public, non-abstract top-level type.
  /// </exception>
  /// <exception cref="BadImageFormatException">The assembly lacks readable .NET metadata.</exception>
  private static void ValidateExtensions(XElement root, XElement host, string assembly)
  {
    bool compatible = false;
    var hostVersion = (string?)host.Attribute(VersionAttribute);

    // Require an explicit dependency on the API version bundled with the SDK.
    foreach (var dependency in root.Element(DependenciesElement)?.Elements(AddinElement) ?? [])
    {
      if ((string?)dependency.Attribute(IdAttribute) == HostId &&
          (string?)dependency.Attribute(VersionAttribute) == hostVersion)
      {
        compatible = true;
        break;
      }
    }

    if (!compatible)
      throw new InvalidDataException(string.Format(HostDependencyFormat, hostVersion));

    var nodes = new HashSet<(string?, string?)>();

    // Index the extension paths declared by the IDE before checking add-in contributions.
    foreach (var point in host.Elements(ExtensionPointElement))
    {
      var path = (string?)point.Attribute(PathAttribute);

      // A node name is valid only at the paths that explicitly allow it.
      foreach (var node in point.Elements(ExtensionNodeElement))
        nodes.Add((path, (string?)node.Attribute(NameAttribute)));
    }

    // Read metadata without executing the developer's assembly or loading the IDE.
    using var pe = new PEReader(File.OpenRead(assembly));
    var metadata = pe.GetMetadataReader();
    var classes = new HashSet<string>();

    // Collect the qualified names of public, non-abstract top-level types for class lookup.
    foreach (var handle in metadata.TypeDefinitions)
    {
      var type = metadata.GetTypeDefinition(handle);
      if ((type.Attributes & (TypeAttributes.VisibilityMask | TypeAttributes.Abstract)) == TypeAttributes.Public)
      {
        classes.Add((metadata.GetString(type.Namespace) + Period + metadata.GetString(type.Name)).TrimStart(Period));
      }
    }

    // Each extension groups contributions under a single host path.
    foreach (var extension in root.Elements(ExtensionElement))
    {
      var path = (string?)extension.Attribute(PathAttribute);

      // Check each contribution against the host and resolve its optional implementation class.
      foreach (var node in extension.Elements())
      {
        if (!nodes.Contains((path, node.Name.LocalName)))
          throw new InvalidDataException(string.Format(UnknownNodeFormat, node.Name, path));

        if (node.Attribute(ClassAttribute) is { } name && !classes.Contains(name.Value))
          throw new InvalidDataException(string.Format(MissingClassFormat, name.Value, assembly));
      }
    }
  }
}
