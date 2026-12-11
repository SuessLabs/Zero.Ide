// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading.Tasks;
using Prism.Commands;
using Zero.Ide.Services;

namespace Zero.Ide.ViewModels.Options;

/// <summary>Holds the draft compiler path and handles browsing for an executable.</summary>
public sealed class CompilerOptionsViewModel : ViewModelBase
{
  private readonly IEditorDialogService _dialogs;
  private string _browseError = string.Empty;
  private string _compilerPath = string.Empty;
  private bool _isBrowsing;

  /// <summary>Creates the compiler page and its Browse command.</summary>
  /// <param name="dialogs">The service used to select the compiler executable.</param>
  public CompilerOptionsViewModel(IEditorDialogService dialogs)
  {
    _dialogs = dialogs;
    CmdBrowseCompiler = new AsyncDelegateCommand(BrowseCompilerAsync, () => !IsBrowsing)
      .ObservesProperty(() => IsBrowsing);
  }

  public string BrowseError
  {
    get => _browseError;
    private set => SetProperty(ref _browseError, value);
  }

  public AsyncDelegateCommand CmdBrowseCompiler { get; }

  public string CompilerPath
  {
    get => _compilerPath;
    set => SetProperty(ref _compilerPath, value);
  }

  public bool IsBrowsing
  {
    get => _isBrowsing;
    private set => SetProperty(ref _isBrowsing, value);
  }

  /// <summary>Updates the draft path after a successful file selection.</summary>
  private async Task BrowseCompilerAsync()
  {
    IsBrowsing = true;
    BrowseError = string.Empty;

    try
    {
      var path = await _dialogs.BrowseCompilerAsync();
      if (path is not null)
        CompilerPath = path;
    }
    catch (Exception ex)
    {
      BrowseError = ex.Message;
    }
    finally
    {
      IsBrowsing = false;
    }
  }
}
