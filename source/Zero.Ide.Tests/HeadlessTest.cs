// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(Zero.Ide.Tests.DebuggerDockRenderingTests.DockingTestApp))]

namespace Zero.Ide.Tests;

/// <summary>Runs UI callbacks through Avalonia's assembly-scoped session with an isolated application for each dispatch.</summary>
internal static class HeadlessTest
{
  /// <summary>Runs a synchronous UI test and propagates assertions to the test runner.</summary>
  /// <param name="action">The test assertions and UI operations to execute on the headless dispatcher.</param>
  /// <returns>A task that completes when the callback finishes.</returns>
  public static Task RunAsync(Action action) => RunAsync(() =>
  {
    action();
    return Task.CompletedTask;
  });

  /// <summary>Awaits an asynchronous UI test using the session shared by the test assembly.</summary>
  /// <param name="action">The asynchronous callback to execute on the headless dispatcher.</param>
  /// <returns>A task that propagates callback failures to the test runner.</returns>
  public static async Task RunAsync(Func<Task> action)
  {
    // Each dispatch gets its own application scope. The session's worker belongs to the assembly.
    var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(HeadlessTest).Assembly);
    await session.Dispatch<int>(async () =>
    {
      await action();
      return 0;
    }, CancellationToken.None).ConfigureAwait(false);
  }
}