// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using Zero.Ide.Extensibility;
using Zero.Ide.Models;

namespace Zero.Ide.Addins.NsisLanguage;

public sealed class NslLanguage : NsisLanguage
{
  public NslLanguage()
    : base(true)
  {
  }
}

public class NsisLanguage : IEditorSyntaxBundle, IEditorIntelliSenseProvider
{
  private const string CommentLine1 = ";";
  private const string CommentLine2 = "#";
  private const string CommentBlockStart = "/*";

  private static readonly List<EditorCompletionItem> Commands = LoadCommands();
  private static readonly List<EditorCompletionItem> NslCommands = LoadNslCommands();
  private static readonly List<EditorCompletionItem> Variables = LoadVariables();
  private readonly bool _isAssembler;

  public NsisLanguage()
    : this(false)
  {
  }

  protected NsisLanguage(bool assembler)
  {
    _isAssembler = assembler;
    FileExtensions = assembler
      ? [NsisProjectBinding.Assembler]
      : [NsisProjectBinding.Script, NsisProjectBinding.Header];
  }

  public string FileExtension => FileExtensions[0];

  public IReadOnlyList<string> FileExtensions { get; }

  private List<EditorCompletionItem> Instructions => _isAssembler ? NslCommands : Commands;

  public EditorCompletionList? GetCompletions(EditorIntelliSenseQuery query)
  {
    var (line, column, comments, open) = query;
    if (open && column == line.Length)
      return null;

    foreach (var span in comments)
    {
      var comment = line.AsSpan(span.Start, span.Length);
      var singleLine = _isAssembler
        ? comment.StartsWith("//")
        : comment.StartsWith(";") || comment.StartsWith("#");

      if (column >= span.Start && (column < span.End || (column == span.End && singleLine)))
        return null;
    }

    var start = column;
    var end = column;
    while (start > 0 && IsToken(line[start - 1]))
      start--;

    while (end < line.Length && IsToken(line[end]))
      end++;

    var variable = start < end && line[start] == '$';
    if (!_isAssembler && !variable && !line.AsSpan(0, start).Trim().IsEmpty)
      return null;

    return new EditorCompletionList(
      new EditorLineSpan(start, end - start),
      variable ? Variables : Instructions,
      _isAssembler ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    static bool IsToken(char c) => char.IsLetterOrDigit(c) || c is '_' or '!' or '#' or '$';
  }

  public XmlReader OpenSyntax(bool darkTheme)
  {
    XNamespace ns = "http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008";
    var keywords = new XElement(ns + "Keywords", new XAttribute("color", "Instruction"));

    foreach (var command in Instructions)
      if (char.IsLetter(command.Text[0]))
        keywords.Add(new XElement(ns + "Word", command.Text));

    var escape = _isAssembler ? @"\\" : @"\$\\";

    var syntax = XElement.Parse($$"""
      <SyntaxDefinition name="{{(_isAssembler ? "nsL" : "NSIS")}}" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
        <RuleSet ignoreCase="{{(_isAssembler ? "false" : "true")}}">
          <Span color="Comment" multiline="true" begin="/\*" end="\*/" />
          <Span color="Comment" begin="{{(_isAssembler ? "//" : "[;#]")}}" />
          <Span color="String">
            <Begin>"(?:{{escape}}"|[^"])*"?|'(?:{{escape}}'|[^'])*'?|`(?:{{escape}}`|[^`])*`?</Begin>
            <End></End>
          </Span>
          <Rule color="Directive">{{(_isAssembler ? @"\#" : "!")}}\w+</Rule>
          <Rule color="Variable">\$(?:\{[^}]+\}|\([^)]+\)|\w+)</Rule>
          <Rule color="Label">[\w.]+(?=:)</Rule>
          <Rule color="Number">\b(?:0x[\da-f]+|\d+)\b</Rule>
        </RuleSet>
      </SyntaxDefinition>
      """);

    var rules = syntax.Element(ns + "RuleSet")!;
    rules.Add(keywords);

    Color("Comment", "#6A9955", "#39712D");
    Color("String", "#CE9178", "#9C2F16");
    Color("Directive", "#C586C0", "#7A238C");
    Color("Instruction", "#569CD6", "#0000FF");
    Color("Variable", "#9CDCFE", "#0066CC");
    Color("Number", "#B5CEA8", "#14664E");
    Color("Label", "#DCDCAA", "#795E26");

    return syntax.CreateReader();

    void Color(string name, string dark, string light) =>
      syntax.AddFirst(new XElement(ns + "Color", new XAttribute("name", name), new XAttribute("foreground", darkTheme ? dark : light)));
  }

  private static List<EditorCompletionItem> LoadCommands()
  {
    // Commands.txt contains the command signatures from MakeNSIS 3.11 /CMDHELP.
    using var reader = new StreamReader(typeof(NsisLanguage).Assembly.GetManifestResourceStream("Zero.Ide.Addins.NsisLanguage.Commands.txt")!);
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
