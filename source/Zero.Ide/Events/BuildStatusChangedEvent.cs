// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Zero.Ide.Models;

namespace Zero.Ide.Events;

/// <summary>Signals compiler workflow status for the toolbar without running UI subscribers inside the build coordinator.</summary>
/// <param name="State">The current build status, including Building, Failed, Idle, or a program-launch failure.</param>
public sealed record BuildStatusChangedEvent(EditorBuildState State) : IdeEvent;
