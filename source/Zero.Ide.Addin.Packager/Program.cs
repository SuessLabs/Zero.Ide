// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: Program.cs

using System;

namespace Zero.Ide.Addin.Packager;

/// <summary>Translates the MSBuild target's arguments and packaging errors into a process exit code.</summary>
internal static class Program
{
  private const string ErrorFormat = "Zero.Ide.Addin.Packager : error ZERO001: {0}";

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
      AddinPackager.Pack(args[0], args[1], args[2], args[3], args[4]);
      return 0;
    }
    catch (Exception ex)
    {
      Console.Error.WriteLine(ErrorFormat, ex.Message);
      return 1;
    }
  }
}
