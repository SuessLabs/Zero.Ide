// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: EditorDockFactory.Workspace.cs

using System.Collections.Generic;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm.Controls;
using Zero.Ide.Services.Workspace;

namespace Zero.Ide.Docking;

/// <summary>Captures tab order and dock proportions and rebuilds a saved layout by matching editor paths and tool identifiers.</summary>
public sealed partial class EditorDockFactory
{
  /// <summary>Captures proportional splits, tab ordering and the selected tab of each dock.</summary>
  internal DockState CaptureLayout()
  {
    var root = _owner.Layout;
    var pinned = new Dictionary<string, int>();
    Remember(root.LeftPinnedDockables, Alignment.Left);
    Remember(root.RightPinnedDockables, Alignment.Right);
    Remember(root.TopPinnedDockables, Alignment.Top);
    Remember(root.BottomPinnedDockables, Alignment.Bottom);
    return Capture(_vertical) with { Pinned = pinned };

    void Remember(IEnumerable<IDockable>? items, Alignment edge)
    {
      if (items == null)
        return;

      foreach (var item in items)
        if (item.Id != null)
          pinned[item.Id] = (int)edge;
    }
  }

  /// <summary>Enumerates editors in visual order, including tabs moved to floating hosts.</summary>
  internal IEnumerable<EditorDocument> OrderedEditors()
  {
    var seen = new HashSet<EditorDocument>();
    foreach (var item in Descendants(_owner.Layout))
      if (item is EditorDocument editor && seen.Add(editor))
        yield return editor;

    foreach (var editor in _owner.Documents)
      if (seen.Add(editor))
        yield return editor;
  }

