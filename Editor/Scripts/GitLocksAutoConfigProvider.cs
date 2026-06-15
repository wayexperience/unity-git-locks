// <copyright file="GitLocksAutoConfigProvider.cs" company="WAY Experience">MIT, see LICENSE. Based on unity-git-locks by Tom Duchene and Tactical Adventures.</copyright>

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Project Settings page (Edit > Project Settings > Git Locks) for the committed, team-wide lock policy.
// Unlike Preferences/Git Locks (per-user EditorPrefs), these settings live in ProjectSettings/GitLocksConfig.json
// and are shared through git so everyone locks the same file types the same way.
public class GitLocksAutoConfigProvider : SettingsProvider
{
    public GitLocksAutoConfigProvider(string path, SettingsScope scope = SettingsScope.Project)
        : base(path, scope)
    {
    }

    [SettingsProvider]
    public static SettingsProvider RegisterSettingsProvider()
    {
        GitLocksAutoConfigProvider provider = new GitLocksAutoConfigProvider("Project/Git Locks", SettingsScope.Project);
        provider.keywords = new string[]
        {
            "Git", "LFS", "lock", "auto-lock", "lockable", "checkout", "trigger", "soft", "hard",
        };
        return provider;
    }

    public override void OnGUI(string searchContext)
    {
        GitLocksAutoConfig config = GitLocksConfig.Current;

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "Shared, committed lock policy for the whole team (ProjectSettings/GitLocksConfig.json).\n" +
            "Per-user settings (your username, refresh interval) are under Preferences > Git Locks.",
            MessageType.Info);

        EditorGUILayout.Space();
        EditorGUI.BeginChangeCheck();

        // Mode
        EditorGUILayout.LabelField("Enforcement", EditorStyles.boldLabel);
        config.mode = (GitLocksMode)EditorGUILayout.EnumPopup(new GUIContent("Lock mode"), config.mode);
        if (config.mode == GitLocksMode.Soft)
        {
            EditorGUILayout.HelpBox("Soft: files stay editable; only the push is blocked on files locked by others. Recommended for Unity. Set 'git config lfs.setlockablereadonly false'.", MessageType.None);
        }
        else
        {
            EditorGUILayout.HelpBox("Hard: lockable files are read-only until locked (Perforce-style). Requires the 'lockable' attribute in .gitattributes and 'git config lfs.setlockablereadonly true'.", MessageType.None);
        }

        EditorGUILayout.Space();

        // Behaviour toggles
        EditorGUILayout.LabelField("Behaviour", EditorStyles.boldLabel);
        config.autoUnlockOnPush = EditorGUILayout.ToggleLeft(new GUIContent("Release my locks after a successful push (sync)"), config.autoUnlockOnPush);
        config.lockMetaWithAsset = EditorGUILayout.ToggleLeft(new GUIContent("Lock the .meta together with its asset"), config.lockMetaWithAsset);

        EditorGUILayout.Space();

        // Rules
        EditorGUILayout.LabelField("Auto-lock rules (by file type)", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Off = manual only · OnSave = lock when saved · OnEdit = lock on first change", EditorStyles.miniLabel);

        int removeIndex = -1;
        for (int i = 0; i < config.rules.Count; i++)
        {
            GitLocksRule rule = config.rules[i];

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.BeginHorizontal();
            rule.name = EditorGUILayout.TextField("Name", rule.name);
            if (GUILayout.Button("Remove", GUILayout.Width(70)))
            {
                removeIndex = i;
            }

            EditorGUILayout.EndHorizontal();

            rule.trigger = (GitLocksTrigger)EditorGUILayout.EnumPopup("Trigger", rule.trigger);
            EditorGUILayout.LabelField("Extensions (comma separated)");
            rule.extensions = EditorGUILayout.TextArea(rule.extensions, GUILayout.MinHeight(34));

            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(2);
        }

        if (removeIndex >= 0)
        {
            config.rules.RemoveAt(removeIndex);
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Add rule"))
        {
            config.rules.Add(new GitLocksRule { name = "New rule", extensions = string.Empty, trigger = GitLocksTrigger.OnSave });
        }

        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Reset to defaults", GUILayout.Width(140)))
        {
            if (EditorUtility.DisplayDialog("Reset Git Locks policy", "Replace the current rules with the defaults?", "Reset", "Cancel"))
            {
                GitLocksAutoConfig def = GitLocksAutoConfig.CreateDefault();
                config.mode = def.mode;
                config.autoUnlockOnPush = def.autoUnlockOnPush;
                config.lockMetaWithAsset = def.lockMetaWithAsset;
                config.rules = def.rules;
                GitLocksConfig.Save();
                GUIUtility.ExitGUI();
            }
        }

        EditorGUILayout.EndHorizontal();

        if (EditorGUI.EndChangeCheck())
        {
            GitLocksConfig.Save();
        }

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Tip: keep the auto-lock scope narrow. Locking too many file types causes constant lock contention.", MessageType.Warning);
    }
}
