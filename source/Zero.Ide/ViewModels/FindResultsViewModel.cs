// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;
using System.Threading.Tasks;
using Dock.Model.Mvvm.Controls;
using Prism.Commands;
using Zero.Ide.Services.Editor;

namespace Zero.Ide.ViewModels;

/// <summary>Hosts search matches and the explicit confirmation for a multi-file replacement.</summary>
public sealed class FindResultsViewModel : Tool
{
  private readonly MainWindowViewModel _shell;

  private bool _canApply;
  private SearchHit? _selected;
  private string _summary = "No search yet.";

  /// <summary>Creates the results tab.</summary>
  /// <param name="shell">Workbench responsible for opening and updating documents.</param>
  internal FindResultsViewModel(MainWindowViewModel shell)
  {
    _shell = shell;
    Id = "FindResults";
    Title = "Find Results";

    CmdApply = new DelegateCommand(async () =>
    {
      if (CanApply)
        await shell.ApplyReplacementsAsync(Rows);
    });

    CmdOpen = new DelegateCommand(async () =>
    {
      if (Selected != null)
        await OpenAsync(Selected);
    });
  }

  public bool CanApply { get => _canApply; internal set => SetProperty(ref _canApply, value); }

  public DelegateCommand CmdApply { get; }

  public DelegateCommand CmdOpen { get; }

  public IReadOnlyList<SearchHit> Rows { get; private set; } = [];

  public SearchHit? Selected { get => _selected; set => SetProperty(ref _selected, value); }

  public string Summary { get => _summary; internal set => SetProperty(ref _summary, value); }

  /// <summary>Opens the selected occurrence in the editor.</summary>
  /// <param name="hit">Specific row selected by keyboard or pointer.</param>
  internal Task OpenAsync(SearchHit hit)
  {
    Selected = hit;
    return _shell.OpenSearchHitAsync(hit);
  }

  /// <summary>Replaces the previous snapshot and its confirmation state.</summary>
  /// <param name="rows">Matches in file and offset order.</param>
  /// <param name="summary">Match count or completion message.</param>
  /// <param name="preview">Whether the user may apply these edits.</param>
  internal void Show(IReadOnlyList<SearchHit> rows, string summary, bool preview)
  {
    Selected = null;
    Rows = rows;
    OnPropertyChanged(nameof(Rows));
    Summary = summary;
    CanApply = preview && rows.Count > 0;
  }
}
