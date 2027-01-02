// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using AvaloniaEdit.Document;
using Prism.Commands;
using Zero.Ide.Core.Models;
using Zero.Ide.Core.Services;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Extensibility.Formatting;
using Zero.Ide.Services.Editor;
using Zero.Ide.Services.Workspace;

namespace Zero.Ide.ViewModels.Editor;

/// <summary>Tracks a text document, its saved state, editor commands and breakpoints.</summary>
public partial class EditorViewModel : ViewModelBase, IDisposable
{
  private readonly List<TextAnchor> _breakpoints = [];
  private readonly ISettingsService? _settingsService;

  private IReadOnlyList<CompilerDiagnostic> _diagnostics = [];
  private TextDocument _document = new();
  private IEditorActions? _editorActions;
  private IReadOnlySet<int>? _executableLines;
  private int _executionLine;
  private string _fileName = "Untitled";
  private bool _isDebugReadOnly;
  private string? _localFilePath;
  private bool _missingBaseline;
  private CodeFormattingOptions? _projectFormatting;
  private int _revision;
  private string _savedText = string.Empty;
  private string _searchText = string.Empty;

  /// <summary>Initializes the text buffer and binds commands to the active editor actions.</summary>
  /// <param name="settingsService">The optional source of IDE editing preferences.</param>
  public EditorViewModel(ISettingsService? settingsService = null)
  {
    CmdUndo = CreateEditorCommand(actions => actions.CanUndo, actions => actions.Undo());
    CmdRedo = CreateEditorCommand(actions => actions.CanRedo, actions => actions.Redo());
    CmdCut = CreateEditorCommand(actions => actions.CanCut, actions => actions.Cut());
    CmdCopy = CreateEditorCommand(actions => actions.CanCopy, actions => actions.Copy());
    CmdPaste = CreateEditorCommand(actions => actions.CanPaste, actions => actions.Paste());
    CmdFindNext = CreateEditorCommand(actions => actions.CanSearch && !string.IsNullOrEmpty(SearchText), actions => actions.FindNext(SearchText));

    _settingsService = settingsService;

    _settingsService?.SettingsChanged += OnSettingsChanged;
    _document.UndoStack.SizeLimit = 1000;
    _document.TextChanged += OnTextChanged;
    _document.Changing += OnDocumentChanging;
  }

  /// <summary>Gets the change counter used to redraw breakpoint markers.</summary>
  public int BreakpointRevision { get; private set; }

  /// <summary>Gets the text anchors that track breakpoints across edits.</summary>
  public IReadOnlyList<TextAnchor> Breakpoints => _breakpoints;

  /// <summary>Gets or sets the one-based caret line.</summary>
  public int CaretLine { get; set; } = 1;

  /// <summary>Gets the command that copies the selection.</summary>
  public DelegateCommand CmdCopy { get; }

  /// <summary>Gets the command that cuts the selection.</summary>
  public DelegateCommand CmdCut { get; }

  /// <summary>Gets the command that selects the next search match.</summary>
  public DelegateCommand CmdFindNext { get; }

  /// <summary>Gets the command that inserts clipboard text.</summary>
  public DelegateCommand CmdPaste { get; }

  /// <summary>Gets the command that reapplies an undone edit.</summary>
  public DelegateCommand CmdRedo { get; }

  /// <summary>Gets the command that reverses the last edit.</summary>
  public DelegateCommand CmdUndo { get; }

  /// <summary>Gets the editable text buffer shared with the view.</summary>
  public TextDocument Document => _document;

  /// <summary>Gets or sets the line highlighted by the debugger.</summary>
  public int ExecutionLine { get => _executionLine; set => SetProperty(ref _executionLine, value); }

  /// <summary>Gets the name used to identify the document.</summary>
  public string FileName { get => _fileName; private set => SetProperty(ref _fileName, value); }

  /// <summary>Gets or sets whether debugging prevents editing.</summary>
  public bool IsDebugReadOnly { get => _isDebugReadOnly; set => SetProperty(ref _isDebugReadOnly, value); }

  /// <summary>Gets whether the buffer differs from its saved text.</summary>
  public bool IsModified => _missingBaseline || Text != _savedText;

  // A new document must start with a fresh undo history.
  /// <summary>Gets the revision incremented when a new text buffer is loaded.</summary>
  public int Revision { get => _revision; private set => SetProperty(ref _revision, value); }

  /// <summary>Gets or sets the string used by Find Next.</summary>
  public string SearchText
  {
    get => _searchText;
    set
    {
      if (SetProperty(ref _searchText, value ?? string.Empty)) CmdFindNext.RaiseCanExecuteChanged();
    }
  }

