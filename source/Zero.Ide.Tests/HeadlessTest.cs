// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless;

namespace Zero.Ide.Tests;

/// <summary>Runs complete UI test callbacks and shuts down their headless session without blocking its own dispatcher thread.</summary>
internal static class HeadlessTest
{
  /// <summary>Runs a synchronous UI test with safe session cleanup even when an assertion fails.</summary>
  /// <param name="action">The test assertions and UI operations to execute on the headless dispatcher.</param>
  /// <returns>A task that completes after the test callback and session cleanup finish.</returns>
  public static Task RunAsync(Action action) => RunAsync(() =>
  {
    action();
    return Task.CompletedTask;
  });

  /// <summary>Awaits every asynchronous UI operation and disposes the session on a worker thread to avoid dispatcher self-deadlocks.</summary>
  /// <param name="action">The asynchronous test callback whose full completion or failure must be observed.</param>
  /// <returns>A task that propagates callback failures after the headless session has shut down.</returns>
  public static async Task RunAsync(Func<Task> action)
  {
    var session = HeadlessUnitTestSession.StartNew(typeof(DebuggerDockRenderingTests.DockingTestApp));
    try
    {
      // The library has no Func<Task> overload: explicitly use Func<Task<int>> to avoid returning an unawaited nested task.
      await session.Dispatch<int>(async () =>
      {
        await action();
        return 0;
      }, CancellationToken.None).ConfigureAwait(false);
    }
    finally
    {
      // Failed dispatches can resume their caller inline on the UI thread, where synchronous Dispose would wait for itself.
      await Task.Run(session.Dispose).ConfigureAwait(false);
    }
  }
}
