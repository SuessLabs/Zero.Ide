// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Collections.Generic;

namespace Zero.Ide.Extensibility.Editor;

/// <summary>Text to insert and the heading and paragraphs shown in completion and hover help.</summary>
/// <param name="Text">Text inserted when this suggestion is accepted.</param>
/// <param name="Title">Heading displayed in the completion or hover description.</param>
/// <param name="Details">Ordered paragraphs of additional help.</param>
public sealed record EditorCompletionItem(string Text, string Title, IReadOnlyList<string> Details);
