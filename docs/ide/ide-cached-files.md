---
title: Zero IDE Cached Files
---

# Zero IDE Cached Files

The system stores cached and save information into your user's `LocalApplicationData` Special Folder.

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
