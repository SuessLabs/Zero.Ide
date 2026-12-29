// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Addins.NsisLanguage;

/// <summary>Shares the NSIS and nsL command catalogues between highlighting and IntelliSense.</summary>
internal static class NsisInstructions
{
  internal static IReadOnlyList<EditorCompletionItem> Commands { get; } = LoadCommands();
  internal static IReadOnlyList<EditorCompletionItem> NslCommands { get; } = LoadNslCommands();
  internal static IReadOnlyList<EditorCompletionItem> Variables { get; } = LoadVariables();

  /// <summary>Returns instruction names, leaving punctuation-prefixed directives to the XSHD rules.</summary>
  internal static IEnumerable<string> Keywords(IReadOnlyList<EditorCompletionItem> commands)
  {
    foreach (var command in commands)
      if (char.IsLetter(command.Text[0]))
        yield return command.Text;
  }

  private static List<EditorCompletionItem> LoadCommands()
  {
    // Commands.txt contains the command signatures from MakeNSIS 3.11 /CMDHELP.
    var type = typeof(NsisInstructions);
    using var stream = type.Assembly.GetManifestResourceStream(type, "Commands.txt")
      ?? throw new InvalidOperationException("Missing embedded NSIS command signatures.");

    using var reader = new StreamReader(stream);
    var items = new List<EditorCompletionItem>();
    while (reader.ReadLine() is { } signature)
    {
      var command = signature.Split(' ', 2)[0];
      items.Add(new EditorCompletionItem(command, command, [signature]));
    }

    return items;
  }

  private static List<EditorCompletionItem> LoadNslCommands()
  {
    var items = new List<EditorCompletionItem>();
    const string words =
      "function return section sectiongroup uninstall page if else while for break continue true false " +
      "returnvar toint eval defined type format length nsisconst #define #macro #if #else #include #nsis";

    foreach (var word in words.Split(' '))
      items.Add(new EditorCompletionItem(word, word, [word.StartsWith('#') ? "nsL directive" : "nsL keyword or built-in"]));

    foreach (var item in Commands)
      if (!item.Text.StartsWith('!'))
        items.Add(new EditorCompletionItem(item.Text, item.Text, ["NSIS instruction in nsL"]));

    return items;
  }

  private static List<EditorCompletionItem> LoadVariables()
  {
    var items = new List<EditorCompletionItem>();
    foreach (var name in "INSTDIR OUTDIR EXEDIR EXEFILE EXEPATH CMDLINE LANGUAGE TEMP PLUGINSDIR WINDIR SYSDIR PROGRAMFILES PROGRAMFILES32 PROGRAMFILES64 COMMONFILES DESKTOP SMPROGRAMS SMSTARTUP STARTMENU APPDATA LOCALAPPDATA DOCUMENTS PROFILE HWNDPARENT".Split(' '))
      items.Add(new EditorCompletionItem("$" + name, "$" + name, ["NSIS built-in variable"]));

    for (var i = 0; i < 10; i++)
    {
      items.Add(new EditorCompletionItem("$" + i, "$" + i, ["General-purpose register"]));
      items.Add(new EditorCompletionItem("$R" + i, "$R" + i, ["General-purpose register"]));
    }

    return items;
  }
}
