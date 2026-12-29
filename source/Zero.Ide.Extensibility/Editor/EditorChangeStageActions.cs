// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Extensibility.Editor;

/// <summary>Operations for the selected change, when available in the current index.</summary>
/// <param name="Stage">Asynchronous action that stages the change, or null when unavailable.</param>
/// <param name="Unstage">Asynchronous action that removes the change from the index, or null when unavailable.</param>
public sealed record EditorChangeStageActions(Func<CancellationToken, Task>? Stage, Func<CancellationToken, Task>? Unstage);
