// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Zero.Ide.Addins;
using Zero.Ide.Models;
using Zero.Ide.Services;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Views;

public partial class SolutionExplorerView : UserControl
{
  /// <summary>Shares the same icon across all visible rows of each file type.</summary>
  public static readonly FuncValueConverter<string?, IImage> FileIcon = CreateFileIconConverter();

  private TreeViewItem? _dropTarget;
  private WorkspaceNode? _lastClickedNode;
  private ulong _lastClickTimestamp;

  public SolutionExplorerView()
  {
    InitializeComponent();
    WorkspaceTree.AddHandler(PointerPressedEvent, OnTreePointerPressed, RoutingStrategies.Tunnel);
    DragDrop.AddDragOverHandler(WorkspaceTree, OnDragOver);
    DragDrop.AddDragLeaveHandler(WorkspaceTree, OnDragLeave);
    DragDrop.AddDropHandler(WorkspaceTree, OnDropAsync);
  }

  /// <summary>Maps Zero file extensions to the installer icons and supplies folder and document fallbacks.</summary>
  private static FuncValueConverter<string?, IImage> CreateFileIconConverter()
  {
    var bindings = Design.IsDesignMode ? new ProjectBindings([]) : AddinHost.Default.Workspaces.Bindings;
    var icons = new Dictionary<string, IImage>(StringComparer.OrdinalIgnoreCase)
    {
      [ProjectWorkspaceLoader.SolutionExtension] = LoadIcon("zero-solution"),
    };
    var projectIcon = LoadIcon("zero-project");
    foreach (var extension in bindings.ProjectExtensions)
      icons.Add(extension, projectIcon);

    foreach (var extension in bindings.SourceExtensions)
    {
      if (bindings.FileType(extension)?.Icon is not { } resource)
        continue;

      try
      {
        icons.Add(extension, LoadIcon(resource));
      }
      catch (Exception ex)
      {
        System.Diagnostics.Trace.TraceWarning($"Cannot load file icon for {extension}: {ex.Message}");
      }
    }

    var folder = new DrawingImage(new GeometryDrawing
    {
      Brush = Brushes.Goldenrod,
      Geometry = Geometry.Parse("M0,2 H6 L8,4 H16 V14 H0 Z"),
    });

    var document = new DrawingImage(new GeometryDrawing
    {
      Pen = new Pen(Brushes.SlateGray, 1.25),
      Geometry = Geometry.Parse("M2,1 H9 L14,6 V15 H2 Z M9,1 V6 H14 M5,9 H11 M5,12 H11"),
    });

    return new(extension => extension is null ? folder : icons.GetValueOrDefault(extension, document));
  }

  /// <summary>Checks filename bounds when a tree header presenter is reported as the pointer source instead of its text child.</summary>
  /// <param name="item">The file's tree container whose visible filename should be hit-tested.</param>
  /// <param name="e">The pointer event supplying coordinates relative to the filename label.</param>
  /// <returns>True when the pointer is inside the visible filename label.</returns>
  private static bool IsFileNameHit(TreeViewItem item, PointerEventArgs e)
  {
    foreach (var child in item.GetVisualDescendants())
      if (child is TextBlock { Name: "FileNameText", IsVisible: true } label)
        return new Rect(label.Bounds.Size).Contains(e.GetPosition(label));

    return false;
  }

  /// <summary>Loads a bundled file icon without relying on Windows shell associations.</summary>
  /// <param name="name">The icon resource filename without its extension.</param>
  private static Bitmap LoadIcon(string name)
  {
    using var stream = AssetLoader.Open(new Uri($"avares://Zero.Ide/Assets/FileIcons/{name}.ico"));
    return new Bitmap(stream);
  }

