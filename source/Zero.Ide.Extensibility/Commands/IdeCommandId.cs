// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Commands;

/// <summary>Stable identifiers for built-in window commands.</summary>
public static class IdeCommandId
{
  /// <summary>Builds the current target.</summary>
  public const string Build = "Zero.Ide.Build.Build";

  /// <summary>Builds and launches the current target without debugging.</summary>
  public const string BuildAndRun = "Zero.Ide.Build.BuildAndRun";

  /// <summary>Removes generated artifacts for the selected configuration.</summary>
  public const string BuildClean = "Zero.Ide.Build.Clean";

  /// <summary>Cleans and builds the current target.</summary>
  public const string BuildRebuild = "Zero.Ide.Build.Rebuild";

  /// <summary>Resumes execution in the debugger.</summary>
  public const string DebugContinue = "Zero.Ide.Debug.Continue";

  /// <summary>Toggles execution in the debugger.</summary>
  public const string DebugPlayPause = "Zero.Ide.Debug.PlayPause";

  /// <summary>Builds and runs the target or continues an active debugging session.</summary>
  public const string DebugStart = "Zero.Ide.Debug.Start";

  /// <summary>Steps over the current instruction or call.</summary>
  public const string DebugStepOver = "Zero.Ide.Debug.StepOver";

  /// <summary>Stops the debugging session.</summary>
  public const string DebugStop = "Zero.Ide.Debug.Stop";

  /// <summary>Toggles a breakpoint on the current line.</summary>
  public const string DebugToggleBreakpoint = "Zero.Ide.Debug.ToggleBreakpoint";

  /// <summary>Closes the active tab after any required save prompt.</summary>
  public const string FileCloseDocument = "Zero.Ide.File.CloseDocument";

  /// <summary>Closes the current workspace folder.</summary>
  public const string FileCloseFolder = "Zero.Ide.File.CloseFolder";

  /// <summary>Closes the open project or solution.</summary>
  public const string FileCloseSolution = "Zero.Ide.File.CloseSolution";

  /// <summary>Requests application shutdown.</summary>
  public const string FileExit = "Zero.Ide.File.Exit";

  /// <summary>Creates a new file.</summary>
  public const string FileNew = "Zero.Ide.File.New";

  /// <summary>Opens the New Project wizard.</summary>
  public const string FileNewProject = "Zero.Ide.File.NewProject";

  /// <summary>Opens a file, project, or solution.</summary>
  public const string FileOpen = "Zero.Ide.File.Open";

  /// <summary>Opens a folder in Solution Explorer.</summary>
  public const string FileOpenFolder = "Zero.Ide.File.OpenFolder";

  /// <summary>Saves the active document.</summary>
  public const string FileSave = "Zero.Ide.File.Save";

  /// <summary>Saves modified documents and project properties.</summary>
  public const string FileSaveAll = "Zero.Ide.File.SaveAll";

  /// <summary>Saves the active editor document to a chosen path.</summary>
  public const string FileSaveAs = "Zero.Ide.File.SaveAs";

  /// <summary>Creates a solution from the open folder.</summary>
  public const string FileSaveFolderAsSolution = "Zero.Ide.File.SaveFolderAsSolution";

  /// <summary>Saves the project or solution selected in Solution Explorer.</summary>
  public const string FileSaveSelectedManifest = "Zero.Ide.File.SaveSelectedManifest";

  /// <summary>Saves a copy of the current solution.</summary>
  public const string FileSaveSolutionAs = "Zero.Ide.File.SaveSolutionAs";

  /// <summary>Opens the About dialog.</summary>
  public const string HelpAbout = "Zero.Ide.Help.About";

  /// <summary>Checks for an available IDE update.</summary>
  public const string HelpCheckForUpdates = "Zero.Ide.Help.CheckForUpdates";

  /// <summary>Opens the Options dialog, optionally selecting a page by key.</summary>
  public const string ToolsOptions = "Zero.Ide.Tools.Options";

  /// <summary>Switches to the Cool Slate theme.</summary>
  public const string ToolsThemeCoolSlate = "Zero.Ide.Tools.ThemeCoolSlate";

  /// <summary>Switches to the dark theme.</summary>
  public const string ToolsThemeDark = "Zero.Ide.Tools.ThemeDark";

  /// <summary>Switches to the light theme.</summary>
  public const string ToolsThemeLight = "Zero.Ide.Tools.ThemeLight";

  /// <summary>Follows the system theme.</summary>
  public const string ToolsThemeSystem = "Zero.Ide.Tools.ThemeSystem";

  /// <summary>Displays compiler output and diagnostics.</summary>
  public const string ViewBuildOutput = "Zero.Ide.View.BuildOutput";

  public const string ViewShowBottomPanel = "Zero.Ide.View.ShowBottomPanel";

  /// <summary>Shows the Solution Explorer tool window.</summary>
  public const string ViewShowSolutionExplorer = "Zero.Ide.View.ShowSolutionExplorer";

  /// <summary>Get active workspace solution.</summary>
  /// <remarks>Captures the solution tree on the UI thread and defers recursive file discovery.</remarks>
  public const string WorkspaceGetSolution = "Zero.Ide.Workspace.GetSolution";
}
