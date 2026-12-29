// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Text;

namespace Zero.Ide.Extensibility.Commands;

/// <summary>Stable identifiers for built-in window commands.</summary>
public static class IdeCommandId
{
  /// <summary>Creates a new file.</summary>
  public const string New = "Zero.Ide.File.New";
  /// <summary>Opens the New Project wizard.</summary>
  public const string NewProject = "Zero.Ide.File.NewProject";
  /// <summary>Opens a file, project, or solution.</summary>
  public const string Open = "Zero.Ide.File.Open";
  /// <summary>Opens a folder in Solution Explorer.</summary>
  public const string OpenFolder = "Zero.Ide.File.OpenFolder";
  /// <summary>Saves the active document.</summary>
  public const string Save = "Zero.Ide.File.Save";
  /// <summary>Saves the active editor document to a chosen path.</summary>
  public const string SaveAs = "Zero.Ide.File.SaveAs";
  /// <summary>Saves modified documents and project properties.</summary>
  public const string SaveAll = "Zero.Ide.File.SaveAll";
  /// <summary>Closes the active tab after any required save prompt.</summary>
  public const string CloseDocument = "Zero.Ide.File.CloseDocument";
  /// <summary>Closes the current workspace folder.</summary>
  public const string CloseFolder = "Zero.Ide.File.CloseFolder";
  /// <summary>Closes the open project or solution.</summary>
  public const string CloseSolution = "Zero.Ide.File.CloseSolution";
  /// <summary>Creates a solution from the open folder.</summary>
  public const string SaveFolderAsSolution = "Zero.Ide.File.SaveFolderAsSolution";
  /// <summary>Saves the project or solution selected in Solution Explorer.</summary>
  public const string SaveSelectedManifest = "Zero.Ide.File.SaveSelectedManifest";
  /// <summary>Saves a copy of the current solution.</summary>
  public const string SaveSolutionAs = "Zero.Ide.File.SaveSolutionAs";
  /// <summary>Requests application shutdown.</summary>
  public const string Exit = "Zero.Ide.File.Exit";
  /// <summary>Displays compiler output and diagnostics.</summary>
  public const string BuildOutput = "Zero.Ide.View.BuildOutput";
  /// <summary>Shows the Solution Explorer tool window.</summary>
  public const string ShowSolutionExplorer = "Zero.Ide.View.ShowSolutionExplorer";
  /// <summary>Builds the current target.</summary>
  public const string Build = "Zero.Ide.Build.Build";
  /// <summary>Cleans and builds the current target.</summary>
  public const string Rebuild = "Zero.Ide.Build.Rebuild";
  /// <summary>Removes generated artifacts for the selected configuration.</summary>
  public const string Clean = "Zero.Ide.Build.Clean";
  /// <summary>Builds and launches the current target without debugging.</summary>
  public const string BuildAndRun = "Zero.Ide.Build.BuildAndRun";
  /// <summary>Builds and runs the target or continues an active debugging session.</summary>
  public const string DebugStart = "Zero.Ide.Debug.Start";
  /// <summary>Resumes execution in the debugger.</summary>
  public const string DebugContinue = "Zero.Ide.Debug.Continue";
  /// <summary>Toggles execution in the debugger.</summary>
  public const string DebugPlayPause = "Zero.Ide.Debug.PlayPause";
  /// <summary>Steps over the current instruction or call.</summary>
  public const string DebugStepOver = "Zero.Ide.Debug.StepOver";
  /// <summary>Stops the debugging session.</summary>
  public const string DebugStop = "Zero.Ide.Debug.Stop";
  /// <summary>Toggles a breakpoint on the current line.</summary>
  public const string ToggleBreakpoint = "Zero.Ide.Debug.ToggleBreakpoint";
  /// <summary>Opens the Options dialog, optionally selecting a page by key.</summary>
  public const string Options = "Zero.Ide.Tools.Options";
  /// <summary>Switches to the Cool Slate theme.</summary>
  public const string ThemeCoolSlate = "Zero.Ide.Tools.ThemeCoolSlate";
  /// <summary>Switches to the dark theme.</summary>
  public const string ThemeDark = "Zero.Ide.Tools.ThemeDark";
  /// <summary>Switches to the light theme.</summary>
  public const string ThemeLight = "Zero.Ide.Tools.ThemeLight";
  /// <summary>Follows the system theme.</summary>
  public const string ThemeSystem = "Zero.Ide.Tools.ThemeSystem";
  /// <summary>Opens the About dialog.</summary>
  public const string HelpAbout = "Zero.Ide.Help.About";
  /// <summary>Checks for an available IDE update.</summary>
  public const string HelpCheckForUpdates = "Zero.Ide.Help.CheckForUpdates";
}
