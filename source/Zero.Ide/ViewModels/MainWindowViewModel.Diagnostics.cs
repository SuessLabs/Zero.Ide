// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using Prism.Commands;
using Zero.Ide.Docking;
using Zero.Ide.Events;
using Zero.Ide.Extensibility.Build;
using Zero.Ide.Services.Build;
using static Zero.Ide.Services.Workspace.ProjectWorkspaceLoader;

namespace Zero.Ide.ViewModels;

/// <summary>Routes compiler output and diagnostics to Output, Error List and editor markers, and opens the source location of a selected diagnostic.</summary>
public partial class MainWindowViewModel
{
  private readonly IDisposable? _diagnosticsSubscription;
  private CancellationTokenSource? _buildCancellation;
  private Guid _diagnosticsId;

  /// <summary>Requests cancellation before the compiler output can be launched.</summary>
  public DelegateCommand CmdCancelBuild { get; }

  /// <summary>Shows the Error List.</summary>
  public DelegateCommand CmdErrorList { get; }

  /// <summary>Opens the next visible source location.</summary>
  public DelegateCommand CmdNextDiagnostic { get; }

  /// <summary>Opens the previous visible source location.</summary>
  public DelegateCommand CmdPreviousDiagnostic { get; }

  /// <summary>Gets the dockable diagnostic list.</summary>
  public ErrorListViewModel ErrorList { get; }

  /// <summary>Gets the dockable compiler transcript.</summary>
  internal AddinTextPanel Output { get; } = new() { Id = "BuildOutput", Title = "Output" };

  /// <summary>Appends the compiler exit code and elapsed build time to the final transcript.</summary>
  /// <param name="result">The completed compilation.</param>
  /// <param name="elapsed">Time from compiler start to completion.</param>
  private static string FormatOutput(CompilerResult result, TimeSpan elapsed) =>
    result.Output + Environment.NewLine + $"Compiler exit code: {result.ExitCode}   Elapsed: {elapsed.TotalSeconds:F2} s";

  /// <summary>Associates only this document's diagnostics with its editor.</summary>
  /// <param name="document">An open editor tab.</param>
  private void ApplyDiagnostics(EditorDocument document)
  {
    var editor = document.Editor;
    List<CompilerDiagnostic>? matches = null;
    if (editor.LocalFilePath is { } local)
      foreach (var item in ErrorList.Diagnostics)
        if (item.Line > 0 && item.FilePath is { } path && SameSource(local, path))
          (matches ??= []).Add(item);

    editor.Diagnostics = matches ?? [];
  }

  /// <summary>Stops the active compiler and disables repeat requests.</summary>
  private void CancelBuild()
  {
    _buildCancellation?.Cancel();
    CmdCancelBuild.RaiseCanExecuteChanged();
  }

  /// <summary>Provides a fallback error for older compiler add-ins that only return text.</summary>
  /// <param name="result">Compiler messages and exit code.</param>
  private void DisplayDiagnostics(CompilerResult result)
  {
    var items = result.Diagnostics;
    var hasError = false;
    foreach (var item in items)
      if (item.Severity == DiagnosticSeverity.Error)
      {
        hasError = true;
        break;
      }

    if (!result.Succeeded && !hasError)
      items = [.. items, new CompilerDiagnostic(
        Severity: DiagnosticSeverity.Error,
        Message: string.IsNullOrWhiteSpace(result.Output) ? $"Compiler exited with code {result.ExitCode}." : result.Output)];

    SetDiagnostics(items);
    if (!result.Succeeded)
      ShowErrors();
  }

  /// <summary>Accepts only the latest compiler result delivered by Lite.EventIPC.</summary>
  /// <param name="notification">The completed attempt, including add-in diagnostics.</param>
  private async Task OnBuildCompletedAsync(BuildCompletedEvent notification)
  {
    await Dispatcher.UIThread.InvokeAsync(() =>
    {
      if (!_disposed && notification.ExecutionId == _diagnosticsId && notification.Compilation is { } result)
        DisplayDiagnostics(result);
    });
  }

  /// <summary>Reuses an open tab or loads the reported source directly, including headers.</summary>
  /// <param name="item">Compiler-provided source location.</param>
  private async Task OpenDiagnosticAsync(CompilerDiagnostic item)
  {
    if (IsBusy || item.FilePath is not { Length: > 0 } path || item.Line <= 0)
      return;

    IsBusy = true;
    try
    {
      var document = FindSourceDocument(path);
      if (document is null && await _dialogs.GetLocalFileAsync(path) is { } file)
      {
        await OpenDocumentAsync(file);
        document = FindSourceDocument(path);
      }

      if (document is null || item.Line > document.Editor.Document.LineCount)
      {
        Status = $"Source location unavailable: {path} ({item.Line})";
        return;
      }

      DockFactory.Activate(document);
      document.Editor.NavigateTo(item.Line, item.Column);
    }
    catch (Exception ex)
    {
      Status = $"Cannot display source: {ex.Message}";
    }
    finally
    {
      IsBusy = false;
    }
  }

  /// <summary>Refreshes rows and editor markers for this build.</summary>
  /// <param name="items">Current diagnostics, empty when starting a new build.</param>
  private void SetDiagnostics(IReadOnlyList<CompilerDiagnostic> items)
  {
    ErrorList.Replace(items);
    foreach (var document in Documents)
      ApplyDiagnostics(document);
  }

  /// <summary>Displays the diagnostic list.</summary>
  private void ShowErrors() => DockFactory.ShowBottomTool(ErrorList);

  /// <summary>Displays the compiler transcript.</summary>
  private void ShowOutput() => DockFactory.ShowBottomTool(Output);
}
