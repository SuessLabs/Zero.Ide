// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Zero.Ide.Models;

namespace Zero.Ide.Services.Workspace;

/// <summary>Contains a loaded manifest's tree and startup project.</summary>
/// <param name="Root">The root node displayed in Solution Explorer.</param>
/// <param name="StartupProject">The default project to build, if present.</param>
internal sealed record ProjectWorkspace(WorkspaceNode Root, ZeroProject? StartupProject);
