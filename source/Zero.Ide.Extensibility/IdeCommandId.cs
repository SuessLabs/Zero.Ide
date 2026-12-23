// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Text;

namespace Zero.Ide.Extensibility;

/// <summary>Stable identifiers for built-in window commands.</summary>
public static class IdeCommandId
{
  public const string New = "Zero.Ide.File.New";
  public const string NewProject = "Zero.Ide.File.NewProject";
  public const string Open = "Zero.Ide.File.Open";
  public const string OpenFolder = "Zero.Ide.File.OpenFolder";
  public const string Save = "Zero.Ide.File.Save";
  public const string SaveAs = "Zero.Ide.File.SaveAs";
  public const string SaveAll = "Zero.Ide.File.SaveAll";
  public const string CloseDocument = "Zero.Ide.File.CloseDocument";
  public const string CloseFolder = "Zero.Ide.File.CloseFolder";
  public const string CloseSolution = "Zero.Ide.File.CloseSolution";
  public const string SaveFolderAsSolution = "Zero.Ide.File.SaveFolderAsSolution";
  public const string SaveSelectedManifest = "Zero.Ide.File.SaveSelectedManifest";
  public const string SaveSolutionAs = "Zero.Ide.File.SaveSolutionAs";
  public const string Exit = "Zero.Ide.File.Exit";
  public const string BuildOutput = "Zero.Ide.View.BuildOutput";
  public const string ShowSolutionExplorer = "Zero.Ide.View.ShowSolutionExplorer";
  public const string Build = "Zero.Ide.Build.Build";
  public const string Rebuild = "Zero.Ide.Build.Rebuild";
  public const string Clean = "Zero.Ide.Build.Clean";
  public const string BuildAndRun = "Zero.Ide.Build.BuildAndRun";
  public const string Start = "Zero.Ide.Debug.Start";
  public const string DebugContinue = "Zero.Ide.Debug.Continue";
  public const string DebugPlayPause = "Zero.Ide.Debug.PlayPause";
  public const string DebugStepOver = "Zero.Ide.Debug.StepOver";
  public const string DebugStop = "Zero.Ide.Debug.Stop";
  public const string ToggleBreakpoint = "Zero.Ide.Debug.ToggleBreakpoint";
  public const string Options = "Zero.Ide.Tools.Options";
  public const string ThemeCoolSlate = "Zero.Ide.Tools.ThemeCoolSlate";
  public const string ThemeDark = "Zero.Ide.Tools.ThemeDark";
  public const string ThemeLight = "Zero.Ide.Tools.ThemeLight";
  public const string ThemeSystem = "Zero.Ide.Tools.ThemeSystem";
  public const string About = "Zero.Ide.Help.About";
  public const string CheckForUpdates = "Zero.Ide.Help.CheckForUpdates";
}
