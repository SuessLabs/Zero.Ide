using Avalonia.Controls;

namespace StarterAddin;

/// <summary>Displays the add-in name on the right side of the IDE status bar.</summary>
public sealed class StatusItem : TextBlock
{
  /// <summary>Initializes the status item with the add-in's display text.</summary>
  public StatusItem() => Text = "StarterAddin";
}
