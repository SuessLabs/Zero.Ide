// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Zero.Ide.Extensibility.Editor;
using Zero.Ide.Extensibility.Options;

namespace Zero.Ide.Addins.Git;

/// <summary>Compares local files with their committed content in Git.</summary>
public sealed class GitEditorChangeBaseline : IEditorChangeBaselineProvider, IEditorChangeStageProvider, IOptionsPageProvider
{
  private const string TrackChanges = "TrackChanges";

  public IReadOnlyList<IdeOption> Fields { get; } =
  [
    new(TrackChanges, "Track Changes", IsCheckBox: true) { DefaultValue = "true" },
  ];

  public string Key => OptionsKey;

  public string OptionsKey => "git-change-tracking";

  public string ParentCategory => ToolsOptionsCategory.TextEditor;

  public string Title => "Change Tracking";

  public Task<EditorChangeStageActions?> GetStageActionsAsync(
    string filePath, string baseline, string savedText, EditorChangeRange range, CancellationToken cancellationToken) =>
    GitEditorStage.GetActionsAsync(filePath, baseline, savedText, range, cancellationToken);

  public bool IsTrackingEnabled(IReadOnlyDictionary<string, string> settings) =>
      !bool.TryParse(settings.GetValueOrDefault(TrackChanges), out var enabled) || enabled;

  public async Task<string?> ReadBaselineAsync(string filePath, CancellationToken cancellationToken)
  {
    var directory = Path.GetDirectoryName(filePath)!;
    var (exitCode, output, _) = await GitStatus.RunAsync(directory, ["rev-parse", "--show-toplevel"], cancellationToken)
      .ConfigureAwait(false);

    if (exitCode != 0)
      return null;

    var root = output.TrimEnd('\r', '\n');
    var relative = Path.GetRelativePath(root, filePath);

    if (Path.IsPathRooted(relative) || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
      return null;

    relative = relative.Replace(Path.DirectorySeparatorChar, '/');
    var committed = await GitStatus.RunAsync(root, ["show", "HEAD:" + relative], cancellationToken).ConfigureAwait(false);

    if (committed.ExitCode == 0)
      return committed.Output.Contains('\0') ? null : committed.Output;

    // Without a committed version, a staged addition or an unignored new file has an empty baseline.
    var status = await GitStatus.RunAsync(root, ["status", "--porcelain=v1", "-z", "--untracked-files=all", "--", relative],
      cancellationToken).ConfigureAwait(false);

    if (status.ExitCode != 0 || status.Output.Length < 2)
      return null;

    if (status.Output.StartsWith("?? ", StringComparison.Ordinal))
      return string.Empty;

    if (status.Output[0] is not ('A' or 'R'))
      return null;

    // A path-limited status can report a rename as an addition because it omits the old path.
    var changes = await GitStatus.ReadAsync(root, cancellationToken).ConfigureAwait(false);
    foreach (var change in changes.Files)
    {
      if (!change.Staged || change.Path != relative || change.OriginalPath is not { } original)
        continue;

      var prior = await GitStatus.RunAsync(root, ["show", "HEAD:" + original], cancellationToken).ConfigureAwait(false);
      return prior.ExitCode == 0 && !prior.Output.Contains('\0') ? prior.Output : null;
    }

    return string.Empty;
  }

  /// <inheritdoc />
  public IDisposable? WatchBaseline(string filePath, Action changed) =>
    GitRepositoryWatch.Subscribe(Path.GetDirectoryName(filePath)!, GitChangeKind.Head | GitChangeKind.Index, changed);
}
