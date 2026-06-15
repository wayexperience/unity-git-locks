// <copyright file="GitLocksAutoConfig.cs" company="WAY Experience">MIT, see LICENSE. Based on unity-git-locks by Tom Duchene and Tactical Adventures.</copyright>

using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

// When should a file be locked automatically.
public enum GitLocksTrigger
{
    Off = 0,    // Never auto-lock (manual only)
    OnSave = 1, // Lock when the asset is saved
    OnEdit = 2, // Lock as soon as Unity considers the asset open for edit
}

// How locks are enforced repo-side. Mirrors the git config the team uses.
public enum GitLocksMode
{
    Soft = 0, // lfs.setlockablereadonly false: files stay editable, only the push is blocked on others' locks
    Hard = 1, // 'lockable' attribute + setlockablereadonly true: lockable files are read-only until locked
}

// A single auto-lock rule: a set of extensions sharing the same trigger.
[System.Serializable]
public class GitLocksRule
{
    public string name = string.Empty;

    // Comma or space separated, with or without leading dot (e.g. ".prefab, .unity").
    public string extensions = string.Empty;

    public GitLocksTrigger trigger = GitLocksTrigger.OnSave;
}

// Project-level, committed configuration for the auto-lock behaviour.
// Stored in ProjectSettings/GitLocksConfig.json so the whole team shares the same lock policy.
// Per-user settings (username, refresh interval...) stay in EditorPrefs, see GitLocksPreferences.
[System.Serializable]
public class GitLocksAutoConfig
{
    public int version = 1;

    public GitLocksMode mode = GitLocksMode.Soft;

    // After a successful push, release my locks on files that are now in sync with the server.
    public bool autoUnlockOnPush = true;

    // Lock the .meta alongside its asset. Off by default: .meta is text and mergeable.
    public bool lockMetaWithAsset = false;

    public List<GitLocksRule> rules = new List<GitLocksRule>();

    public static GitLocksAutoConfig CreateDefault()
    {
        return new GitLocksAutoConfig
        {
            version = 1,
            mode = GitLocksMode.Soft,
            autoUnlockOnPush = true,
            lockMetaWithAsset = false,
            rules = new List<GitLocksRule>
            {
                new GitLocksRule
                {
                    name = "Scenes & serialized assets",
                    extensions = ".unity, .prefab, .asset, .controller, .anim, .mat, .playable, .spriteatlas, .mixer",
                    trigger = GitLocksTrigger.OnSave,
                },
                new GitLocksRule
                {
                    name = "Heavy binaries (art/audio)",
                    extensions = ".fbx, .obj, .blend, .psd, .png, .tga, .tif, .tiff, .exr, .wav, .mp3, .ogg, .aif, .aiff",
                    trigger = GitLocksTrigger.OnEdit,
                },
            },
        };
    }
}

[InitializeOnLoad]
public static class GitLocksConfig
{
    private static GitLocksAutoConfig config;

    static GitLocksConfig()
    {
        Reload();
    }

    public static GitLocksAutoConfig Current
    {
        get
        {
            if (config == null)
            {
                Reload();
            }

            return config;
        }
    }

    public static string GetConfigPath()
    {
        // Application.dataPath ends with "/Assets"; the project root holds the ProjectSettings folder.
        DirectoryInfo projectRoot = Directory.GetParent(Application.dataPath);
        return Path.Combine(projectRoot.FullName, "ProjectSettings", "GitLocksConfig.json");
    }

    public static void Reload()
    {
        try
        {
            string path = GetConfigPath();
            if (File.Exists(path))
            {
                config = JsonConvert.DeserializeObject<GitLocksAutoConfig>(File.ReadAllText(path));
            }
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("GitLocks: could not read the lock config (" + e.Message + "), using defaults.");
            config = null;
        }

        if (config == null)
        {
            config = GitLocksAutoConfig.CreateDefault();
        }

        if (config.rules == null)
        {
            config.rules = new List<GitLocksRule>();
        }
    }

    public static void Save()
    {
        string path = GetConfigPath();
        try
        {
            File.WriteAllText(path, JsonConvert.SerializeObject(config, Formatting.Indented));
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogError("GitLocks: could not write " + path + " (" + e.Message + ")");
        }
    }

    // Normalize a path's extension and return the configured trigger, or Off if no rule matches.
    public static GitLocksTrigger GetTriggerForPath(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return GitLocksTrigger.Off;
        }

        string ext = Path.GetExtension(path);

        // A .meta inherits the policy of its asset only when lockMetaWithAsset is on.
        if (ext == ".meta")
        {
            if (!Current.lockMetaWithAsset)
            {
                return GitLocksTrigger.Off;
            }

            ext = Path.GetExtension(path.Substring(0, path.Length - ".meta".Length));
        }

        if (string.IsNullOrEmpty(ext))
        {
            return GitLocksTrigger.Off;
        }

        ext = ext.ToLowerInvariant();

        foreach (GitLocksRule rule in Current.rules)
        {
            if (rule.trigger == GitLocksTrigger.Off || string.IsNullOrEmpty(rule.extensions))
            {
                continue;
            }

            if (RuleMatchesExtension(rule, ext))
            {
                return rule.trigger;
            }
        }

        return GitLocksTrigger.Off;
    }

    public static bool IsPathLockable(string path)
    {
        return GetTriggerForPath(path) != GitLocksTrigger.Off;
    }

    private static bool RuleMatchesExtension(GitLocksRule rule, string lowerExtWithDot)
    {
        // Split on comma, space and semicolon; tolerate entries with or without a leading dot.
        string[] tokens = rule.extensions.Split(new[] { ',', ' ', ';', '\t', '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries);
        foreach (string token in tokens)
        {
            string t = token.Trim().ToLowerInvariant();
            if (t.Length == 0)
            {
                continue;
            }

            if (t[0] != '.')
            {
                t = "." + t;
            }

            if (t == lowerExtWithDot)
            {
                return true;
            }
        }

        return false;
    }
}
