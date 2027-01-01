// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Zero.Assembly;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Addins.ZeroLanguage;

/// <summary>Suggests assembly operands based on the instruction, operand position and compilation target.</summary>
internal static partial class ZasmOperandCompletion
{
  private const StringComparison Comparison = StringComparison.OrdinalIgnoreCase;
  private const string Quoted = """(?:"(?:[^"\r\n]|"")*"?|'(?:[^'\r\n]|'')*'?)""";
  private static readonly string[] Extended32 = ["r8d", "r9d", "r10d", "r11d", "r12d", "r13d", "r14d", "r15d"];

  private static readonly string[] Registers64 =
    ["rax", "rbx", "rcx", "rdx", "rsi", "rdi", "rbp", "rsp", "r8", "r9", "r10", "r11", "r12", "r13", "r14", "r15"];

  private static readonly string[] WindowsRegisters = ["eax", "ebx", "ecx", "edx", "esi", "edi", "ebp", "esp"];

  /// <summary>Combines the operand forms that IntelliSense can suggest for the current instruction and operand position.</summary>
  [Flags]
  private enum Form
  {
    /// <summary>No operand completions are available at this position.</summary>
    None = 0,

    /// <summary>A 32-bit register supported by the current target.</summary>
    R32 = 1,

    /// <summary>A 64-bit register supported by the current target.</summary>
    R64 = 2,

    /// <summary>A bracketed memory operand addressed by a register or symbol.</summary>
    Memory = 4,

    /// <summary>A bracketed symbol or imported function used as an indirect call target.</summary>
    AbsolutePointer = 8,

    /// <summary>A label used directly as an address or branch target.</summary>
    Label = 16,

    /// <summary>An immediate integer value.</summary>
    Integer = 32,

    /// <summary>A quoted UTF-8 string for a byte data declaration.</summary>
    QuotedString = 64,

    /// <summary>An unsigned 8-bit interrupt vector for the INT instruction.</summary>
    Interrupt = 128,

    /// <summary>An unsigned 16-bit count of stack bytes to release on return with RET.</summary>
    Cleanup = 256,
  }

  public static EditorCompletionList? GetCompletions(EditorIntelliSenseQuery query, string line, int start, string mnemonic)
  {
    var (index, segmentStart, end, first) = FindOperand(line, start, query.Column);
    var operand = line.AsSpan(segmentStart, end - segmentStart);
    var trimmed = operand.Trim();
    if (!trimmed.IsEmpty && trimmed[0] is '\'' or '"')
      return null;

    var offset = trimmed.IsEmpty ? query.Column : segmentStart + operand.Length - operand.TrimStart().Length;
    var range = new EditorLineSpan(offset, trimmed.Length);
    if (query.Column < range.Start || query.Column > range.End)
      return null;

    foreach (var comment in query.Comments)
      if (comment.Start < range.End && range.Start < comment.End)
        return null;

    var document = StripComments(query.DocumentText ?? line);
    var target = FindTarget(document);
    var project = target is null && query.ReadProjectEntryText?.Invoke() is { } entry
      ? StripComments(entry) : null;
    target ??= project is null ? null : FindTarget(project);
    var linux = string.Equals(target, "linux-x64", Comparison);
    if (!linux && target is not null && !target.Equals("windows-x86", Comparison))
      return null;

    var form = GetForm(mnemonic, index, first, linux);
    if (form == Form.None)
      return null;

    var items = new List<EditorCompletionItem>();
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    if (form.HasFlag(Form.R32))
    {
      AddRegisters(WindowsRegisters, "32-bit register");
      if (linux)
        AddRegisters(Extended32, "32-bit register");
    }

    if (form.HasFlag(Form.R64))
      AddRegisters(Registers64, "64-bit register");

    if (form.HasFlag(Form.Memory))
    {
      foreach (var register in linux ? Registers64 : WindowsRegisters)
        Add($"[{register}]", "Register-indirect memory operand");
      if (linux)
        Add("[rip]", "Instruction-pointer-relative memory operand");
    }

    if ((form & (Form.Label | Form.Memory | Form.AbsolutePointer)) != 0)
    {
      AddSymbols(document);
      if (project is not null)
        AddSymbols(project);
    }

    if (form.HasFlag(Form.Integer))
    {
      Add("0", "Immediate integer");
      Add("1", "Immediate integer");
    }

    if (form.HasFlag(Form.QuotedString))
      Add("\"text\"", "UTF-8 string");
    if (form.HasFlag(Form.Interrupt))
      Add("3", "Interrupt vector (unsigned 8-bit)");
    if (form.HasFlag(Form.Cleanup))
      Add("0", "Stack cleanup count in bytes (unsigned 16-bit)");

    return items.Count == 0 ? null : new EditorCompletionList(range, items, Comparison)
    {
      TriggerOnEmptyPrefix = true,
    };

    void Add(string text, string description)
    {
      if (seen.Add(text))
        items.Add(new EditorCompletionItem(text, text, [description]));
    }

    void AddRegisters(string[] registers, string description)
    {
      foreach (var register in registers)
        Add(register, description);
    }

    void AddSymbols(string source)
    {
      foreach (var sourceLine in source.Split('\n'))
      {
        if (ZasmIntelliSenseProvider.ReadLabel(sourceLine.TrimEnd('\r')) is { } label)
        {
          if (form.HasFlag(Form.Label))
            Add(label, "Source label");
          if ((form & (Form.Memory | Form.AbsolutePointer)) != 0)
            Add($"[{label}]", "Memory operand at a source label");
        }

        var directive = sourceLine.Trim();
        if (!linux && (form & (Form.Memory | Form.AbsolutePointer)) != 0 &&
            directive.StartsWith(Keyword.ImportLib + " ", Comparison))
        {
          var imports = directive.Split(',');
          for (var i = 1; i < imports.Length; i++)
          {
            var name = imports[i].Trim();
            if (name.Length > 0)
              Add($"[{name}]", "Windows import slot");
          }
        }
      }
    }
  }

