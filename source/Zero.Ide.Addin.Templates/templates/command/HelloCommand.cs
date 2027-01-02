using Zero.Ide.Extensibility;
using Zero.Ide.Extensibility.Commands;

namespace StarterAddin;

/// <summary>Contributes a Tools command that displays a greeting in a docked panel.</summary>
public sealed class HelloCommand : IIdeCommand
{
  /// <summary>Opens the greeting panel or reuses it if the command has already run.</summary>
  /// <param name="context">IDE services for the window that invoked the command.</param>
  public void Execute(IIdeExtensionContext context)
  {
    var panel = context.ShowTextPanel("StarterAddin.Panel", "StarterAddin");
    panel.Text = "Hello from StarterAddin!";
  }

  /// <summary>Ends the command lifetime. The IDE owns the panel and disposes it separately.</summary>
  public void Dispose() { }
}