  /// <summary>Gets the effective editor preferences.</summary>
  public IdeSettings Settings
  {
    get
    {
      var settings = _settingsService?.Ide ?? IdeSettings.Default;
      return ProjectFormatting is { } style ? settings with
      {
        IndentationSize = style.IndentWidth,
        ConvertTabsToSpaces = style.Spaces,
        TrimTrailingWhitespaceOnSave = style.Trim,
      } : settings;
    }
  }

  /// <summary>Gets or sets the full document text.</summary>
  public string Text
  {
    get => Document.Text;
    set
    {
      var text = value ?? string.Empty;
      if (Document.Text != text)
        Document.Text = text;
    }
  }

  internal int CaretColumn { get; set; } = 1;

  /// <summary>Gets the current build markers for this source file.</summary>
  internal IReadOnlyList<CompilerDiagnostic> Diagnostics { get => _diagnostics; set => SetProperty(ref _diagnostics, value); }

  internal double HorizontalOffset { get; set; }

  /// <summary>Gets or sets the local path used by language services.</summary>
  internal string? LocalFilePath { get => _localFilePath; set => SetProperty(ref _localFilePath, value); }

  /// <summary>Gets the text recorded when the document was opened.</summary>
  internal string OpenedText { get; private set; } = string.Empty;

  /// <summary>Gets the requested position until the docked view has loaded.</summary>
  internal (int Line, int Column, int Length)? PendingLocation { get; set; }

  internal EditorPosition Position => new(CaretLine, CaretColumn, HorizontalOffset, VerticalOffset);

  /// <summary>Gets or sets the formatting overrides for the owning project.</summary>
  internal CodeFormattingOptions? ProjectFormatting
  {
    get => _projectFormatting;
    set
    {
      if (SetProperty(ref _projectFormatting, value))
        RaisePropertyChanged(nameof(Settings));
    }
  }

  /// <summary>Gets or sets the callback that reads the project entry source for IntelliSense.</summary>
  internal Func<string?>? ReadProjectEntryText { get; set; }

  /// <summary>Gets the last saved text used for change detection.</summary>
  internal string SavedText => _savedText;

  /// <summary>Gets the current editor selection or the pending search result.</summary>
  internal (int Start, int Length) Selection => PendingLocation is { } location
    ? (Document.GetOffset(location.Line, location.Column), location.Length)
    : _editorActions?.Selection ?? default;

  /// <summary>Gets the service providing editor preferences.</summary>
  internal ISettingsService? SettingsService => _settingsService;

  internal double VerticalOffset { get; set; }

  /// <summary>Connects commands to the attached editor control.</summary>
  /// <param name="actions">The actions exposed by the editor control.</param>
  public void AttachEditorActions(IEditorActions actions)
  {
    ArgumentNullException.ThrowIfNull(actions);
    if (ReferenceEquals(_editorActions, actions))
      return;

    _editorActions?.StateChanged -= OnEditorStateChanged;
    _editorActions = actions;
    _editorActions.StateChanged += OnEditorStateChanged;

    RefreshEditorCommands();
  }

  /// <summary>Disconnects actions if they still belong to the attached editor.</summary>
  /// <param name="actions">The actions exposed by the editor control.</param>
  public void DetachEditorActions(IEditorActions actions)
  {
    // A previously detached view must not disconnect a newer editor.
    if (!ReferenceEquals(_editorActions, actions))
      return;

    _editorActions.StateChanged -= OnEditorStateChanged;
    _editorActions = null;
    RefreshEditorCommands();
  }

  /// <summary>Releases editor and settings subscriptions.</summary>
  public void Dispose()
  {
    _settingsService?.SettingsChanged -= OnSettingsChanged;
    _document.TextChanged -= OnTextChanged;
    _document.Changing -= OnDocumentChanging;

    if (_editorActions is not null)
      DetachEditorActions(_editorActions);
  }

  /// <summary>Checks for a breakpoint anchored on a source line.</summary>
  /// <param name="line">The one-based source line.</param>
  /// <returns>True if the line has a breakpoint.</returns>
  public bool HasBreakpoint(int line)
  {
    foreach (var anchor in _breakpoints)
      if (!anchor.IsDeleted && anchor.Line == line) return true;
    return false;
  }

