// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility;

/// <summary>Supplies the content shown in the IDE's Welcome Page.</summary>
public interface IWelcomePageProvider
{
  /// <summary>Creates the content for a new Welcome Page tab.</summary>
  IdeWelcomePage CreatePage();
}

/// <summary>The heading and introduction shown above the IDE's welcome actions.</summary>
public sealed record IdeWelcomePage(string Heading, string Introduction);
