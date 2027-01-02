---
title: Zero IDE Cached Files
---

# Zero IDE Cached Files

Zero IDE stores session layouts beside the open solution or standalone project. Private recovery data stays in the user's `LocalApplicationData` folder.

## Workspace sessions and recovery

Opening either `Projects/App.zero` or `Projects/App.zproj` directly saves the session in `Projects/.zide/layout.json`. Each filename has its own entry in the two-space-indented JSON. Projects loaded through a solution share that solution's session.

Treat `.zide/` as a disposable cache. Close the IDE and delete the folder to reset all layouts in that directory. Zero IDE recreates it on the next checkpoint. The hidden folder is excluded from Solution Explorer and workspace searches. Add `.zide/` to your project's `.gitignore` to keep personal settings and absolute paths out of source control.

Plain folder sessions and crash recovery journals stay beside the user's settings in `Workspaces`. On Windows this is `%LOCALAPPDATA%\ZeroIDE\Workspaces\`. Zero IDE migrates older project and solution sessions from this location and removes the old snapshot after writing the local cache.

* Opening a solution, standalone project or folder restores its file-backed editor tabs, active editor, caret and scroll positions, expanded Solution Explorer branches and selected build configuration. Missing files and configurations are skipped.
* The main dock layout remembers splits, proportions, tool tabs and pinned edges. Floating window coordinates and transient views such as diffs are outside the saved layout. Add-in panels must already be available to be placed.
* The IDE verifies the full workspace path before restoring a session. Moving the workspace starts a new session.
* While the IDE is idle it checks for changes every three seconds. A separate per-instance `recovery-*.json` journal holds the **plain text of unsaved editors**, including untitled tabs. Keep this directory private. A crash can lose edits since the last completed checkpoint.
* After an unexpected shutdown, **Recover** restores drafts as unsaved tabs. If the original changed or disappeared, the draft opens separately so you can compare it and use **Save As**. **Discard** removes that journal. **Cancel** leaves it for the next startup.
* A clean close retires the recovery journal after the save prompts complete. Closing a solution normally keeps its session for the next open.

### External file changes

Zero IDE checks open files periodically and verifies their contents when the main window regains focus. Checks pause during debugging and active IDE operations. A clean tab reloads automatically. For unsaved edits, **Reload** discards the local edits and **Keep edits** preserves them. Use **Save As** to write a separate copy. Saving to the original path still checks its disk version. A removed file stays open as an unsaved buffer.

## Add-In Data

Root Folder: `%LOCALAPPDATA%\ZeroIDE\Addins\Registry\`

## vNext

Root Folder: `%LOCALAPPDATA%\ZeroIDE\<VERSION>`

```txt
1.0\
-- Cache\
  -- Addins\
  -- AutoSave\
-- Config\
  -- RecentlyUsed.json
  -- RecentlyUsedTemplates.json
-- Logs\
```

### RecentlyUsed.json

* Filename
* URI (full path in url format)
* Timestamp
