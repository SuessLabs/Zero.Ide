// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Extensibility;

/// <summary>Supplies the comparison text for editor change markers.</summary>
public interface IEditorChangeBaselineProvider
{
  /// <summary>Returns the baseline, or null when the provider does not track this local file.</summary>
  Task<string?> ReadBaselineAsync(string filePath, CancellationToken cancellationToken);
}
