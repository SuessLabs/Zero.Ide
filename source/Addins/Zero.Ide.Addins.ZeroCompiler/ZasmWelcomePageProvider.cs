// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Zero.Ide.Extensibility;

namespace Zero.Ide.Addins.ZeroCompiler;

/// <summary>Supplies the Zero Assembly introduction to the IDE's Welcome Page.</summary>
public sealed class ZasmWelcomePageProvider : IWelcomePageProvider
{
  /// <inheritdoc />
  public IdeWelcomePage CreatePage() => new(
    "Welcome to Zero Assembly Language",
    "Use Ctrl+Space in a .zasm or .zh file for instruction and operand suggestions.");
}
