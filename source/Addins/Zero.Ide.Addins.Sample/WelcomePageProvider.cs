// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Zero.Ide.Extensibility.Welcome;

namespace Zero.Ide.Addins.Sample;

/// <summary>Supplies the IDE with a custom Welcome Page.</summary>
/// <remarks>Example of overriding the 'Welcom Page' with our own.</remarks>
public sealed class WelcomePageProvider : IWelcomePageProvider
{
  /// <inheritdoc />
  public IdeWelcomePage CreatePage() => new(
    "Welcome Page overridden with the Sample Add-in",
    "Add some fancy details about your customization to the IDE.");
}
