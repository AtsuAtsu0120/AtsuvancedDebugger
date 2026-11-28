using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Atsuvanced.Debugger.Tests
{
    /// <summary>The debugger's input (<see cref="IDebugInput" />) with simulated devices.</summary>
    public class InputTests : InputTestFixture
    {
        private Gamepad _pad;
        private Keyboard _kb;
        private Mouse _mouse;
        private DebugService _service;

        public override void Setup()
        {
            base.Setup();
            _kb = InputSystem.AddDevice<Keyboard>();
            _pad = InputSystem.AddDevice<Gamepad>();
            _mouse = InputSystem.AddDevice<Mouse>();
        }

        public override void TearDown()
        {
            _service?.Dispose();
            _service = null;
            base.TearDown();
        }

        private DebugService Create(Action<DebuggerSettings> settings = null)
        {
            _service = TestDebugger.Create(settings: settings);
            return _service;
        }

        private static void Frame(DebugService s)
        {
            s.Tick(0.016f);
        }

        [Test]
        public void F1_TogglesThePanel()
        {
            var s = Create();
            PressAndRelease(_kb.f1Key);
            Frame(s);
            Assert.IsTrue(s.Panel.IsVisible);

            PressAndRelease(_kb.f1Key);
            Frame(s);
            Assert.IsFalse(s.Panel.IsVisible);
        }

        [Test]
        public void WasPerformed_LastsOneDebuggerFrame()
        {
            var s = Create();
            PressAndRelease(_kb.f1Key);
            Assert.IsFalse(s.Input.WasPerformed(DebugInputActions.Toggle), "Seen from the next debugger frame.");
            Frame(s);
            Assert.IsTrue(s.Input.WasPerformed(DebugInputActions.Toggle));
            Frame(s);
            Assert.IsFalse(s.Input.WasPerformed(DebugInputActions.Toggle));
        }

        [Test]
        public void SeveralInputUpdatesBeforeAFrame_AreNotLost()
        {
            var s = Create();
            PressAndRelease(_kb.f1Key);
            InputSystem.Update();
            InputSystem.Update();
            Frame(s);
            Assert.IsTrue(s.Panel.IsVisible);
        }

        [Test]
        public void CtrlF_OpensSearch_FAloneDoesNot()
        {
            var s = Create();
            PressAndRelease(_kb.fKey);
            Frame(s);
            Assert.IsFalse(s.Panel.IsVisible);

            Press(_kb.leftCtrlKey);
            PressAndRelease(_kb.fKey);
            Release(_kb.leftCtrlKey);
            Frame(s);
            Assert.IsTrue(s.Panel.IsVisible);
            Assert.AreEqual(DebugTabIds.Search, s.Navigator.CurrentTabId);
        }

        [Test]
        public void Shoulders_SwitchTabs_OnlyWhileThePanelIsOpen()
        {
            var s = Create();
            PressAndRelease(_pad.rightShoulder);
            Frame(s);
            Assert.IsFalse(s.Input.WasPerformed(DebugInputActions.NextTab));
            Assert.IsFalse(s.Input.Find(DebugInputActions.NextTab).enabled, "The game keeps the shoulders.");

            s.Panel.Show();
            var before = s.Navigator.CurrentTabId;
            PressAndRelease(_pad.rightShoulder);
            Frame(s);
            Assert.AreNotEqual(before, s.Navigator.CurrentTabId);

            PressAndRelease(_pad.leftShoulder);
            Frame(s);
            Assert.AreEqual(before, s.Navigator.CurrentTabId);
        }

        [Test]
        public void HoldingSelect_TogglesAfterOneSecond()
        {
            var s = Create();
            Press(_pad.selectButton);
            currentTime += 0.5;
            InputSystem.Update();
            Frame(s);
            Assert.IsFalse(s.Panel.IsVisible);

            currentTime += 0.6;
            InputSystem.Update();
            Frame(s);
            Assert.IsTrue(s.Panel.IsVisible);
            Release(_pad.selectButton);
        }

        [Test]
        public void Back_EscapeGamepadEastAndMouseBack()
        {
            var s = Create();
            s.Panel.Show();
            PressAndRelease(_kb.escapeKey);
            Frame(s);
            Assert.IsTrue(s.Input.WasPerformed(DebugInputActions.Back));

            PressAndRelease(_pad.buttonEast);
            Frame(s);
            Assert.IsTrue(s.Input.WasPerformed(DebugInputActions.Back));

            PressAndRelease(_mouse.backButton);
            Frame(s);
            Assert.IsTrue(s.Input.WasPerformed(DebugInputActions.Back));

            s.Panel.Hide();
            PressAndRelease(_kb.escapeKey);
            Frame(s);
            Assert.IsFalse(s.Input.WasPerformed(DebugInputActions.Back));
        }

        [Test]
        public void TypingKeys_AreIgnoredWhileATextFieldHasFocus()
        {
            var s = Create();
            var view = new TypingView();
            s.SetView(view);
            s.Input.AddAction("Letter", DebugInputScope.Always, "<Keyboard>/a");

            view.Typing = true;
            PressAndRelease(_kb.aKey);
            Frame(s);
            Assert.IsFalse(s.Input.WasPerformed("Letter"));

            Press(_kb.leftCtrlKey);
            PressAndRelease(_kb.aKey);
            Release(_kb.leftCtrlKey);
            Frame(s);
            Assert.IsTrue(s.Input.WasPerformed("Letter"), "With a modifier it is a shortcut.");

            PressAndRelease(_kb.f1Key);
            Frame(s);
            Assert.IsTrue(s.Panel.IsVisible, "Function keys are not typing keys.");

            view.Typing = false;
            PressAndRelease(_kb.aKey);
            Frame(s);
            Assert.IsTrue(s.Input.WasPerformed("Letter"));
        }

        [Test]
        public void TextEditingKeys()
        {
            Assert.IsTrue(DebugInput.IsTextEditingKey(Key.A));
            Assert.IsTrue(DebugInput.IsTextEditingKey(Key.Digit0));
            Assert.IsTrue(DebugInput.IsTextEditingKey(Key.Space));
            Assert.IsTrue(DebugInput.IsTextEditingKey(Key.Numpad5));
            Assert.IsTrue(DebugInput.IsTextEditingKey(Key.Backspace));
            Assert.IsFalse(DebugInput.IsTextEditingKey(Key.F1));
            Assert.IsFalse(DebugInput.IsTextEditingKey(Key.Escape));
            Assert.IsFalse(DebugInput.IsTextEditingKey(Key.PageUp));
            Assert.IsFalse(DebugInput.IsTextEditingKey(Key.Enter));
        }

        [Test]
        public void Perform_InjectsAnAction_InScopeOnly()
        {
            var s = Create();
            s.Input.Perform(DebugInputActions.Toggle);
            Frame(s);
            Assert.IsTrue(s.Panel.IsVisible);

            s.Panel.Hide();
            s.Input.Perform(DebugInputActions.NextTab);
            Frame(s);
            Assert.IsFalse(s.Input.WasPerformed(DebugInputActions.NextTab));
        }

        [Test]
        public void Disabled_IgnoresDevices_ButPerformWorks()
        {
            var s = Create(c => c.Input.Enabled = false);
            Assert.IsFalse(s.Input.IsEnabled);
            PressAndRelease(_kb.f1Key);
            Frame(s);
            Assert.IsFalse(s.Panel.IsVisible);

            s.Input.Perform(DebugInputActions.Toggle);
            Frame(s);
            Assert.IsTrue(s.Panel.IsVisible);
        }

        [Test]
        public void CustomActions_AddFindRemove()
        {
            var s = Create();
            var action = s.Input.AddAction("Reload", DebugInputScope.PanelOpen, "<Keyboard>/f5");
            Assert.AreSame(action, s.Input.Find("Reload"));
            CollectionAssert.Contains(s.Input.ActionIds, "Reload");
            Assert.Throws<ArgumentException>(() => s.Input.AddAction("Reload", DebugInputScope.Always));
            Assert.IsFalse(action.enabled);

            s.Panel.Show();
            Assert.IsTrue(action.enabled);
            PressAndRelease(_kb.f5Key);
            Frame(s);
            Assert.IsTrue(s.Input.WasPerformed("Reload"));

            Assert.IsTrue(s.Input.RemoveAction("Reload"));
            Assert.IsNull(s.Input.Find("Reload"));
            Assert.IsFalse(s.Input.WasPerformed("Reload"));
            Assert.IsFalse(s.Input.RemoveAction("Reload"));
        }

        [Test]
        public void InputSettings_HaveNoActionsUntilEnsureDefaults()
        {
            // Field initializers run while the settings asset loads, where composites fail in players.
            var input = new DebuggerInputSettings();
            Assert.IsNull(input.Toggle);
            Assert.IsNull(input.Search);

            Assert.IsTrue(input.EnsureDefaults());
            foreach (var id in new[]
                     {
                         DebugInputActions.Toggle, DebugInputActions.Search, DebugInputActions.PreviousTab,
                         DebugInputActions.NextTab, DebugInputActions.Back, DebugInputActions.Navigate,
                         DebugInputActions.Submit, DebugInputActions.PreviousSection, DebugInputActions.NextSection,
                         DebugInputActions.Scroll, DebugInputActions.Pin
                     })
            {
                Assert.AreEqual(id, input.Get(id)?.name, id);
            }

            Assert.AreEqual("<Keyboard>/f1", input.Toggle.bindings[0].path);
            Assert.IsTrue(input.Search.bindings[0].isComposite);
            Assert.IsFalse(input.EnsureDefaults(), "Nothing left to fill.");
        }

        [Test]
        public void EnsureDefaults_FillsUnnamedActions_AndKeepsClearedOnes()
        {
            var input = new DebuggerInputSettings
            {
                Toggle = new InputAction(), // what the serializer makes for a field it never saved
                Back = new InputAction(DebugInputActions.Back, InputActionType.Button) // bindings cleared by the user
            };

            input.EnsureDefaults();
            Assert.AreEqual(DebugInputActions.Toggle, input.Toggle.name);
            Assert.AreEqual(2, input.Toggle.bindings.Count);
            Assert.AreEqual(0, input.Back.bindings.Count);
        }

        [Test]
        public void Builder_FillsDefaults_BeforeConfigureSettings()
        {
            var builder = new DebuggerBuilder(new DebuggerSettings());
            Assert.IsNotNull(builder.Settings.Input.Toggle);
            Assert.AreEqual("<Keyboard>/f1", builder.Settings.Input.Toggle.bindings[0].path);
        }

        [Test]
        public void SettingsActions_AreCopied_AndRebindable()
        {
            var settings = new DebuggerSettings();
            settings.Input.Toggle = DebugInputActions.Button("Mine", "<Keyboard>/f2");
            var builder = DebuggerBuilder.CreateDefault();
            builder.ConfigureSettings(c => c.Input = settings.Input);
            _service = builder.Build(true, false, false, true, true);

            Assert.IsFalse(settings.Input.Toggle.enabled, "The settings' action is never enabled.");
            PressAndRelease(_kb.f1Key);
            Frame(_service);
            Assert.IsFalse(_service.Panel.IsVisible);
            PressAndRelease(_kb.f2Key);
            Frame(_service);
            Assert.IsTrue(_service.Panel.IsVisible);
        }

        [Test]
        public void GamepadNavigation_IsReadWhileThePanelIsOpen()
        {
            var s = Create();
            Press(_pad.dpad.down);
            Frame(s);
            Assert.AreEqual(Vector2.zero, s.Input.ReadValue<Vector2>(DebugInputActions.Navigate), "panel closed");
            Release(_pad.dpad.down);

            s.Panel.Show();
            Frame(s);
            Press(_pad.dpad.down);
            Frame(s);
            Assert.AreEqual(-1f, s.Input.ReadValue<Vector2>(DebugInputActions.Navigate).y, 0.01f);
            Release(_pad.dpad.down);

            PressAndRelease(_pad.buttonSouth);
            Frame(s);
            Assert.IsTrue(s.Input.WasPerformed(DebugInputActions.Submit));

            PressAndRelease(_pad.rightTrigger);
            Frame(s);
            Assert.IsTrue(s.Input.WasPerformed(DebugInputActions.NextSection));

            PressAndRelease(_pad.buttonNorth);
            Frame(s);
            Assert.IsTrue(s.Input.WasPerformed(DebugInputActions.Pin));

            Set(_pad.rightStick, new Vector2(0f, 1f));
            Frame(s);
            Assert.AreEqual(1f, s.Input.ReadValue<Vector2>(DebugInputActions.Scroll).y, 0.01f);
        }

        [Test]
        public void IsCapturing_FollowsThePanel()
        {
            var s = Create();
            Assert.IsFalse(s.Input.IsCapturing);
            s.Panel.Show();
            Assert.IsTrue(s.Input.IsCapturing);
            s.Panel.Hide();
            Assert.IsFalse(s.Input.IsCapturing);
        }

        [Test]
        public void Dispose_DisablesActions()
        {
            var s = Create();
            var toggle = s.Input.Find(DebugInputActions.Toggle);
            Assert.IsTrue(toggle.enabled);
            s.Dispose();
            _service = null;
            Assert.IsFalse(toggle.enabled);
        }

        private sealed class TypingView : IDebugPanelView
        {
            public bool Typing;

            public bool IsTextInputFocused => Typing;

            public void Show()
            {
            }

            public void Hide()
            {
            }

            public void Destroy()
            {
            }

            public bool IsScreenPointOverPanel(Vector2 screenPosition)
            {
                return false;
            }

            public void ShowEntryCode()
            {
            }

            public void HideEntryCode()
            {
            }

            public void CaptureScreenshot(Action<byte[]> onCaptured)
            {
                onCaptured?.Invoke(null);
            }

            public void Tick(float unscaledDeltaTime)
            {
            }
        }
    }
}
