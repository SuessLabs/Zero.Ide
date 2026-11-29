// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace Zero.Ide.Tests;

/// <summary>Verifies asynchronous headless callbacks finish and assertion failures surface without deadlocking session shutdown.</summary>
[TestClass]
[DoNotParallelize]
public class HeadlessTestTests
{
  /// <summary>Verifies assertions after an asynchronous yield finish on the UI dispatcher before the test helper returns.</summary>
  [TestMethod]
  public async Task AwaitsEntireUiCallbackAsync()
  {
    var finished = false;
    await HeadlessTest.RunAsync(async () =>
    {
      await Task.Delay(10);
      Assert.IsTrue(Dispatcher.UIThread.CheckAccess());
      finished = true;
    }).WaitAsync(TimeSpan.FromSeconds(10));
    Assert.IsTrue(finished);
  }

  /// <summary>Verifies failed assertions propagate promptly and leave the next headless session usable.</summary>
  /// <param name="afterAwait">Whether to fail after an asynchronous yield rather than directly inside a synchronous callback.</param>
  [TestMethod]
  [DataRow(false)]
  [DataRow(true)]
  public async Task AssertionFailureDoesNotDeadlockCleanupAsync(bool afterAwait)
  {
    var pending = afterAwait
      ? HeadlessTest.RunAsync(async () => { await Task.Yield(); Assert.Fail("Expected regression-test failure."); })
      : HeadlessTest.RunAsync(() => Assert.Fail("Expected regression-test failure."));
    await Assert.ThrowsExactlyAsync<AssertFailedException>(() => pending).WaitAsync(TimeSpan.FromSeconds(10));
    await HeadlessTest.RunAsync(() => Assert.IsTrue(Dispatcher.UIThread.CheckAccess())).WaitAsync(TimeSpan.FromSeconds(10));
  }
}
