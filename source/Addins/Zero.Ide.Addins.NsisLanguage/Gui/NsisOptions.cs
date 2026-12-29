// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using Zero.Ide.Extensibility.Options;

namespace Zero.Ide.Addins.NsisLanguage.Gui;

public sealed class NsisOptions : IOptionsPageProvider
{
  public IReadOnlyList<IdeOption> Fields { get; } =
  [
    new IdeOption(
      "Path",
      "NSIS Path",
      Hint: "Select the folder containing makensis.exe.")
    {
      BrowseFolder = true,
      DownloadUri = new Uri("https://nsis.sourceforge.io/Download"),
    },
  ];

  public string Key => "NSIS";

  /// <inheritdoc />
  public string ParentCategory => ToolsOptionsCategory.Languages;

  public string Title => "NSIS";
}
