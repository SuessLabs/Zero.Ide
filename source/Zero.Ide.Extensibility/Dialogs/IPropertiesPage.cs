// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;

namespace Zero.Ide.Extensibility.Dialogs;

public interface IPropertiesPage
{
  void ApplyChanges();

  UserControl CreatePage();

  void Initialize();

  bool IsVisibile();

  bool ValidateChanges();
}