  /// <summary>Checks whether the debugger can bind a breakpoint on a source line.</summary>
  /// <param name="line">The one-based source line.</param>
  /// <returns>True if the debug map marks the line as executable.</returns>
  public bool IsBreakpointBound(int line) => _executableLines?.Contains(line) == true;

  /// <summary>Loads source text and establishes a clean document baseline.</summary>
  /// <param name="text">The initial contents of the document.</param>
  /// <param name="fileName">The name associated with the document.</param>
  public void Load(string text, string fileName)
  {
    _breakpoints.Clear();
    _bookmarks.Clear();
    CollapsedHeadings.Clear();

    _executableLines = null;
    ExecutionLine = 0;

    _missingBaseline = false;
    OpenedText = _savedText = text;

    _document.TextChanged -= OnTextChanged;
    _document.Changing -= OnDocumentChanging;
    _document = new TextDocument(text);
    _document.UndoStack.SizeLimit = 1000;
    _document.TextChanged += OnTextChanged;
    _document.Changing += OnDocumentChanging;

    RaisePropertyChanged(nameof(Document));
    RaisePropertyChanged(nameof(Text));
    FileName = fileName;
    Revision++;

    RaisePropertyChanged(nameof(IsModified));
    RaisePropertyChanged(nameof(Breakpoints));
  }

  /// <summary>Records the saved file name and text for subsequent change detection.</summary>
  /// <param name="fileName">The name associated with the document.</param>
  /// <param name="savedText">The text written to storage.</param>
  public void MarkSaved(string fileName, string savedText)
  {
    _missingBaseline = false;
    _savedText = savedText;
    FileName = fileName;

    RaisePropertyChanged(nameof(SavedText));
    RaisePropertyChanged(nameof(IsModified));
  }

  /// <summary>Updates a renamed document's display name without altering its text, undo history, breakpoints, or saved baseline.</summary>
  /// <param name="fileName">The new filename including its extension.</param>
  public void Rename(string fileName) => FileName = fileName;

  /// <summary>Updates the set of lines where breakpoints can bind.</summary>
  /// <param name="lines">The executable line numbers from the debug map.</param>
  public void SetExecutableLines(IReadOnlySet<int>? lines)
  {
    _executableLines = lines;
    RaisePropertyChanged(nameof(Breakpoints));
  }

  /// <summary>Adds or removes a breakpoint at the requested line.</summary>
  /// <param name="line">The one-based source line.</param>
  public void ToggleBreakpoint(int line)
  {
    if (line < 1 || line > Document.LineCount) return;
    for (int i = 0; i < _breakpoints.Count; i++)
    {
      if (_breakpoints[i].IsDeleted || _breakpoints[i].Line != line)
        continue;

      _breakpoints.RemoveAt(i);
      BreakpointRevision++;

      RaisePropertyChanged(nameof(Breakpoints));
      RaisePropertyChanged(nameof(BreakpointRevision));
      return;
    }

    var anchor = Document.CreateAnchor(Document.GetLineByNumber(line).Offset);
    anchor.MovementType = AnchorMovementType.AfterInsertion;
    anchor.SurviveDeletion = true;

    _breakpoints.Add(anchor);
    BreakpointRevision++;

    RaisePropertyChanged(nameof(Breakpoints));
    RaisePropertyChanged(nameof(BreakpointRevision));
  }

  /// <summary>Removes whitespace at the ends of lines.</summary>
  public void TrimTrailingWhitespace()
  {
    // Edit in place so caret/selection anchors survive and cleanup is one undo step.
    Document.BeginUpdate();
    try
    {
      for (var index = Document.LineCount; index >= 1; index--)
      {
        var line = Document.GetLineByNumber(index);
        var end = line.EndOffset;
        var trimmedEnd = end;

        while (trimmedEnd > line.Offset && char.IsWhiteSpace(Document.GetCharAt(trimmedEnd - 1)))
          trimmedEnd--;

        if (trimmedEnd < end) Document.Remove(trimmedEnd, end - trimmedEnd);
      }
    }
    finally
    {
      Document.EndUpdate();
    }
  }

  /// <summary>Formats the buffer in one undo step, preferring project settings over IDE defaults.</summary>
  /// <param name="formatter">The formatter registered for this file type.</param>
  internal void Format(ICodeFormatter formatter)
  {
    var settings = Settings;

    var options = ProjectFormatting
      ?? new CodeFormattingOptions(
        ColumnWidth: CodeFormattingOptions.DefaultColumnWidth,
        TabWidth: settings.IndentationSize,
        IndentWidth: settings.IndentationSize,
        LineEndings: CodeFormattingOptions.DefaultLineEndingsPreserve,
        Spaces: settings.ConvertTabsToSpaces,
        Trim: settings.TrimTrailingWhitespaceOnSave);

    var formatted = formatter.Format(Text, options);
    if (formatted != Text)
      Document.Replace(0, Document.TextLength, formatted);
  }

