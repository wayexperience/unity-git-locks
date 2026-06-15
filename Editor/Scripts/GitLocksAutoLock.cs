// <copyright file="GitLocksAutoLock.cs" company="WAY Experience">MIT, see LICENSE. Based on unity-git-locks by Tom Duchene and Tactical Adventures.</copyright>

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

// Background auto-locking engine.
// The Unity editor hooks (OnWillSaveAssets, IsOpenForEdit) call RequestAutoLock on the main thread;
// the actual "git lfs lock" runs on a background Task so the editor never blocks on the network.
// Results are marshalled back to the main thread through a queue drained in EditorApplication.update.
[InitializeOnLoad]
public static class GitLocksAutoLock
{
    private static readonly object gate = new object();

    // Paths whose lock request is currently running, to avoid firing duplicates.
    private static readonly HashSet<string> inFlight = new HashSet<string>();

    // Actions produced by background tasks, run on the next editor update on the main thread.
    private static readonly Queue<Action> mainThreadQueue = new Queue<Action>();

    private static bool refreshRequested = false;
    private static DateTime lastAutoRefresh = DateTime.MinValue;

    static GitLocksAutoLock()
    {
        EditorApplication.update += DrainMainThreadQueue;
    }

    // Request an auto-lock for a single asset path. Safe to call often: it is cheap and de-duplicated.
    // Returns immediately; the lock happens in the background.
    public static void RequestAutoLock(string path)
    {
        if (!GitLocks.IsEnabled() || string.IsNullOrEmpty(path))
        {
            return;
        }

        path = path.Replace("\\", "/");

        if (!GitLocksConfig.IsPathLockable(path))
        {
            return;
        }

        // Need a username to attribute the lock to us, otherwise IsMine() checks are meaningless.
        if (string.IsNullOrEmpty(GitLocks.GetGitUsername()))
        {
            return;
        }

        // Already locked (by me or someone else) according to the cache: nothing to do here.
        // If it is locked by someone else, the save-warning path informs the user.
        if (GitLocks.GetObjectInLockedCache(path) != null)
        {
            return;
        }

        // Capture the working directory on the main thread (Unity APIs are not thread safe).
        string workingDir = GetRepoWorkingDir();

        List<string> toLock = new List<string> { path };
        if (GitLocksConfig.Current.lockMetaWithAsset && !path.EndsWith(".meta"))
        {
            string meta = path + ".meta";
            if (File.Exists(Path.Combine(workingDir, meta)))
            {
                toLock.Add(meta);
            }
        }

        foreach (string p in toLock)
        {
            StartLock(p, workingDir);
        }
    }

    public static void RequestAutoLock(IEnumerable<string> paths)
    {
        if (paths == null)
        {
            return;
        }

        foreach (string p in paths)
        {
            RequestAutoLock(p);
        }
    }

    // Queue an action produced by a background task to run on the next editor update (main thread).
    public static void RunOnMainThread(Action action)
    {
        if (action == null)
        {
            return;
        }

        lock (gate)
        {
            mainThreadQueue.Enqueue(action);
        }
    }

    // Ask the engine to refresh the lock cache soon (debounced).
    public static void RequestRefresh()
    {
        refreshRequested = true;
    }

    private static void StartLock(string path, string workingDir)
    {
        lock (gate)
        {
            if (inFlight.Contains(path))
            {
                return;
            }

            inFlight.Add(path);
        }

        GitLocks.DebugLog("Auto-lock requested: " + path);

        Task.Run(() =>
        {
            string stdout, stderr;
            int code = RunGit("lfs lock \"" + path + "\"", workingDir, out stdout, out stderr);

            lock (gate)
            {
                mainThreadQueue.Enqueue(() =>
                {
                    inFlight.Remove(path);

                    if (code != 0 && !string.IsNullOrEmpty(stderr))
                    {
                        // "already created lock" can happen on a stale cache; treat as benign.
                        if (stderr.IndexOf("already created lock", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            UnityEngine.Debug.LogWarning("GitLocks auto-lock failed for " + path + ":\n" + stderr.Trim());
                        }
                    }
                    else
                    {
                        GitLocks.DebugLog("Auto-locked: " + path);
                    }

                    refreshRequested = true;
                });
            }
        });
    }

    private static void DrainMainThreadQueue()
    {
        // Run queued continuations.
        while (true)
        {
            Action action = null;
            lock (gate)
            {
                if (mainThreadQueue.Count > 0)
                {
                    action = mainThreadQueue.Dequeue();
                }
            }

            if (action == null)
            {
                break;
            }

            action();
        }

        // Debounced refresh so a burst of locks triggers a single "git lfs locks".
        if (refreshRequested && DateTime.Now > lastAutoRefresh.AddSeconds(2) && !GitLocks.CurrentlyRefreshing
            && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
        {
            refreshRequested = false;
            lastAutoRefresh = DateTime.Now;
            GitLocks.RefreshLocks();
        }
    }

    // The repo working directory: the Unity project root (which we assume is the git repo root).
    public static string GetRepoWorkingDir()
    {
        return Directory.GetParent(Application.dataPath).FullName;
    }

    // Run a git command and capture its output. Pure System.Diagnostics, safe to call off the main thread.
    public static int RunGit(string arguments, string workingDir, out string stdout, out string stderr)
    {
        using (Process p = new Process())
        {
            p.StartInfo.FileName = "git";
            p.StartInfo.Arguments = arguments;
            p.StartInfo.WorkingDirectory = workingDir;
            p.StartInfo.CreateNoWindow = true;
            p.StartInfo.UseShellExecute = false;
            p.StartInfo.RedirectStandardOutput = true;
            p.StartInfo.RedirectStandardError = true;
            GitLocks.AugmentProcessPath(p.StartInfo);

            System.Text.StringBuilder outBuf = new System.Text.StringBuilder();
            System.Text.StringBuilder errBuf = new System.Text.StringBuilder();

            using (System.Threading.AutoResetEvent outDone = new System.Threading.AutoResetEvent(false))
            using (System.Threading.AutoResetEvent errDone = new System.Threading.AutoResetEvent(false))
            {
                p.OutputDataReceived += (s, e) =>
                {
                    if (e.Data == null)
                    {
                        outDone.Set();
                    }
                    else
                    {
                        outBuf.AppendLine(e.Data);
                    }
                };
                p.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data == null)
                    {
                        errDone.Set();
                    }
                    else
                    {
                        errBuf.AppendLine(e.Data);
                    }
                };

                try
                {
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();

                    int timeout = 60000;
                    if (p.WaitForExit(timeout) && outDone.WaitOne(timeout) && errDone.WaitOne(timeout))
                    {
                        stdout = outBuf.ToString();
                        stderr = errBuf.ToString();
                        return p.ExitCode;
                    }

                    stdout = outBuf.ToString();
                    stderr = "git command timed out: git " + arguments;
                    return -1;
                }
                catch (Exception e)
                {
                    stdout = string.Empty;
                    stderr = e.Message;
                    return -1;
                }
            }
        }
    }
}
