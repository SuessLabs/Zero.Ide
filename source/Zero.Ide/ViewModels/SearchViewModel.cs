// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Dock.Model.Mvvm.Controls;
using Prism.Commands;
using Zero.Ide.Services.Editor;

namespace Zero.Ide.ViewModels;

/// <summary>Shares find options, navigation and search cancellation across a single dockable tool.</summary>
public sealed class SearchViewModel : Tool
{
  private readonly MainWindowViewModel _shell;
  private bool _file;
  private bool _inFiles;
  private int _lastEmpty = -1;
  private bool _line;
  private string _location = "";
  private string _message = "";
  private bool _openWhenReady;
  private CancellationTokenSource? _pending;
  private bool _replace;
  private bool _running;
  private int _scope;
  private SearchHit? _selectedFile;
  private string _text = "";

  /// <summary>Initializes commands shared by the main window and floating hosts.</summary>
  /// <param name="shell">Workbench that owns this tool and its results.</param>
  internal SearchViewModel(MainWindowViewModel shell)
  {
    _shell = shell;

    Id = "Search";
    Title = "Find and Replace";
    CanFloat = true;
  }

  public string AllLabel => IsReplace ? "Preview All" : "Find All";
  public bool CanReplaceOne => Single && IsReplace;
  public bool CaseSensitive { get; set; }

  public DelegateCommand CmdClose => new(Close);
  public DelegateCommand CmdFind => new(() => Show(false, false));
  public DelegateCommand CmdFindInFiles => new(() => Show(false, true));
  public DelegateCommand CmdFindNext => new(() => Step(false));
  public DelegateCommand CmdFindPrevious => new(() => Step(true));
  public DelegateCommand CmdGoToFile => new(() => Show(false, false, file: true));
  public DelegateCommand CmdGoToLine => new(() => Show(false, false, line: true));
  public DelegateCommand CmdReplace => new(() => Show(true, false));
  public DelegateCommand CmdReplaceInFiles => new(() => Show(true, true));
  public DelegateCommand CmdReplaceOne => new(() => Step(false, true));
  public AsyncDelegateCommand CmdSearchAll => new(() => SearchAsync(false));
  public DelegateCommand CmdStop => new(Stop);

  public DelegateCommand CmdSubmit => new(async () =>
  {
    if (IsLine || IsFile)
      await GoToAsync();
    else if (InFiles || ScopeIndex != 0)
      await SearchAsync(false);
    else
      Step(false);
  });

  public IReadOnlyList<SearchHit> Files { get; private set; } = [];
  public int FocusVersion { get; private set; }
  public bool InFiles => _inFiles;
  public bool IsFile => _file;
  public bool IsLine => _line;

  public bool IsReplace
  {
    get => _replace;
    set { if (SetProperty(ref _replace, value)) NotifyMode(); }
  }

  public bool IsSearch => !_line && !_file;

  public string Location
  {
    get => _location;
    set { if (SetProperty(ref _location, value ?? "") && IsFile) _ = SearchAsync(true); }
  }

  public string Mask { get; set; } = "*";

  public string Message { get => _message; private set => SetProperty(ref _message, value); }

  public string Replacement { get; set; } = "";

  public bool Running { get => _running; private set => SetProperty(ref _running, value); }

  public int ScopeIndex
  {
    get => _scope;
    set { if (value >= 0 && SetProperty(ref _scope, value)) NotifyMode(); }
  }

  public string[] Scopes { get; } = ["Current document", "Open documents", "Current project", "Entire workspace", "Selected folder"];
  public SearchHit? SelectedFile { get => _selectedFile; set => SetProperty(ref _selectedFile, value); }

  public bool ShowMask => IsSearch && (_inFiles || ScopeIndex != 0);

  public bool Single => IsSearch && !_inFiles && ScopeIndex == 0;

  public string Text
  {
    get => _text;
    set { if (SetProperty(ref _text, value ?? "")) _lastEmpty = -1; }
  }

