using System.Collections.Generic;
using Zero.Ide.Extensibility.Options;

namespace StarterAddin;

/// <summary>Adds a greeting field to the IDE's Options dialog.</summary>
public sealed class ExampleOptions : IOptionsPageProvider
{
  /// <summary>Gets the stable identifier used to store the page's settings.</summary>
  public string Key => "StarterAddin";

  /// <summary>Gets the page title displayed in the Options dialog.</summary>
  public string Title => "StarterAddin";

  /// <summary>Gets the fields the IDE renders for this page.</summary>
  public IReadOnlyList<IdeOption> Fields { get; } = [new("Greeting", "Greeting")];
}
