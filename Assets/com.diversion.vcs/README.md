# Diversion Connect for Unity

A Unity Editor connector for [Diversion](https://www.diversion.dev), a modern cloud-native version control system designed for game development.

## Why Diversion?

Traditional version control systems like Git weren't designed for game development. 
Large binary files, complex merge conflicts, and manual sync operations slow down creative teams. 

Diversion solves these problems:

| Feature | Git/Perforce | Diversion |
|---------|--------------|-----------|
| Large file handling | Requires LFS/manual setup | Built-in, automatic |
| Sync operations | Manual push/pull/submit | Automatic background sync |
| Merge conflicts | After the fact | Prevented in real-time |
| Setup complexity | High | Zero configuration |
| Binary file diffs | Limited or not supported | Native support |

## Features

- **Automatic Synchronization**: Changes sync automatically - no manual push/pull required
- **Large File Support**: Handle massive repositories with assets efficiently
- **Real-time Collaboration**: See changes from teammates instantly
- **Conflict Prevention**: Get notified before conflicts happen
- **Native Unity Integration**: Works seamlessly within the Unity Editor

### Connector Capabilities

- View modified, added, and deleted files
- Stage and commit changes with messages
- Reset files to last committed state
- Monitor sync status in real-time
- Receive warnings when files are modified by other collaborators
- Configure settings via Project Settings

## Requirements

- **Unity 6** (6000.0) or later
- **Diversion Account** ([Sign up free](https://www.diversion.dev))
- **Operating System**: Windows, macOS, or Linux

### Why Unity 6?

This connector requires Unity 6 or later due to its use of modern Unity APIs:
- **VersionControlObject API**: The native version control integration system introduced in Unity 6
- **UIElements improvements**: Enhanced Editor UI framework features for a better user experience
- **Async/await patterns**: Modern C# async support in the Editor environment

These APIs are not available or fully functional in earlier Unity versions.

## Quick Start

### 1. Connect Your Project

- **New project**: In Diversion, click "New Repository" and select your Unity project folder
- **Existing project**: The connector automatically detects Diversion workspaces

### 2. Open the Diversion Connect Window

Go to **Window > Diversion Connect**

### 3. Start Working!

Make changes -> Select files -> Write message -> Click Commit

Your changes sync automatically to the cloud.

### File Status Icons

| Status | Description |
|--------|-------------|
| Added | New file to be tracked |
| Modified | Existing file with changes |
| Deleted | File has been removed |

### Committing Changes

1. **Select files** using checkboxes (or "Select All")
2. **Enter a commit message** describing your changes
3. **Click Commit** - changes sync automatically

### Resetting Changes

- **Reset Selected**: Discard changes for selected files
- **Reset All**: Discard all uncommitted changes

> Warning: Reset cannot be undone - use with caution!

## Settings

Access via **Edit > Project Settings > Version Control > Diversion** or the settings button.

| Setting | Description |
|---------|-------------|
| Auto-Refresh State | Automatically refresh connection and workspace state |
| Auto-Reload Scenes | Automatically reload open scenes when external changes are synced |
| Show Conflict Warnings | Show warnings when opening or saving files that may conflict with other users' changes |
| Mergeable File Types | Edit the list of file types that merge cleanly. Editing one of these shows no soft lock dialog, while its "Soft Locked" markers stay. Saved per project and shared with your team |

### Third-Party Components

This package uses Newtonsoft.Json (Json.NET) (MIT).

[Privacy Policy](https://www.diversion.dev/privacy-policy)

---

Made by [Diversion](https://www.diversion.dev)