  /// <summary>Requests a caret move or a selection when the editor becomes visible.</summary>
  /// <param name="line">One-based line.</param>
  /// <param name="column">One-based column.</param>
  /// <param name="length">Number of characters to select.</param>
  internal void NavigateTo(int line, int column = 1, int length = 0)
  {
    PendingLocation = (line, Math.Max(1, column), length);
    CaretLine = line;
    CaretColumn = Math.Max(1, column);
    RaisePropertyChanged(nameof(PendingLocation));
  }

  /// <summary>Protects a deleted file or a detached recovery copy even when its buffer is empty.</summary>
  internal void RequireSave()
  {
    _missingBaseline = true;
    RaisePropertyChanged(nameof(IsModified));
  }

  /// <summary>Clamps saved positions to the current text after an external edit or session restore.</summary>
  /// <param name="position">Caret and viewport captured from the previous document view.</param>
  internal void RestorePosition(EditorPosition position)
  {
    CaretLine = Math.Clamp(position.Line, 1, Document.LineCount);
    CaretColumn = Math.Clamp(position.Column, 1, Document.GetLineByNumber(CaretLine).Length + 1);
    HorizontalOffset = Math.Max(0, position.Horizontal);
    VerticalOffset = Math.Max(0, position.Vertical);
    RaisePropertyChanged(nameof(Position));
  }

  /// <summary>Creates a command that delegates to the currently attached editor.</summary>
  /// <param name="canExecute">The predicate that determines command availability.</param>
  /// <param name="execute">The action to run against the editor.</param>
  /// <returns>A command that checks the current editor before executing.</returns>
  private DelegateCommand CreateEditorCommand(Func<IEditorActions, bool> canExecute, Action<IEditorActions> execute) =>
    new(() =>
    {
      if (_editorActions is { } actions && canExecute(actions))
        execute(actions);
    }, () => _editorActions is { } actions && canExecute(actions));

  /// <summary>Removes breakpoints affected by a pending text deletion.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The document change event data.</param>
  private void OnDocumentChanging(object? sender, DocumentChangeEventArgs e)
  {
    if (e.RemovalLength == 0) return;
    for (int i = _breakpoints.Count - 1; i >= 0; i--)
    {
      var anchor = _breakpoints[i];
      if (anchor.IsDeleted)
      {
        _breakpoints.RemoveAt(i);
        continue;
      }

      var line = Document.GetLineByNumber(anchor.Line);
      if (line.Offset >= e.Offset && line.EndOffset <= e.Offset + e.RemovalLength)
        _breakpoints.RemoveAt(i);
    }
  }

  /// <summary>Refreshes command availability after an editor state change.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The event data.</param>
  private void OnEditorStateChanged(object? sender, EventArgs e) =>
      RefreshEditorCommands();

  /// <summary>Notifies the view that editor preferences changed.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The event data.</param>
  private void OnSettingsChanged(object? sender, EventArgs e) =>
    RaisePropertyChanged(nameof(Settings));

  /// <summary>Updates document state and removes deleted breakpoint anchors after editing.</summary>
  /// <param name="sender">The event source.</param>
  /// <param name="e">The event data.</param>
  private void OnTextChanged(object? sender, EventArgs e)
  {
    PendingLocation = null;
    if (Diagnostics.Count > 0)
      Diagnostics = [];

    _breakpoints.RemoveAll(anchor => anchor.IsDeleted);
    _bookmarks.RemoveAll(anchor => anchor.IsDeleted);
    BreakpointRevision++;
    _executableLines = null;

    RaisePropertyChanged(nameof(Breakpoints));
    RaisePropertyChanged(nameof(BreakpointRevision));
    RaisePropertyChanged(nameof(Text));
    RaisePropertyChanged(nameof(IsModified));
  }

  /// <summary>Reevaluates commands that depend on the attached editor.</summary>
  private void RefreshEditorCommands()
  {
    CmdUndo.RaiseCanExecuteChanged();
    CmdRedo.RaiseCanExecuteChanged();
    CmdCut.RaiseCanExecuteChanged();
    CmdCopy.RaiseCanExecuteChanged();
    CmdPaste.RaiseCanExecuteChanged();
    CmdFindNext.RaiseCanExecuteChanged();
  }
}
