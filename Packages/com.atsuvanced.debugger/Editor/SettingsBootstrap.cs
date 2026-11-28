using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.UIElements;

namespace Atsuvanced.Debugger.Editor
{
    /// <summary>
    ///     Finds, creates and registers the <see cref="DebuggerSettingsAsset" />. Nothing here runs on its own: the asset is
    ///     created only from Project Settings &gt; Atsuvanced Debugger (Create button), and builds are checked by
    ///     <see cref="SettingsBuildProcessor" />.
    /// </summary>
    internal static class SettingsBootstrap
    {
        public const string DefaultAssetPath = "Assets/AtsuvancedDebugger/AtsuDebuggerSettings.asset";

        /// <summary>The settings asset of the project, or null.</summary>
        public static DebuggerSettingsAsset Find()
        {
            var guid = AssetDatabase.FindAssets("t:" + nameof(DebuggerSettingsAsset)).FirstOrDefault();
            return guid == null
                ? null
                : AssetDatabase.LoadAssetAtPath<DebuggerSettingsAsset>(AssetDatabase.GUIDToAssetPath(guid));
        }

        /// <summary>Creates the asset at <see cref="DefaultAssetPath" /> with the package theme and preloads it.</summary>
        public static DebuggerSettingsAsset Create()
        {
            var existing = Find();
            if (existing != null)
            {
                SetPreloaded(existing, true);
                return existing;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(DefaultAssetPath)!);
            var asset = ScriptableObject.CreateInstance<DebuggerSettingsAsset>();
            asset.Theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(DebuggerSettingsAsset.PackageThemePath);
            asset.Settings.Input.EnsureDefaults();
            AssetDatabase.CreateAsset(asset, DefaultAssetPath);
            AssetDatabase.SaveAssets();
            SetPreloaded(asset, true);
            Debug.Log($"[AtsuvancedDebugger] Created the settings asset at {DefaultAssetPath} (registered as a Preloaded Asset).");
            return asset;
        }

        public static bool IsPreloaded(Object asset)
        {
            return asset != null && PlayerSettings.GetPreloadedAssets().Contains(asset);
        }

        public static void SetPreloaded(Object asset, bool preloaded)
        {
            var list = PlayerSettings.GetPreloadedAssets().Where(a => a != null).ToList();
            if (preloaded == list.Contains(asset))
            {
                return;
            }

            if (preloaded)
            {
                list.Add(asset);
            }
            else
            {
                list.Remove(asset);
            }

            PlayerSettings.SetPreloadedAssets(list.ToArray());
            AssetDatabase.SaveAssets();
        }
    }

    /// <summary>
    ///     Puts the settings asset into the state each build needs: registered as a Preloaded Asset for normal builds (stops
    ///     the build when there is no asset, since the panel would be unstyled), left out of builds with
    ///     <c>ATSU_DEBUGGER_DISABLED</c> (and put back afterwards). Because every build sets the state itself, a failed
    ///     disabled build that left the asset unregistered is fixed by the next normal build.
    /// </summary>
    internal sealed class SettingsBuildProcessor : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private const string DisabledSymbol = "ATSU_DEBUGGER_DISABLED";

        /// <summary>The asset taken out of the Preloaded Assets for a disabled build, to put back afterwards.</summary>
        private static DebuggerSettingsAsset s_removed;

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var asset = SettingsBootstrap.Find();
            if (IsDisabled(report))
            {
                if (SettingsBootstrap.IsPreloaded(asset))
                {
                    SettingsBootstrap.SetPreloaded(asset, false);
                    s_removed = asset;
                }

                return;
            }

            if (asset == null)
            {
                throw new BuildFailedException(
                    "[AtsuvancedDebugger] No settings asset. Create it in Project Settings > Atsuvanced Debugger, " +
                    $"or define {DisabledSymbol} to build without the debugger.");
            }

            if (!SettingsBootstrap.IsPreloaded(asset))
            {
                SettingsBootstrap.SetPreloaded(asset, true);
                Debug.Log($"[AtsuvancedDebugger] Registered the settings asset ({AssetDatabase.GetAssetPath(asset)}) " +
                          "as a Preloaded Asset for this build.");
            }
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            // Not called when the build fails: the asset then stays unregistered until the next normal build registers it.
            if (s_removed != null)
            {
                SettingsBootstrap.SetPreloaded(s_removed, true);
                s_removed = null;
            }
        }

        private static bool IsDisabled(BuildReport report)
        {
            var target = NamedBuildTarget.FromBuildTargetGroup(report.summary.platformGroup);
            PlayerSettings.GetScriptingDefineSymbols(target, out var defines);
            return defines.Contains(DisabledSymbol);
        }
    }
}