  /// <summary>Rebuilds the main docking tree using live documents and only tools available to the current shell.</summary>
  /// <param name="state">The saved workbench layout.</param>
  internal void RestoreLayout(DockState state)
  {
    if (state.Kind != "vertical" || state.Id != "Workbench")
      return;

    var root = _owner.Layout;
    var tools = new IDockable[] { _owner.Output, _owner.ErrorList, _owner.FindResults, _owner.Search, _owner.SolutionExplorer };
    foreach (var tool in tools)
      if (IsDockablePinned(tool, root))
        UnpinDockable(tool);

    var tabs = new Dictionary<string, IDockable>(ProjectWorkspaceLoader.PathComparer);
    var existing = new List<IDockable>();
    foreach (var item in Descendants(_vertical))
    {
      if (item is IDock or ISplitter)
        continue;

      existing.Add(item);
      if (Key(item) is { } key)
        tabs[key] = item;
    }

    foreach (var tool in tools)
      if (tool.Owner == null || tool.Owner == root)
        tabs[tool.Id!] = tool;

    var used = new HashSet<IDockable>();
    DocumentDock? documents = null;
    ProportionalDock? main = null;
    ToolDock? left = null;
    ToolDock? bottom = null;
    var vertical = Build(state) as ProportionalDock;
    if (vertical == null || main == null || documents == null)
      return;

    foreach (var item in existing)
    {
      if (used.Contains(item))
        continue;

      if (item is IDocument)
        documents.VisibleDockables!.Add(item);
      else if (item is AddinTextPanel && item != _owner.Output)
      {
        if (left == null)
        {
          left = new ToolDock { Id = "ExplorerDock", Alignment = Alignment.Left, Proportion = 0.23, VisibleDockables = CreateList<IDockable>() };
          main.VisibleDockables!.Insert(0, new ProportionalDockSplitter());
          main.VisibleDockables.Insert(0, left);
        }

        left.VisibleDockables!.Add(item);
        left.ActiveDockable ??= item;
      }
      else
      {
        item.Owner = null;
        item.OriginalOwner = null;
      }
    }

    foreach (var item in used)
    {
      root.HiddenDockables?.Remove(item);
      item.OriginalOwner = null;
    }

    _vertical = vertical;
    _main = main;
    _documents = documents;
    _leftDock = left;
    _bottomDock = bottom;
    _debuggerDock = CreateDebuggerDock();
    _owner.Debugger.OriginalOwner = null;
    root.DefaultDockable = root.ActiveDockable = vertical;
    root.VisibleDockables = CreateList<IDockable>(vertical);
    InitLayout(root);

    if (state.Pinned != null)
      foreach (var pair in state.Pinned)
      {
        if (!tabs.TryGetValue(pair.Key, out var tool) || tool is not ITool || !tool.CanPin)
          continue;

        if (tool.Owner is not IToolDock)
        {
          root.HiddenDockables?.Remove(tool);
          tool.OriginalOwner = null;
          var edge = (Alignment)pair.Value;
          var container = edge is Alignment.Left or Alignment.Right ? _main : _vertical;
          var pane = new ToolDock { Alignment = edge, Proportion = 0.25, VisibleDockables = CreateList<IDockable>() };
          AddDockable(container, new ProportionalDockSplitter());
          AddDockable(container, pane);
          AddDockable(pane, tool);
        }

        PinDockable(tool);
      }

    IDockable? Build(DockState node)
    {
      if (node.Kind == "tab")
        return node.Id != null && tabs.TryGetValue(node.Id, out var tab) && used.Add(tab) ? tab : null;

      var split = node.Kind is "horizontal" or "vertical";
      IDock? dock = node.Kind switch
      {
        "horizontal" or "vertical" => new ProportionalDock
        {
          Orientation = node.Kind == "horizontal" ? Orientation.Horizontal : Orientation.Vertical,
          IsCollapsable = node.Id is not ("Workspace" or "Workbench"),
        },
        "documents" => new DocumentDock { IsCollapsable = node.Id != "Documents", CanCreateDocument = false, CanCloseLastDockable = true },
        "tools" => new ToolDock { Alignment = (Alignment)node.Alignment },
        _ => null,
      };
      if (dock == null || node.Children == null)
        return null;

      dock.Id = node.Id ?? string.Empty;
      dock.Proportion = node.Size is > 0 and <= 1 ? node.Size.Value : double.NaN;
      dock.VisibleDockables = CreateList<IDockable>();
      foreach (var child in node.Children)
      {
        if (child == null || split == (child.Kind == "tab") || Build(child) is not { } item)
          continue;

        if (split && dock.VisibleDockables.Count > 0)
          dock.VisibleDockables.Add(new ProportionalDockSplitter());

        dock.VisibleDockables.Add(item);
        if (node.Active != null && node.Active == Key(item))
          dock.ActiveDockable = item;
      }

      if (dock.VisibleDockables.Count == 0 && node.Id != "Documents")
        return null;

      dock.ActiveDockable ??= FirstContent(dock.VisibleDockables);
      if (dock is DocumentDock editorDock && node.Id == "Documents")
        documents = editorDock;
      if (dock is ProportionalDock workspace && node.Id == "Workspace")
        main = workspace;
      if (dock is ToolDock toolDock && node.Id == "ExplorerDock")
        left = toolDock;
      if (dock is ToolDock outputDock && node.Id == "BuildDock")
        bottom = outputDock;

      return dock;
    }
  }

  /// <summary>Describes a dock without serializing its bindings, views or services.</summary>
  /// <param name="item">Root of the subtree to persist.</param>
  private static DockState Capture(IDockable item)
  {
    var children = new List<DockState>();
    if (item is IDock { VisibleDockables: { } visible })
      foreach (var child in visible)
        if (child is not ISplitter)
          children.Add(Capture(child));

    var kind = item switch
    {
      IProportionalDock split => split.Orientation == Orientation.Horizontal ? "horizontal" : "vertical",
      IDocumentDock => "documents",
      IToolDock => "tools",
      _ => "tab",
    };

    return new DockState(kind, Key(item), double.IsFinite(item.Proportion) ? item.Proportion : null,
      item is IToolDock tools ? (int)tools.Alignment : 0, Key((item as IDock)?.ActiveDockable), children);
  }

  /// <summary>Uses file names for persistent editor identity and stable IDs for tools.</summary>
  /// <param name="item">The live layout item.</param>
  private static string? Key(IDockable? item) =>
    item is EditorDocument editor ? editor.Editor.LocalFilePath : item?.Id;
}
