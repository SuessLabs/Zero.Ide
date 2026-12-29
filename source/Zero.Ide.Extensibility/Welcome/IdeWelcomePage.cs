// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Welcome;

/// <summary>The heading and introduction shown above the IDE's welcome actions.</summary>
/// <param name="Heading">Main title shown on the Welcome Page.</param>
/// <param name="Introduction">Explanatory text shown beneath the heading.</param>
public sealed record IdeWelcomePage(string Heading, string Introduction);
