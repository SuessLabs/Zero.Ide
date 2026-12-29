// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Reflection;
using Prism.Commands;
using Prism.Dialogs;

namespace Zero.Ide.ViewModels.Dialogs;

/// <summary>Supplies version and copyright information to the About dialog.</summary>
public class AboutDialogViewModel : ViewModelBase, IDialogAware
{
  /// <summary>Initializes the About dialog commands.</summary>
  public AboutDialogViewModel()
  {
    CmdClose = new DelegateCommand(() => RequestClose.Invoke(ButtonResult.OK));
  }

  /// <summary>Gets the command that closes the About dialog.</summary>
  public DelegateCommand CmdClose { get; }

  /// <summary>Gets the compiler version shown in the dialog.</summary>
  public string CompilerVersion { get; } = global::Zero.Zero.Version.Split('+')[0];

  /// <summary>Gets the product copyright notice.</summary>
  public string Copyright { get; } = typeof(App).Assembly
    .GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? string.Empty;

  /// <summary>Gets the running IDE version.</summary>
  public string IdeVersion { get; } = typeof(App).Assembly
    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
    ?? typeof(App).Assembly.GetName().Version?.ToString() ?? "Unknown";

  /// <summary>Gets the listener used to close the dialog with a result.</summary>
  public DialogCloseListener RequestClose { get; }

  /// <summary>Checks whether Prism may close the dialog.</summary>
  /// <returns>True because the About dialog can always close.</returns>
  public bool CanCloseDialog() => true;

  /// <summary>Completes the Prism dialog lifecycle without retaining resources.</summary>
  public void OnDialogClosed()
  {
  }

  /// <summary>Accepts the open notification with no additional dialog state.</summary>
  /// <param name="parameters">The parameters supplied by Prism when opening the dialog.</param>
  public void OnDialogOpened(IDialogParameters parameters)
  {
  }
}
