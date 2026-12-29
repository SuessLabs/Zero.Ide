// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Zero.Ide.Extensibility.Welcome;

namespace Zero.Ide.Addins.ZeroLanguage.Gui;

/// <summary>Supplies the Zero Assembly introduction to the IDE's Welcome Page.</summary>
/// <remarks>Example of overriding the 'Welcom Page' with our own.</remarks>
public sealed class ZasmWelcomePageProvider : IWelcomePageProvider
{
  /// <inheritdoc />
  public IdeWelcomePage CreatePage() => new(
    "Welcome to Zero Language IDE",
    "Use Ctrl+Space in a .zasm or .zh file for instruction and operand suggestions.");
}
