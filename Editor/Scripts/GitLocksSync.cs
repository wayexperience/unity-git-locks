// <copyright file="GitLocksSync.cs" company="WAY Experience">MIT, see LICENSE. Based on unity-git-locks by Tom Duchene and Tactical Adventures.</copyright>

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

// The "sync" the artists use instead of the terminal: push the current branch and, on success,
// release my LFS locks on the files I have finished (fully committed and now pushed).
// Files I still have uncommitted changes on keep their lock, so work in progress stays protected.
// This mirrors the git-sync script/alias shipped in Setup~ for command-line users.
public static class GitLocksSync
{
    private static bool running = false;

    public static bool IsRunning
    {
        get { return running; }
    }

    public static void PushAndReleaseLocks()
    {
        if (running)
        {
            return;
        }

        if (!GitLocks.IsEnabled())
        {
            return;
        }

        running = true;

        // Gather everything that needs a Unity/main-thread API up front.
        string workingDir = GitLocksAutoLock.GetRepoWorkingDir();
        string branch = GitLocks.GetCurrentBranch();
        bool releaseLocks = GitLocksConfig.Current.autoUnlockOnPush;

        List<string> myLockPaths = new List<string>();
        List<GitLocksObject> myLocks = GitLocks.GetMyLocks();
        if (myLocks != null)
        {
            foreach (GitLocksObject lo in myLocks)
            {
                myLockPaths.Add(lo.path);
            }
        }

        Task.Run(() => DoSync(workingDir, branch, releaseLocks, myLockPaths));
    }

    private static void DoSync(string workingDir, string branch, bool releaseLocks, List<string> myLockPaths)
    {
        string stdout, stderr;
        int pushCode = GitLocksAutoLock.RunGit("push origin HEAD", workingDir, out stdout, out stderr);

        if (pushCode != 0)
        {
            string err = string.IsNullOrEmpty(stderr) ? stdout : stderr;
            GitLocksAutoLock.RunOnMainThread(() =>
            {
                running = false;
                EditorUtility.DisplayDialog("Sync failed", "The push did not succeed, no lock was released.\n\n" + err.Trim(), "OK");
            });
            return;
        }

        List<string> released = new List<string>();

        if (releaseLocks)
        {
            foreach (string path in myLockPaths)
            {
                // Only release locks on files that are fully committed (nothing pending in the working tree).
                // Since the push succeeded, a clean working tree means my version is on the server.
                string statusOut, statusErr;
                GitLocksAutoLock.RunGit("status --porcelain -- \"" + path + "\"", workingDir, out statusOut, out statusErr);

                if (string.IsNullOrWhiteSpace(statusOut))
                {
                    string unlockOut, unlockErr;
                    int unlockCode = GitLocksAutoLock.RunGit("lfs unlock \"" + path + "\"", workingDir, out unlockOut, out unlockErr);
                    if (unlockCode == 0)
                    {
                        released.Add(path);
                    }
                }
            }
        }

        GitLocksAutoLock.RunOnMainThread(() =>
        {
            running = false;
            GitLocksAutoLock.RequestRefresh();

            if (releaseLocks)
            {
                UnityEngine.Debug.Log("GitLocks sync: pushed and released " + released.Count + " lock(s).");
            }
            else
            {
                UnityEngine.Debug.Log("GitLocks sync: pushed (auto-unlock on push is disabled in the project config).");
            }
        });
    }
}
