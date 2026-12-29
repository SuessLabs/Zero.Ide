// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;

namespace Zero.Ide.Extensibility.Dialogs;

public abstract class PropertiesPage : IPropertiesPage
{
  public abstract void ApplyChanges();

  public abstract UserControl CreatePage();

  public virtual void Initialize()
  {
  }

  public virtual bool IsVisibile() => true;

  public virtual bool ValidateChanges() => true;
}
