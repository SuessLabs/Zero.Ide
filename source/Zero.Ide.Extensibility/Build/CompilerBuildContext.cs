// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Extensibility.Build;

/// <summary>Connects a single compiler invocation to live output and cancellation.</summary>
/// <param name="WriteLine">Thread-safe receiver for individual output lines.</param>
/// <param name="CancellationToken">Signals that the compiler should stop before publishing an artifact.</param>
public sealed record CompilerBuildContext(Action<string>? WriteLine = null, CancellationToken CancellationToken = default)
{
  /// <summary>Drains both redirected streams concurrently and waits for process termination even on cancellation.</summary>
  /// <param name="process">Started compiler process with both streams redirected, owned by the caller.</param>
  /// <returns>Separate transcripts for parsing compiler-specific messages.</returns>
  public async Task<(string Output, string Error)> CaptureAsync(Process process)
  {
    using var registration = CancellationToken.Register(() =>
    {
      try
      {
        if (!process.HasExited)
          process.Kill(entireProcessTree: true);
      }
      catch (InvalidOperationException)
      {
        // Process exited between the check and Kill.
      }
    });

    var output = DrainAsync(process.StandardOutput);
    var error = DrainAsync(process.StandardError);
    await Task.WhenAll(output, error, process.WaitForExitAsync()).ConfigureAwait(false);

    CancellationToken.ThrowIfCancellationRequested();
    return (await output, await error);
  }

  /// <summary>Forwards complete lines while retaining a transcript for the add-in.</summary>
  /// <param name="reader">A redirected compiler stream.</param>
  private async Task<string> DrainAsync(StreamReader reader)
  {
    var buffer = new StringBuilder();
    while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
    {
      WriteLine?.Invoke(line);
      buffer.AppendLine(line);
    }

    return buffer.ToString();
  }
}
