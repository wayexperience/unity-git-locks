// <copyright file="GitLocksFileModificationWarning.cs" company="Tom Duchene and Tactical Adventures">All rights reserved.</copyright>

using UnityEditor;
using UnityEngine;

public class GitLocksFileModificationWarning : UnityEditor.AssetModificationProcessor
{
    private static string[] OnWillSaveAssets(string[] paths)
    {
        if (!GitLocks.IsEnabled())
        {
            return paths; // Early return if the whole tool is disabled
        }

        // Refresh the uncommited cache as it probably has changed
        GitLocks.SetUncommitedCacheDirty();

        foreach (string rawPath in paths)
        {
            // Lock paths from "git lfs locks" are always forward-slash; normalize so the cache lookup matches on Windows.
            string path = rawPath.Replace("\\", "/");
            GitLocksObject lo = GitLocks.GetObjectInLockedCache(path);

            // check if we should display a warning for these files
            if (GitLocks.GetDisplayLocksConflictWarning())
            {
                if (lo != null && !lo.IsMine() && !GitLocks.IsFileInConflictIgnoreList(path))
                {
                    EditorUtility.DisplayDialog("Warning", "The following file you just saved is currently locked by " + lo.owner.name + ", you will not be able to push it.\n" + lo.path, "OK");
                    GitLocks.AddFileToConflictWarningIgnoreList(path);
                }
            }

            // Auto-lock on save: any lockable file we save and don't already own is locked in the background.
            // Covers both OnSave and OnEdit policies (saving is always a real edit). Non-blocking.
            if (lo == null && GitLocksConfig.IsPathLockable(path))
            {
                GitLocksAutoLock.RequestAutoLock(path);
            }
        }

        return paths;
    }

    // Unity polls this very often to know whether an asset can be edited, so it must stay cheap
    // and never block. We use it for two things:
    //  - Hard mode enforcement: report files locked by others as read-only.
    //  - Lock-on-edit: lock a lockable file the moment it actually has pending changes.
    private static bool IsOpenForEdit(string assetPath, out string message)
    {
        message = string.Empty;

        if (!GitLocks.IsEnabled() || string.IsNullOrEmpty(assetPath))
        {
            return true;
        }

        string norm = assetPath.Replace("\\", "/");
        GitLocksObject lo = GitLocks.GetObjectInLockedCache(norm);

        if (lo != null && !lo.IsMine())
        {
            // Locked by someone else.
            if (GitLocksConfig.Current.mode == GitLocksMode.Hard)
            {
                message = "Locked by " + lo.owner.name + " (Git LFS)";
                return false; // Hard mode blocks the edit
            }

            return true; // Soft mode is advisory: stay editable, only the push is blocked
        }

        // Not locked by anyone else. Trigger lock-on-edit only on a genuine modification.
        if (lo == null && GitLocksConfig.GetTriggerForPath(norm) == GitLocksTrigger.OnEdit)
        {
            UnityEngine.Object obj = AssetDatabase.LoadMainAssetAtPath(norm);
            if (obj != null && EditorUtility.IsDirty(obj))
            {
                GitLocksAutoLock.RequestAutoLock(norm);
            }
        }

        return true;
    }
}