  public bool UseRegex { get; set; }
  public bool WholeWords { get; set; }

  /// <summary>Stops the current worker and ignores any late results.</summary>
  internal void Stop()
  {
    _openWhenReady = false;
    _pending?.Cancel();
    _pending = null;
    Running = false;
    Message = "Search stopped.";
  }

  /// <summary>Closes this tool without discarding its last query.</summary>
  private void Close()
  {
    Stop();
    _shell.DockFactory.CloseDockable(this);
  }

  /// <summary>Opens a named file or navigates to a validated line in the active editor.</summary>
  private async Task GoToAsync()
  {
    if (IsFile)
    {
      if (Running)
      {
        _openWhenReady = true;
        return;
      }

      if (SelectedFile is not { } file)
        return;
      Close();
      await _shell.OpenSearchHitAsync(file);
    }
    else if (_shell.HasActiveDocument && int.TryParse(Location, out var line) && line >= 1 && line <= _shell.Editor.Document.LineCount)
    {
      Close();
      _shell.Editor.NavigateTo(line);
    }
    else
      Message = $"Enter a line between 1 and {_shell.Editor.Document.LineCount}.";
  }

  /// <summary>Updates derived controls when the user changes command or scope.</summary>
  private void NotifyMode()
  {
    OnPropertyChanged(nameof(IsLine));
    OnPropertyChanged(nameof(IsFile));
    OnPropertyChanged(nameof(IsSearch));
    OnPropertyChanged(nameof(InFiles));
    OnPropertyChanged(nameof(Single));
    OnPropertyChanged(nameof(CanReplaceOne));
    OnPropertyChanged(nameof(ShowMask));
    OnPropertyChanged(nameof(AllLabel));
  }

  /// <summary>Captures match options and the optional replacement for a single operation.</summary>
  /// <param name="replace">Whether to expand capture groups.</param>
  private SearchQuery Query(bool replace) => new(Text, replace ? Replacement ?? "" : null,
    CaseSensitive, WholeWords, UseRegex, ShowMask ? Mask ?? "" : "");

  /// <summary>Filters file names or searches a snapshot off the dispatcher, discarding obsolete requests.</summary>
  /// <param name="namesOnly">True for the Go To File picker.</param>
  private async Task SearchAsync(bool namesOnly)
  {
    Stop();

    using var pending = new CancellationTokenSource();
    _pending = pending;

    Running = true;
    Message = "Searching…";

    try
    {
      if (namesOnly)
      {
        Files = [];
        OnPropertyChanged(nameof(Files));
        SelectedFile = null;
        await Task.Delay(100, pending.Token);
      }

      var scope = namesOnly
        ? (_shell.SolutionExplorer.Roots.Count == 0 ? SearchScope.OpenDocuments : SearchScope.Workspace)
        : (SearchScope)ScopeIndex;

      var search = _shell.CaptureSearch(scope);
      var query = namesOnly ? Query(false) with { Text = Location } : Query(IsReplace);
      var rows = await Task.Run(() => search.Run(query, namesOnly, pending.Token), pending.Token);
      pending.Token.ThrowIfCancellationRequested();
      Message = $"{rows.Count} {(namesOnly ? "files" : "matches")}";

      if (search.Skipped != 0)
        Message += $", {search.Skipped} files skipped";

      if (search.Truncated)
        Message += " (limit reached, narrow the search)";

      if (namesOnly)
      {
        Files = rows;
        OnPropertyChanged(nameof(Files));
        SelectedFile = rows.Count > 0 ? rows[0] : null;

        if (_openWhenReady && SelectedFile is { } file)
        {
          Close();
          await _shell.OpenSearchHitAsync(file);
        }
      }
      else
      {
        var summary = $"{Message} for “{query.Text}” in {Scopes[(int)scope]}";
        _shell.FindResults.Show(rows, summary, query.Replacement != null && !search.Truncated);
        _shell.CmdFindResults.Execute();
      }
    }
    catch (OperationCanceledException) when (pending.IsCancellationRequested) { }
    catch (Exception ex)
    {
      Message = ex.Message;
    }
    finally
    {
      if (_pending == pending)
      {
        _pending = null;
        Running = false;
      }
    }
  }

