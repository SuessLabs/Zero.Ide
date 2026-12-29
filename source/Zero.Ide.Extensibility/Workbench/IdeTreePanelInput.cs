// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;

namespace Zero.Ide.Extensibility.Workbench;

/// <summary>Describes a text input with a submit button for a tree panel.</summary>
/// <param name="Prompt">The placeholder and accessible name of the input field.</param>
/// <param name="ButtonLabel">The text displayed on the submit button.</param>
/// <param name="Submit">The callback receiving the entered text.</param>
/// <param name="CanSubmit">Whether the add-in currently allows submission.</param>
public sealed record IdeTreePanelInput(string Prompt, string ButtonLabel, Action<string> Submit, bool CanSubmit = false);