  /// <summary>Checks the row under the pointer without reading file contents or changing selection.</summary>
  /// <param name="e">Drag event containing the hit visual and available formats.</param>
  private TreeViewItem? GetDropTarget(DragEventArgs e)
  {
    if (DataContext is not SolutionExplorerViewModel model || !e.DataTransfer.Contains(DataFormat.File) ||
        (e.DragEffects & DragDropEffects.Copy) == 0)
      return null;

    for (var visual = e.Source as Visual; visual is not null && visual != WorkspaceTree; visual = visual.GetVisualParent())
      if (visual is TreeViewItem item)
        return item.DataContext is WorkspaceNode node && model.CanDropFiles(node) ? item : null;

    return null;
  }

  /// <summary>Clears feedback when a drag leaves the tree or is canceled.</summary>
  /// <param name="sender">Workspace tree.</param>
  /// <param name="e">Drag leave notification.</param>
  private void OnDragLeave(object? sender, DragEventArgs e) => SetDropTarget(null);

  /// <summary>Offers copy feedback only for eligible tree rows.</summary>
  /// <param name="sender">Workspace tree.</param>
  /// <param name="e">Current drag operation.</param>
  private void OnDragOver(object? sender, DragEventArgs e)
  {
    SetDropTarget(GetDropTarget(e));
    e.DragEffects = _dropTarget is null ? DragDropEffects.None : DragDropEffects.Copy;
    e.Handled = true;
  }

  /// <summary>Captures the entire local file batch before the native drag operation ends.</summary>
  /// <param name="sender">Workspace tree.</param>
  /// <param name="e">Drop location and transferred storage items.</param>
  private async void OnDropAsync(object? sender, DragEventArgs e)
  {
    SetDropTarget(null);
    var item = GetDropTarget(e);
    e.Handled = true;
    e.DragEffects = DragDropEffects.None;

    if (item?.DataContext is not WorkspaceNode target ||
        DataContext is not SolutionExplorerViewModel model ||
        e.DataTransfer.TryGetFiles() is not { } files)
      return;

    var paths = new List<string>();
    foreach (var file in files)
    {
      if (file is not IStorageFile || file.TryGetLocalPath() is not { } path)
        return;

      paths.Add(path);
    }

    if (paths.Count == 0)
      return;

    e.DragEffects = DragDropEffects.Copy;
    await model.DropFilesAsync(target, paths);
  }

  /// <summary>Opens a double-clicked file while leaving filename editing and folder expansion to their own controls.</summary>
  /// <param name="sender">The workspace tree receiving the double-tap gesture.</param>
  /// <param name="e">The double-tap event raised by the clicked item.</param>
  private void OnItemDoubleTapped(object? sender, TappedEventArgs e)
  {
    _lastClickedNode = null;

    if (DataContext is SolutionExplorerViewModel model &&
        WorkspaceTree.SelectedItem is WorkspaceNode { IsRenaming: false } node &&
        model.CmdOpenItem.CanExecute(node))
    {
      model.CmdOpenItem.Execute(node);
    }
  }

  /// <summary>Commits inline rename with Enter or cancels it with Escape without invoking tree shortcuts.</summary>
  /// <param name="sender">The filename editor receiving the key.</param>
  /// <param name="e">The key event to handle when confirming or canceling the rename.</param>
  private void OnRenameEditorKeyDown(object? sender, KeyEventArgs e)
  {
    if (sender is not TextBox { DataContext: WorkspaceNode node } ||
        DataContext is not SolutionExplorerViewModel model)
      return;

    if (e.Key == Key.Enter)
    {
      e.Handled = true;
      model.CmdCommitRename.Execute(node);
      WorkspaceTree.Focus();
    }
    else if (e.Key == Key.Escape)
    {
      e.Handled = true;
      model.CmdCancelRename.Execute(node);
      WorkspaceTree.Focus();
    }
  }

  /// <summary>Commits a pending filename edit when focus leaves the inline editor.</summary>
  /// <param name="sender">The inline editor that lost keyboard focus.</param>
  /// <param name="e">The routed focus-loss event.</param>
  private void OnRenameEditorLostFocus(object? sender, RoutedEventArgs e)
  {
    if (sender is TextBox { DataContext: WorkspaceNode { IsRenaming: true } node } &&
        DataContext is SolutionExplorerViewModel model)
      model.CmdCommitRename.Execute(node);
  }