  private static (int Index, int Start, int End, string First) FindOperand(string line, int start, int column)
  {
    var index = 0;
    var first = string.Empty;
    foreach (Match match in OperandSeparatorRegex().Matches(line, start))
    {
      if (!match.Groups["comma"].Success)
        continue;

      if (match.Index >= column)
        return (index, start, match.Index, first);

      if (index == 0)
        first = line[start..match.Index].Trim();
      start = match.Index + 1;
      index++;
    }

    return (index, start, line.Length, first);
  }

  private static string? FindTarget(string source)
  {
    string? target = null;
    foreach (Match match in TargetDirectiveRegex().Matches(source))
    {
      var declared = match.Groups["target"].Value.Trim();
      if (target is not null && !target.Equals(declared, Comparison))
        return string.Empty;
      target = declared;
    }

    return target;
  }

  private static Form GetForm(string mnemonic, int index, string first, bool linux)
  {
    var registers = linux ? Form.R32 | Form.R64 : Form.R32;
    var firstRegister = Array.Exists(WindowsRegisters, r => r.Equals(first, Comparison)) ||
                        (linux && Array.Exists(Extended32, r => r.Equals(first, Comparison)))
      ? Form.R32
      : linux && Array.Exists(Registers64, r => r.Equals(first, Comparison)) ? Form.R64 : Form.None;
    var immediate = Form.Integer | Form.Label;

    return mnemonic switch
    {
      Mnemonic.DB => Form.Integer | Form.QuotedString,
      Mnemonic.DW or Mnemonic.DD => Form.Integer,
      Mnemonic.DQ when linux => Form.Integer,
      Mnemonic.MOV when index == 0 => linux ? registers | Form.Memory : registers,
      Mnemonic.MOV when index == 1 && firstRegister != Form.None =>
        immediate | Form.Memory | (linux ? firstRegister : Form.None),
      Mnemonic.MOV when index == 1 && linux && first.StartsWith('[') && first.EndsWith(']') => registers,
      Mnemonic.LEA when index == 0 => registers,
      Mnemonic.LEA when index == 1 && firstRegister != Form.None => Form.Memory,
      Mnemonic.ADD or Mnemonic.SUB or Mnemonic.AND or Mnemonic.OR or Mnemonic.XOR or Mnemonic.CMP or Mnemonic.TEST => index switch
      {
        0 => registers,
        1 when firstRegister != Form.None => firstRegister | immediate,
        _ => Form.None,
      },
      Mnemonic.PUSH when index == 0 => (linux ? Form.R64 : Form.R32) | immediate,
      Mnemonic.POP when index == 0 => linux ? Form.R64 : Form.R32,
      Mnemonic.CALL when index == 0 => linux ? Form.Label | Form.R64 | Form.Memory : Form.Label | Form.AbsolutePointer,
      Mnemonic.JMP when index == 0 => linux ? Form.Label | Form.R64 | Form.Memory : Form.Label,
      Mnemonic.JZ or Mnemonic.JNZ or Mnemonic.JZ8 or Mnemonic.JNZ8 when index == 0 => Form.Label,
      Mnemonic.INT when index == 0 => Form.Interrupt,
      Mnemonic.RET when index == 0 => Form.Cleanup,
      _ => Form.None,
    };
  }

  private static string StripComments(string source) => SourceCommentRegex().Replace(source, static match =>
    match.Groups["comment"].Success ? CommentCharacterRegex().Replace(match.Value, " ") : match.Value);

  /// <summary>Identifies comment characters to replace with spaces while preserving line breaks and source offsets.</summary>
  /// <returns>A cached regex that matches one character other than a carriage return or line feed.</returns>
  [GeneratedRegex(@"[^\r\n]")]
  private static partial Regex CommentCharacterRegex();

  /// <summary>Distinguishes operand separators from commas inside quoted strings.</summary>
  /// <returns>A cached regex whose <c>comma</c> group captures only unquoted commas.</returns>
  [GeneratedRegex(Quoted + @"|(?<comma>,)")]
  private static partial Regex OperandSeparatorRegex();

  /// <summary>Distinguishes assembly comments from comment delimiters inside quoted strings.</summary>
  /// <returns>A cached regex whose <c>comment</c> group captures line and block comments, including unfinished blocks.</returns>
  [GeneratedRegex(Quoted + @"|(?<comment>/\*[\s\S]*?(?:\*/|\z)|(?:;|//)[^\r\n]*)")]
  private static partial Regex SourceCommentRegex();

  /// <summary>Reads the target directive used to select platform-specific operand suggestions.</summary>
  /// <returns>A cached, case-insensitive regex whose <c>target</c> group captures the directive value through the end of the line.</returns>
  [GeneratedRegex(@"^[ \t]*" + Keyword.Target + @"(?=[ \t\r\n]|$)[ \t]*(?<target>[^\r\n]*)",
    RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
  private static partial Regex TargetDirectiveRegex();
}
