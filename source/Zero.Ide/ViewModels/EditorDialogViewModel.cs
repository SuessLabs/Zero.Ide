// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Prism.Commands;
using Prism.Dialogs;
using Zero.Ide.Services;

namespace Zero.Ide.ViewModels;

public class EditorDialogViewModel : ViewModelBase, IDialogAware
{
  private string _fileName = string.Empty;
  private bool _isDeleteConfirmation;
  private bool _isRename;
  private bool _isSaveConfirmation;
  private bool _isUpdateConfirmation;
  private string _message = string.Empty;
  private string _title = string.Empty;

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

  public DelegateCommand CmdCancel { get; }

  public DelegateCommand CmdDiscard { get; }

  public DelegateCommand CmdOk { get; }

  public DelegateCommand CmdSave { get; }

  /// <summary>Gets or sets the filename entered in the rename dialog, including its extension.</summary>
  public string FileName { get => _fileName; set => SetProperty(ref _fileName, value); }

  public bool IsConfirmation => IsSaveConfirmation || IsUpdateConfirmation || IsDeleteConfirmation || IsRename;

  public bool IsDeleteConfirmation
  {
    get => _isDeleteConfirmation;
    private set => SetProperty(ref _isDeleteConfirmation, value);
  }

  /// <summary>Gets whether the dialog is prompting for a replacement filename.</summary>
  public bool IsRename { get => _isRename; private set => SetProperty(ref _isRename, value); }

  public bool IsSaveConfirmation
  {
    get => _isSaveConfirmation;
    private set => SetProperty(ref _isSaveConfirmation, value);
  }

  public bool IsUpdateConfirmation
  {
    get => _isUpdateConfirmation;
    private set => SetProperty(ref _isUpdateConfirmation, value);
  }

  public string Message
  {
    get => _message;
    private set => SetProperty(ref _message, value);
  }

  // Prism initializes this listener when it opens the dialog.
  public DialogCloseListener RequestClose { get; }

  public string Title
  {
    get => _title;
    private set => SetProperty(ref _title, value);
  }

  public bool CanCloseDialog() => true;

  public void OnDialogClosed()
  {
  }

  public void OnDialogOpened(IDialogParameters parameters)
  {
    Title = parameters.GetValue<string>(EditorDialogService.TitleKey);
    Message = parameters.GetValue<string>(EditorDialogService.MessageKey);
    IsDeleteConfirmation = parameters.GetValue<bool>(EditorDialogService.ConfirmDeleteKey);
    IsSaveConfirmation = parameters.GetValue<bool>(EditorDialogService.ConfirmSaveKey);
    IsUpdateConfirmation = parameters.GetValue<bool>(EditorDialogService.ConfirmUpdateKey);
    IsRename = parameters.GetValue<bool>(EditorDialogService.RenameKey);
    FileName = parameters.GetValue<string>(EditorDialogService.FileNameKey) ?? string.Empty;

    RaisePropertyChanged(nameof(IsConfirmation));
  }
}
