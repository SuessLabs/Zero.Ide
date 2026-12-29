// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using Zero.Ide.Extensibility.Options;

namespace Zero.Ide.Addins.Git;

/// <summary>Controls the statistics displayed for the active repository.</summary>
public sealed class GitOptions : IOptionsPageProvider
{
  internal const string Branch = "ShowBranch";
  internal const string Commits = "ShowBehindAhead";
  internal const string Files = "ShowChangedFiles";
  internal const string Section = "git-status-bar";

  /// <inheritdoc />
  public string Description => "Choose which Git statistics to show in the status bar.";

  /// <inheritdoc />
  public IReadOnlyList<IdeOption> Fields { get; } =
  [
    new(Branch, "Branch name", IsCheckBox: true) { DefaultValue = "true" },
    new(Files, "Changed files", IsCheckBox: true) { DefaultValue = "true" },
    new(Commits, "Commits behind / ahead", IsCheckBox: true) { DefaultValue = "true" },
  ];

  /// <inheritdoc />
  public string Key => Section;

  /// <inheritdoc />
  public string ParentCategory => ToolsOptionsCategory.VersionControl;

  /// <inheritdoc />
  public string Title => "Git";
}
