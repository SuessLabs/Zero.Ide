// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Zero.Ide.Extensibility;
using Zero.Ide.Extensibility.Options;

namespace Zero.Ide.Addins.Git;

/// <summary>Displays the active Solution Explorer repository on the right side of the IDE status bar.</summary>
public sealed class GitStatusBar : StackPanel, IIdeContextAware, IAddinOptionsConsumer
{
  private readonly TextBlock _branch = Label();
  private readonly TextBlock _commits = Label();
  private readonly TextBlock _files = Label();

  private readonly PathIcon _pencil = new()
  {
    Width = 12,
    Height = 12,
    Data = StreamGeometry.Parse("M1,11 L1,15 5,15 13,7 9,3 Z M10,2 L14,6 16,4 12,0 Z"),
  };

  private IIdeExtensionContext? _context;
  private string? _directory;
  private GitChangeKind _kinds;
  private bool _pending;
  private CancellationTokenSource? _request;
  private IDisposable? _selection;
  private IDisposable? _watch;

  /// <summary>Creates the compact Git mark, branch, file count, and upstream indicators.</summary>
  public GitStatusBar()
  {
    IsVisible = false;
    Orientation = Orientation.Horizontal;
    VerticalAlignment = VerticalAlignment.Center;
    Spacing = 5;
    _branch.MaxWidth = 180;
    _branch.TextTrimming = TextTrimming.CharacterEllipsis;

    Children.Add(new PathIcon
    {
      Width = 16,
      Height = 16,
      Foreground = new SolidColorBrush(Color.Parse("#F05032")),
      Data = StreamGeometry.Parse("F0 M12,0 L24,12 12,24 0,12 Z " +
        "M8,4 L11,7 A2,2 0 0 0 11,10 L11,16 A2,2 0 1 0 13,16 L13,10 16,13 " +
        "A2,2 0 1 0 17,11 L14,8 A2,2 0 0 0 12,6 L9,3 Z"),
    });

    Children.Add(_branch);
    Children.Add(_pencil);
    Children.Add(_files);
    Children.Add(_commits);
    ToolTip.SetTip(_files, "Changed files, including untracked files");
  }

  /// <inheritdoc />
  public string OptionsKey => GitOptions.Section;

  /// <inheritdoc />
  public void ApplyOptions(IReadOnlyDictionary<string, string> values)
  {
    _branch.IsVisible = Enabled(GitOptions.Branch);
    _pencil.IsVisible = _files.IsVisible = Enabled(GitOptions.Files);
    _commits.IsVisible = Enabled(GitOptions.Commits);

    UpdateAccessibleName();
    UpdateDirectory();

    bool Enabled(string key) => !bool.TryParse(values.GetValueOrDefault(key), out var enabled) || enabled;
  }

  /// <inheritdoc />
  public void Initialize(IIdeExtensionContext context) => _context = context;

  /// <inheritdoc />
  protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
  {
    base.OnAttachedToVisualTree(e);
    _selection = _context?.SubscribeToActiveProjectChanges(UpdateDirectory);
    UpdateDirectory();
  }

  /// <inheritdoc />
  protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
  {
    _selection?.Dispose();
    _selection = null;
    UpdateDirectory();
    base.OnDetachedFromVisualTree(e);
  }

  private static TextBlock Label() => new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };

  /// <summary>Coalesces notifications received during a read and discards results after a switch.</summary>
  private async Task RefreshAsync()
  {
    if (_directory is not { } directory)
      return;

    if (_request is not null)
    {
      _pending = true;
      return;
    }

    using var request = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    _request = request;
    try
    {
      var summary = await GitSummary.ReadAsync(directory, _files.IsVisible, _commits.IsVisible, request.Token);
      if (_request != request)
        return;

      IsVisible = summary is not null;
      if (summary is null)
        return;

      _branch.Text = summary.Branch;
      ToolTip.SetTip(_branch, summary.Branch);
      _files.Text = summary.Files.ToString();
      _commits.Text = summary.Behind is null ? "↓— / ↑—" : $"↓{summary.Behind} / ↑{summary.Ahead}";
      ToolTip.SetTip(_commits, summary.Behind is null ? "No upstream comparison available" : "Commits behind / ahead of upstream");
      UpdateAccessibleName();
    }
    catch (Exception ex)
    {
      if (_request == request)
      {
        IsVisible = false;
        Trace.TraceWarning($"Could not read Git status: {ex.Message}");
      }
    }
    finally
    {
      if (_request == request)
      {
        _request = null;
        if (_pending)
        {
          _pending = false;
          _ = RefreshAsync();
        }
      }
    }
  }

  private void UpdateAccessibleName()
  {
    var name = "Git";
    if (_branch.IsVisible)
      name += $" {_branch.Text}";

    if (_files.IsVisible)
      name += $", {_files.Text} changed files";

    if (_commits.IsVisible)
      name += $", {ToolTip.GetTip(_commits)} {_commits.Text}";

    AutomationProperties.SetName(this, name);
  }

  /// <summary>Releases the old repository before switching, hiding stale results immediately.</summary>
  private void UpdateDirectory()
  {
    var directory = _selection is not null && (_branch.IsVisible || _files.IsVisible || _commits.IsVisible)
      ? _context?.ActiveProjectDirectory : null;
    var kinds = GitChangeKind.Head;

    if (_files.IsVisible)
      kinds |= GitChangeKind.Index | GitChangeKind.WorkingTree;

    if (_commits.IsVisible)
      kinds |= GitChangeKind.Upstream;

    if (_directory == directory && _kinds == kinds)
      return;

    if (_directory != directory)
      IsVisible = false;

    _watch?.Dispose();
    _watch = null;
    _directory = directory;
    _kinds = kinds;
    _pending = false;
    _request?.Cancel();
    _request = null;

    if (directory is null)
      return;

    _watch = GitRepositoryWatch.Subscribe(directory, kinds, () => _ = RefreshAsync());
    _ = RefreshAsync();
  }
}
