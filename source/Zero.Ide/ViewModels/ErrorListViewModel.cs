// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Dock.Model.Mvvm.Controls;
using Zero.Ide.Extensibility.Build;

namespace Zero.Ide.ViewModels;

/// <summary>Maintains the complete build snapshot and its severity-filtered rows.</summary>
public sealed class ErrorListViewModel : Tool
{
  /// <summary>Asynchronous delegate that navigates to the location associated with a compiler diagnostic.</summary>
  private readonly Func<CompilerDiagnostic, Task> _navigate;

  private bool _errors = true;
  private bool _messages = true;
  private DiagnosticRow? _selected;
  private bool _warnings = true;

  /// <summary>Creates the dockable Error List.</summary>
  /// <param name="navigate">Opens a source location in the workspace.</param>
  internal ErrorListViewModel(Func<CompilerDiagnostic, Task> navigate)
  {
    _navigate = navigate;

    Id = "ErrorList";
    Title = "Error List";
  }

  /// <summary>Gets all diagnostics, including hidden severities.</summary>
  public IReadOnlyList<CompilerDiagnostic> Diagnostics { get; private set; } = [];

  /// <summary>Gets or sets whether errors are visible.</summary>
  public bool Errors
  {
    get => _errors;
    set { if (SetProperty(ref _errors, value)) Filter(); }
  }

  /// <summary>Gets or sets whether messages are visible.</summary>
  public bool Messages
  {
    get => _messages;
    set { if (SetProperty(ref _messages, value)) Filter(); }
  }

  /// <summary>Gets the rows visible under the current filters.</summary>
  public DiagnosticRow[] Rows { get; private set; } = [];

  /// <summary>Gets or sets the current row.</summary>
  public DiagnosticRow? Selected { get => _selected; set => SetProperty(ref _selected, value); }

  /// <summary>Gets or sets whether warnings are visible.</summary>
  public bool Warnings
  {
    get => _warnings;
    set { if (SetProperty(ref _warnings, value)) Filter(); }
  }

  /// <summary>Opens a row or cycles through rows with source locations.</summary>
  /// <param name="direction">Zero for the selection, one for next or minus one for previous.</param>
  internal Task NavigateAsync(int direction = 0)
  {
    if (direction != 0)
    {
      var index = Array.IndexOf(Rows, Selected);
      if (index < 0 && direction < 0)
        index = 0;

      for (var count = 0; count < Rows.Length; count++)
      {
        index = (index + direction + Rows.Length) % Rows.Length;
        if (Rows[index].Item is { FilePath: not null, Line: > 0 })
        {
          Selected = Rows[index];
          return _navigate(Selected.Item);
        }
      }

      return Task.CompletedTask;
    }

    return Selected is null ? Task.CompletedTask : _navigate(Selected.Item);
  }

  /// <summary>Replaces the previous compiler messages.</summary>
  /// <param name="diagnostics">All diagnostics for this build.</param>
  internal void Replace(IReadOnlyList<CompilerDiagnostic> diagnostics)
  {
    Diagnostics = diagnostics;
    Filter();
  }

  /// <summary>Refreshes the visible list when the snapshot or filters change.</summary>
  private void Filter()
  {
    Selected = null;
    var rows = new List<DiagnosticRow>();
    foreach (var item in Diagnostics)
    {
      var visible = item.Severity switch
      {
        DiagnosticSeverity.Error => Errors,
        DiagnosticSeverity.Warning => Warnings,
        _ => Messages,
      };

      if (visible)
        rows.Add(new DiagnosticRow(item));
    }

    Rows = rows.ToArray();
    OnPropertyChanged(nameof(Rows));
  }
}

/// <summary>Formats a diagnostic for the Error List without changing the original location.</summary>
/// <param name="Item">The message supplied by a compiler add-in.</param>
public sealed record DiagnosticRow(CompilerDiagnostic Item)
{
  /// <summary>Gets the short source name.</summary>
  public string? FileName => Path.GetFileName(Item.FilePath);

  /// <summary>Gets the line and optional column when available.</summary>
  public string Location => Item.Line <= 0
    ? string.Empty
    : (Item.Column > 0 ? $"{Item.Line}:{Item.Column}" : Item.Line.ToString());
}