  /// <summary>Reuses the tool at its current location or floats it on first use.</summary>
  /// <param name="replace">Show the replacement field.</param>
  /// <param name="files">Default to workspace results.</param>
  /// <param name="line">Prompt for a line number.</param>
  /// <param name="file">Filter the workspace by filename.</param>
  private void Show(bool replace, bool files, bool line = false, bool file = false)
  {
    Stop();

    _line = line;
    _file = file;
    _inFiles = files;
    _replace = replace;
    _scope = files ? (_shell.SolutionExplorer.Roots.Count == 0 ? 1 : 3) : 0;

    Title = line ? "Go To Line" : file ? "Go To File" : "Find and Replace";
    Message = "";

    if (IsSearch)
    {
      var editor = _shell.Editor;
      var (offset, length) = editor.Selection;
      if (length > 0 && length <= 1024 && offset + length <= editor.Document.TextLength)
      {
        var selection = editor.Document.GetText(offset, length);
        if (!selection.Contains('\n'))
          Text = UseRegex ? Regex.Escape(selection) : selection;
      }
    }

    _location = line ? _shell.Editor.CaretLine.ToString() : "";

    OnPropertyChanged(nameof(Location));
    OnPropertyChanged(nameof(IsReplace));
    OnPropertyChanged(nameof(ScopeIndex));

    NotifyMode();

    _shell.DockFactory.ShowSearch();
    FocusVersion++;
    OnPropertyChanged(nameof(FocusVersion));

    if (file)
      _ = SearchAsync(true);
  }

  /// <summary>Finds a match in either direction with wraparound and optionally edits the current selection.</summary>
  /// <param name="previous">Search toward the beginning of the buffer.</param>
  /// <param name="replace">Replace only an exact selected occurrence before advancing.</param>
  private void Step(bool previous, bool replace = false)
  {
    if (Text.Length == 0)
    {
      Show(replace, false);
      return;
    }

    try
    {
      if (_shell.ActiveDocument is not { } tab)
        throw new InvalidOperationException("Open a document first.");

      var editor = tab.Editor;
      var query = Query(replace);
      var regex = query.Matcher();
      var (start, length) = editor.Selection;
      if (replace)
      {
        if (_shell.IsBusy || _shell.IsDebugging || editor.IsDebugReadOnly)
          throw new InvalidOperationException("The document is currently read-only.");

        var selected = regex.Match(editor.Text, start);
        if (selected.Success && selected.Index == start && selected.Length == length && (length > 0 || start == _lastEmpty))
        {
          var value = query.Expand(selected)!;
          editor.Document.Replace(start, length, value);
          length = value.Length;
        }
      }

      Match? target = null;
      if (previous)
      {
        Match? last = null;
        foreach (Match match in regex.Matches(editor.Text))
        {
          last = match;
          if (match.Index < start)
            target = match;
          else if (target != null)
            break;
        }

        target ??= last;
      }
      else
      {
        var from = start + length + (length == 0 && start == _lastEmpty ? 1 : 0);
        if (from <= editor.Document.TextLength)
          target = regex.Match(editor.Text, from);

        if (target?.Success != true)
          target = regex.Match(editor.Text);
      }

      if (target?.Success != true)
        throw new InvalidOperationException("No matches found.");

      _lastEmpty = target.Length == 0 ? target.Index : -1;

      var position = editor.Document.GetLocation(target.Index);
      editor.NavigateTo(position.Line, position.Column, target.Length);

      Message = $"Line {position.Line}, column {position.Column}";
    }
    catch (Exception ex)
    {
      Message = ex.Message;
    }
  }
}