  /// <summary>Focuses a newly visible filename editor and selects the basename while retaining its extension.</summary>
  /// <param name="sender">The inline filename editor whose visibility changed.</param>
  /// <param name="e">The changed Avalonia property and its new value.</param>
  private void OnRenameEditorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
  {
    if (e.Property != IsVisibleProperty ||
        sender is not TextBox editor ||
        !editor.IsVisible)
      return;

    Dispatcher.UIThread.Post(() =>
    {
      if (editor.DataContext is not WorkspaceNode { IsRenaming: true } ||
          !editor.IsEffectivelyVisible)
        return;

      editor.Focus();
      editor.SelectionStart = 0;

      var name = editor.Text ?? string.Empty;
      var extensionStart = name.LastIndexOf('.');

      editor.SelectionEnd = extensionStart > 0
        ? extensionStart
        : name.Length;
    }, DispatcherPriority.Input);
  }

  /// <summary>Selects right-clicked items and starts inline rename on a selected filename's slower second click.</summary>
  /// <param name="sender">The workspace tree receiving the pointer event.</param>
  /// <param name="e">The pointer event identifying the clicked visual and mouse button.</param>
  private void OnTreePointerPressed(object? sender, PointerPressedEventArgs e)
  {
    var point = e.GetCurrentPoint(WorkspaceTree);
    var visual = e.Source as Visual;
    var onFileName = false;
    while (visual is not null && visual != WorkspaceTree)
    {
      if (visual is TextBox)
        return; // Editing clicks belong to the text editor, including double-click word selection.

      if (visual is TextBlock { Name: "FileNameText" })
        onFileName = true;

      if (visual is TreeViewItem item)
      {
        if (point.Properties.IsRightButtonPressed)
        {
          _lastClickedNode = null;
          WorkspaceTree.SelectedItem = item.DataContext;
        }
        else if (point.Properties.IsLeftButtonPressed &&
                 item.DataContext is WorkspaceNode { IsDirectory: false, IsPlaceholder: false } node &&
                 (onFileName || IsFileNameHit(item, e)))
        {
          var doubleClickTime = TopLevel.GetTopLevel(this)?.PlatformSettings?.GetDoubleTapTime(PointerType.Mouse)
            ?? TimeSpan.FromMilliseconds(500);

          var slowSecondClick = ReferenceEquals(WorkspaceTree.SelectedItem, node) && ReferenceEquals(_lastClickedNode, node) &&
            e.ClickCount == 1 && e.Timestamp >= _lastClickTimestamp &&
            e.Timestamp - _lastClickTimestamp > doubleClickTime.TotalMilliseconds;

          _lastClickedNode = node;
          _lastClickTimestamp = e.Timestamp;

          if (slowSecondClick && DataContext is SolutionExplorerViewModel model && model.CmdRenameItem.CanExecute(node))
          {
            _lastClickedNode = null;
            Dispatcher.UIThread.Post(() =>
            {
              if (ReferenceEquals(WorkspaceTree.SelectedItem, node))
                model.CmdRenameItem.Execute(node);
            }, DispatcherPriority.Input);
          }
        }
        else
        {
          _lastClickedNode = null;
        }

        return;
      }

      visual = visual.GetVisualParent();
    }

    _lastClickedNode = null;
    if (point.Properties.IsRightButtonPressed)
      WorkspaceTree.SelectedItem = null;
  }

  /// <summary>Highlights only the active drop destination.</summary>
  /// <param name="target">Hovered row or null when leaving the tree.</param>
  private void SetDropTarget(TreeViewItem? target)
  {
    if (ReferenceEquals(target, _dropTarget))
      return;

    _dropTarget?.Classes.Remove("file-drop-target");
    _dropTarget = target;
    _dropTarget?.Classes.Add("file-drop-target");
  }
}
