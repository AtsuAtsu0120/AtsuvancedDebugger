using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Atsuvanced.Debugger.Editor
{
    /// <summary>
    ///     Project Settings &gt; Atsuvanced Debugger (FR-EDT-01): creates the settings asset (Create button; nothing creates it
    ///     automatically), registers it as a Preloaded Asset, edits it, and toggles <c>ATSU_DEBUGGER_DISABLED</c> for the
    ///     active build target.
    /// </summary>
    internal sealed class DebuggerSettingsProvider : SettingsProvider
    {
        public const string SettingsPath = "Project/Atsuvanced Debugger";
        private Label _assetPath;
        private Toggle _disabledToggle;
        private VisualElement _preloadWarning;
        private ScrollView _root;

        private SerializedObject _serialized;

        private DebuggerSettingsProvider() : base(SettingsPath, SettingsScope.Project, Keywords())
        {
        }

        [SettingsProvider]
        public static SettingsProvider Create()
        {
            return new DebuggerSettingsProvider();
        }

        [MenuItem("Tools/Atsuvanced Debugger/Project Settings", priority = 0)]
        private static void Open()
        {
            SettingsService.OpenProjectSettings(SettingsPath);
        }

        private static IEnumerable<string> Keywords()
        {
            return new[]
            {
                "Atsuvanced", "Debugger", "Entry Code", "PIN", "Console", "Profiler", "Bug Report", "Theme", "Language", "Shortcut", "Input", "Key Binding", "Gamepad"
            };
        }

        public override void OnActivate(string searchContext, VisualElement rootElement)
        {
            _root = new ScrollView(ScrollViewMode.Vertical)
                { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _root.style.paddingLeft = 10;
            _root.style.paddingRight = 10;
            _root.style.paddingTop = 4;
            _root.AddToClassList(InspectorElement.ussClassName); // aligned label column like the Inspector
            rootElement.Add(_root);
            Build();
            _root.schedule.Execute(Refresh).Every(1000);
        }

        /// <summary>Draws the screen for the current asset (or the Create button when there is none).</summary>
        private void Build()
        {
            _root.Clear();
            _serialized = null;
            _assetPath = null;
            _preloadWarning = null;

            var title = new Label("Atsuvanced Debugger");
            title.style.fontSize = 19;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginBottom = 6;
            _root.Add(title);

            _disabledToggle = new Toggle("Disable for current build target (ATSU_DEBUGGER_DISABLED)");
            _disabledToggle.tooltip =
                "Turns every API into a no-op and excludes the settings asset and theme from builds of this target.";
            _disabledToggle.RegisterValueChangedCallback(e => DefineSymbolMenu.SetDisabled(e.newValue));

            var asset = SettingsBootstrap.Find();
            if (asset == null)
            {
                BuildMissing();
                Refresh();
                return;
            }

            // Show the default bindings (the asset only has what the serializer made for actions it never saved).
            if (asset.Settings.Input.EnsureDefaults())
            {
                EditorUtility.SetDirty(asset);
            }

            _serialized = new SerializedObject(asset);

            _assetPath = new Label();
            _assetPath.style.color = new Color(0.6f, 0.6f, 0.6f);
            _assetPath.style.marginBottom = 4;
            _root.Add(_assetPath);

            _preloadWarning = new VisualElement();
            _preloadWarning.Add(new HelpBox(
                "The settings asset is not a Preloaded Asset (players load it from there). " +
                "Builds register it again automatically; register it now to keep Project Settings in sync.", HelpBoxMessageType.Warning));
            _preloadWarning.Add(new Button(() =>
            {
                SettingsBootstrap.SetPreloaded(asset, true);
                Refresh();
            }) { text = "Register as Preloaded Asset" });
            _preloadWarning.style.marginBottom = 6;
            _root.Add(_preloadWarning);

            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 8 } };
            buttons.Add(new Button(() =>
            {
                EditorGUIUtility.PingObject(asset);
                Selection.activeObject = asset;
            }) { text = "Select Asset" });
            buttons.Add(new Button(() => EditorUtility.RevealInFinder(BugReportFolder(asset)))
                { text = "Open Bug Report Folder" });
            buttons.Add(new Button(() =>
            {
                if (!EditorUtility.DisplayDialog("Atsuvanced Debugger",
                        "Delete the debugger's saved state (pins, open tabs, saved option values) " +
                        "from PlayerPrefs?", "Delete", "Cancel"))
                {
                    return;
                }

                DeleteSavedState();
            }) { text = "Clear Saved State" });
            _root.Add(buttons);

            _root.Add(_disabledToggle);

            var help = new HelpBox("Changes apply the next time the debugger initializes (enter Play Mode again). " +
                                   "Features (trigger, pins, docked console / profiler, pause) are configured in code " +
                                   "with DebuggerBuilder.Configure<T>, not here.",
                HelpBoxMessageType.Info);
            help.style.marginTop = 6;
            help.style.marginBottom = 6;
            _root.Add(help);

            // Settings first (expanded, without the "Settings" foldout), then the UI resources; no "Script" row.
            var settings = _serialized.FindProperty("_settings");
            var end = settings.GetEndProperty();
            var child = settings.Copy();
            for (var enter = true;
                 child.NextVisible(enter) && !SerializedProperty.EqualContents(child, end);
                 enter = false)
            {
                _root.Add(Field(child));
            }

            var it = _serialized.GetIterator();
            for (var enter = true; it.NextVisible(enter); enter = false)
            {
                if (it.name == "m_Script" || it.name == "_settings")
                {
                    continue;
                }

                _root.Add(Field(it));
            }

            Refresh();
        }

        private void BuildMissing()
        {
            var help = new HelpBox(
                "This project has no settings asset yet. Play Mode works with the default settings, but builds stop " +
                "until it exists. Create it to edit the settings here; it is saved at " + SettingsBootstrap.DefaultAssetPath +
                " and registered as a Preloaded Asset (no Resources folder).", HelpBoxMessageType.Warning);
            help.style.marginBottom = 6;
            _root.Add(help);

            var create = new Button(() =>
            {
                SettingsBootstrap.Create();
                Build();
            }) { text = "Create Settings Asset" };
            create.style.height = 28;
            create.style.alignSelf = Align.FlexStart;
            create.style.marginBottom = 8;
            _root.Add(create);

            _root.Add(_disabledToggle);
        }

        private PropertyField Field(SerializedProperty property)
        {
            var field = new PropertyField(property.Copy());
            field.Bind(_serialized);
            return field;
        }

        private void Refresh()
        {
            _disabledToggle?.SetValueWithoutNotify(DefineSymbolMenu.IsDisabled());

            // The asset was created or deleted elsewhere (Project window, another Project Settings window).
            var asset = SettingsBootstrap.Find();
            if ((asset == null) != (_serialized == null) ||
                (_serialized != null && _serialized.targetObject != asset))
            {
                Build();
                return;
            }

            if (_serialized == null)
            {
                return;
            }

            _assetPath.text = AssetDatabase.GetAssetPath(asset);
            _preloadWarning.style.display =
                SettingsBootstrap.IsPreloaded(asset) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private static string BugReportFolder(DebuggerSettingsAsset asset)
        {
            var folder = asset.Settings.BugReport.Folder;
            if (string.IsNullOrEmpty(folder))
            {
                folder = "AtsuvancedDebugger/BugReports";
            }

            var path = Path.IsPathRooted(folder) ? folder : Path.Combine(Application.persistentDataPath, folder);
            Directory.CreateDirectory(path);
            return path;
        }

        /// <summary>
        ///     Deletes the debugger's keys from the Editor's PlayerPrefs (the same as
        ///     <see cref="AtsuDebug.ClearSavedState" />).
        /// </summary>
        private static void DeleteSavedState()
        {
            var removed = new DebuggerState(new PlayerPrefsDebuggerStorage()).Clear();
            Debug.Log($"[AtsuvancedDebugger] Deleted {removed} saved keys.");
        }
    }
}