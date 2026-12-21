// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Events;

/// <summary>Signals that the IDE closed its active workspace.</summary>
public sealed record WorkspaceClosedEvent : IdeEvent;
