// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Services.Dialogs;

/// <summary>Describes a new unsaved document or a file already written into a project.</summary>
/// <param name="Name">Filename shown in the editor.</param>
/// <param name="Content">Initial text for an unsaved document.</param>
/// <param name="Path">Absolute path if the file was added to a project.</param>
public sealed record NewFileResult(string Name, string Content, string? Path = null);
