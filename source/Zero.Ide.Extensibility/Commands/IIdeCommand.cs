// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;

namespace Zero.Ide.Extensibility.Commands;

/// <summary>A Tools menu contribution whose lifetime ends when the IDE shuts down.</summary>
public interface IIdeCommand : IDisposable
{
  /// <summary>Executes the command on the IDE's UI thread.</summary>
  /// <param name="context">The host services available to this command.</param>
  void Execute(IIdeExtensionContext context);
}
