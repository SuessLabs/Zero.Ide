// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Prism.Commands;
using Prism.Dialogs;
using Zero.Ide.Services.Dialogs;

namespace Zero.Ide.ViewModels.Editor;

/// <summary>Supplies text and response commands for editor prompts.</summary>
public class EditorDialogViewModel : ViewModelBase, IDialogAware
{
  private string _fileName = string.Empty;
  private bool _isDeleteConfirmation;
  private bool _isRename;
  private bool _isSaveConfirmation;
  private bool _isUpdateConfirmation;
  private string _message = string.Empty;
  private string _title = string.Empty;

  /// <summary>Creates commands that return the user's choice to Prism.</summary>
  public EditorDialogViewModel()
  {
    CmdSave = new DelegateCommand(() => RequestClose.Invoke(ButtonResult.Yes));
    CmdDiscard = new DelegateCommand(() => RequestClose.Invoke(ButtonResult.No));
    CmdCancel = new DelegateCommand(() => RequestClose.Invoke(ButtonResult.Cancel));
    CmdOk = new DelegateCommand(() => RequestClose.Invoke(new DialogParameters
    {
      { EditorDialogService.FileNameKey, FileName },
    }, ButtonResult.OK));
  }

  /// <summary>Gets whether the prompt requires a user decision.</summary>
  public string? AcceptLabel { get; private set; }

  /// <summary>Gets the command that cancels the prompt.</summary>
  public DelegateCommand CmdCancel { get; }

  /// <summary>Gets the command that returns a negative response.</summary>
  public DelegateCommand CmdDiscard { get; }

  /// <summary>Gets the command that accepts the entered value.</summary>
  public DelegateCommand CmdOk { get; }

  /// <summary>Gets the command that returns an affirmative response.</summary>
  public DelegateCommand CmdSave { get; }

  public string? DeclineLabel { get; private set; }

  /// <summary>Gets or sets the filename entered in the rename dialog, including its extension.</summary>
  public string FileName { get => _fileName; set => SetProperty(ref _fileName, value); }

  public bool IsConfirmation => IsFileAction || IsSaveConfirmation || IsUpdateConfirmation || IsDeleteConfirmation || IsRename;

  /// <summary>Gets whether the prompt asks to delete an item.</summary>
  public bool IsDeleteConfirmation
  {
    get => _isDeleteConfirmation;
    private set => SetProperty(ref _isDeleteConfirmation, value);
  }

  public bool IsFileAction => AcceptLabel != null;

  /// <summary>Gets whether the dialog is prompting for a replacement filename.</summary>
  public bool IsRename { get => _isRename; private set => SetProperty(ref _isRename, value); }

  /// <summary>Gets whether the prompt asks to save pending changes.</summary>
  public bool IsSaveConfirmation
  {
    get => _isSaveConfirmation;
    private set => SetProperty(ref _isSaveConfirmation, value);
  }

  /// <summary>Gets whether the prompt asks about an available update.</summary>
  public bool IsUpdateConfirmation
  {
    get => _isUpdateConfirmation;
    private set => SetProperty(ref _isUpdateConfirmation, value);
  }

  /// <summary>Gets the text displayed in the prompt.</summary>
  public string Message
  {
    get => _message;
    private set => SetProperty(ref _message, value);
  }

  // Prism initializes this listener when it opens the dialog.
  /// <summary>Gets the listener used to close the dialog with a result.</summary>
  public DialogCloseListener RequestClose { get; }

  /// <summary>Gets the dialog caption.</summary>
  public string Title
  {
    get => _title;
    private set => SetProperty(ref _title, value);
  }

  /// <summary>Checks whether Prism may close the dialog.</summary>
  /// <returns>True because the prompt can always be dismissed.</returns>
  public bool CanCloseDialog() => true;

  /// <summary>Completes the Prism dialog lifecycle without retaining resources.</summary>
  public void OnDialogClosed()
  {
  }

  /// <summary>Loads the prompt type, message and initial file name.</summary>
  /// <param name="parameters">The prompt type, text and initial value.</param>
  public void OnDialogOpened(IDialogParameters parameters)
  {
    Title = parameters.GetValue<string>(EditorDialogService.TitleKey);
    Message = parameters.GetValue<string>(EditorDialogService.MessageKey);
    IsDeleteConfirmation = parameters.GetValue<bool>(EditorDialogService.ConfirmDeleteKey);
    IsSaveConfirmation = parameters.GetValue<bool>(EditorDialogService.ConfirmSaveKey);
    IsUpdateConfirmation = parameters.GetValue<bool>(EditorDialogService.ConfirmUpdateKey);
    IsRename = parameters.GetValue<bool>(EditorDialogService.RenameKey);
    FileName = parameters.GetValue<string>(EditorDialogService.FileNameKey) ?? string.Empty;

    AcceptLabel = parameters.GetValue<string>(EditorDialogService.AcceptKey);
    DeclineLabel = parameters.GetValue<string>(EditorDialogService.DeclineKey);

    RaisePropertyChanged(nameof(AcceptLabel));
    RaisePropertyChanged(nameof(DeclineLabel));
    RaisePropertyChanged(nameof(IsFileAction));
    RaisePropertyChanged(nameof(IsConfirmation));
  }
}
