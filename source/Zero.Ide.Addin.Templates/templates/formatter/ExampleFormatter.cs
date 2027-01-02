using Zero.Ide.Extensibility.Formatting;

namespace StarterAddin;

/// <summary>Applies the SDK's whitespace formatting rules to example source files.</summary>
public sealed class ExampleFormatter : WhitespaceFormatter
{
  /// <summary>Checks whether this formatter handles the document extension.</summary>
  /// <param name="extension">File extension including the leading dot.</param>
  /// <returns>True for <c>.example</c>, ignoring case.</returns>
  public override bool Supports(string extension) =>
    string.Equals(extension, ".example", System.StringComparison.OrdinalIgnoreCase);
}
