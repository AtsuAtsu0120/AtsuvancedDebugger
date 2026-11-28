using UnityEngine;

namespace Atsuvanced.Debugger.UI
{
    /// <summary>
    ///     Shortcuts on top of <see cref="IDebugService.Input" />: toggle the panel, focus the search, previous / next tab and
    ///     section (bindings in <see cref="DebuggerInputSettings" />). Focus moves, submit, back and scrolling are part of the
    ///     panel itself.
    /// </summary>
    public sealed class InputShortcutsFeature : DebuggerFeature
    {
        protected override void OnInstall()
        {
        }

        protected override void OnUpdate(float unscaledDeltaTime)
        {
            var input = Debugger.Input;
            var panel = Debugger.Panel;
            if (input.WasPerformed(DebugInputActions.Toggle))
            {
                if (panel.IsVisible)
                {
                    panel.Hide();
                }
                else
                {
                    panel.Show();
                }
            }
            else if (input.WasPerformed(DebugInputActions.Search))
            {
                FocusSearch();
            }
            else if (panel.IsVisible && input.WasPerformed(DebugInputActions.PreviousTab))
            {
                Debugger.Pages.SelectAdjacentTab(-1);
            }
            else if (panel.IsVisible && input.WasPerformed(DebugInputActions.NextTab))
            {
                Debugger.Pages.SelectAdjacentTab(1);
            }
            else if (panel.IsVisible && input.WasPerformed(DebugInputActions.PreviousSection))
            {
                Debugger.Pages.SelectAdjacentSection(-1);
            }
            else if (panel.IsVisible && input.WasPerformed(DebugInputActions.NextSection))
            {
                Debugger.Pages.SelectAdjacentSection(1);
            }
        }

        /// <summary>Opens the Search tab (and the panel if needed) and focuses its search field.</summary>
        public void FocusSearch()
        {
            if (Debugger.Tabs.Find(DebugTabIds.Search) == null)
            {
                return;
            }

            Debugger.Panel.Show(DebugTabIds.Search);
            if (Debugger.Pages.ActivePage is OptionSearchPage search)
            {
                search.FocusSearch();
            }
        }
    }

    /// <summary>
    ///     Sets <c>Time.timeScale</c> to 0 while the panel is open when <see cref="IsEnabled" /> is on (off by default):
    ///     <c>b.Configure&lt;PauseTimeFeature&gt;(f =&gt; f.IsEnabled = true)</c>.
    /// </summary>
    public sealed class PauseTimeFeature : DebuggerFeature
    {
        /// <summary>Pause while the panel is open. Applies from the next time the panel opens.</summary>
        public bool IsEnabled { get; set; }

        private bool _paused;
        private float _savedTimeScale = 1f;

        protected override void OnInstall()
        {
            Debugger.Panel.VisibilityChanged += OnVisibilityChanged;
        }

        protected override void OnUninstall()
        {
            Debugger.Panel.VisibilityChanged -= OnVisibilityChanged;
            Resume();
        }

        private void OnVisibilityChanged(bool visible)
        {
            if (!visible)
            {
                Resume();
                return;
            }

            if (_paused || !IsEnabled)
            {
                return;
            }

            _savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            _paused = true;
        }

        private void Resume()
        {
            if (!_paused)
            {
                return;
            }

            _paused = false;
            Time.timeScale = _savedTimeScale;
        }
    }
}