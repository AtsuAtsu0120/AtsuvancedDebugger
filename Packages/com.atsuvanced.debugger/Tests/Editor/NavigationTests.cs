using Atsuvanced.Debugger.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Direction = UnityEngine.UIElements.NavigationMoveEvent.Direction;

namespace Atsuvanced.Debugger.Tests
{
    /// <summary>UI-independent parts of keyboard / gamepad navigation.</summary>
    public class NavigationTests
    {
        // ---- NavigationRepeater ---------------------------------------------------------------

        [Test]
        public void Repeater_StepsOnPush_ThenRepeatsAfterTheDelay()
        {
            var r = new NavigationRepeater { Delay = 0.4f, Interval = 0.1f };
            var down = new Vector2(0f, -1f);
            Assert.AreEqual(Direction.Down, r.Update(down, 0.016f));
            Assert.AreEqual(Direction.None, r.Update(down, 0.2f));
            Assert.AreEqual(Direction.None, r.Update(down, 0.15f));
            Assert.AreEqual(Direction.Down, r.Update(down, 0.06f), "0.41 s held");
            Assert.AreEqual(Direction.None, r.Update(down, 0.05f));
            Assert.AreEqual(Direction.Down, r.Update(down, 0.06f), "then every 0.1 s");
        }

        [Test]
        public void Repeater_ReleaseAndChangeOfDirection_StepImmediately()
        {
            var r = new NavigationRepeater();
            Assert.AreEqual(Direction.Right, r.Update(Vector2.right, 0.016f));
            Assert.AreEqual(Direction.None, r.Update(Vector2.zero, 0.016f));
            Assert.AreEqual(Direction.Right, r.Update(Vector2.right, 0.016f), "pushed again");
            Assert.AreEqual(Direction.Up, r.Update(Vector2.up, 0.016f), "other direction");
        }

        [Test]
        public void Repeater_UsesHysteresis_AndTheDominantAxis()
        {
            var r = new NavigationRepeater();
            Assert.AreEqual(Direction.None, r.Update(new Vector2(0.4f, 0f), 0.016f), "below the press threshold");
            Assert.AreEqual(Direction.Right, r.Update(new Vector2(0.6f, 0f), 0.016f));
            Assert.AreEqual(Direction.None, r.Update(new Vector2(0.4f, 0f), 0.016f), "still held above release");
            Assert.AreEqual(Direction.Right, r.Held);
            Assert.AreEqual(Direction.Down, NavigationRepeater.ToDirection(new Vector2(0.6f, -0.8f), 0.5f));
            Assert.AreEqual(Direction.Left, NavigationRepeater.ToDirection(new Vector2(-0.8f, 0.6f), 0.5f));
        }

        // ---- Geometry -------------------------------------------------------------------------

        [Test]
        public void WrapAround_IsAMoveAgainstTheDirection()
        {
            var from = new Rect(0, 100, 100, 40);
            Assert.IsTrue(PanelNavigation.IsWrapAround(Direction.Down, from, new Rect(0, 0, 100, 40)));
            Assert.IsFalse(PanelNavigation.IsWrapAround(Direction.Down, from, new Rect(200, 160, 100, 40)));
            Assert.IsTrue(PanelNavigation.IsWrapAround(Direction.Right, from, new Rect(-200, 100, 100, 40)));
            Assert.IsFalse(PanelNavigation.IsWrapAround(Direction.Up, from, new Rect(0, 0, 100, 40)));
        }

        [Test]
        public void Score_PrefersTheAlignedNeighbour_AndRejectsTheOtherSide()
        {
            var from = new Rect(0, 0, 100, 40);
            var below = PanelNavigation.Score(from, new Rect(0, 60, 400, 300), Direction.Down);
            var belowAside = PanelNavigation.Score(from, new Rect(300, 50, 100, 40), Direction.Down);
            Assert.Less(below, belowAside, "a list right below beats a button off to the side");
            Assert.AreEqual(float.MaxValue, PanelNavigation.Score(from, new Rect(0, -60, 100, 40), Direction.Down));
            Assert.AreEqual(float.MaxValue, PanelNavigation.Score(from, new Rect(-200, 0, 100, 40), Direction.Right));
        }

        [Test]
        public void Reveal_ScrollsOnlyWhenNeeded_KeepingAMargin()
        {
            Assert.AreEqual(0f, PanelNavigation.Reveal(100, 140, 0, 400), "already visible");
            Assert.Greater(PanelNavigation.Reveal(380, 420, 0, 400), 20f, "below: scroll down past it");
            Assert.Less(PanelNavigation.Reveal(-30, 10, 0, 400), -30f, "above: scroll up past it");
            Assert.AreEqual(0f, PanelNavigation.Reveal(0, 40, 0, float.NaN));
        }

        // ---- Sections / input scope -------------------------------------------------------------

        [Test]
        public void SelectAdjacentSection_CyclesTheSectionsOfTheTab()
        {
            using var s = TestDebugger.Create();
            s.Panel.Show(DebugTabIds.SystemInformation);
            var root = (SectionedPage)s.Pages.CurrentPage;
            Assume.That(root.Tab.Sections.Count, Is.GreaterThan(1));
            var first = root.SelectedSectionId;

            s.Pages.SelectAdjacentSection(1);
            Assert.AreNotEqual(first, root.SelectedSectionId);
            s.Pages.SelectAdjacentSection(-1);
            Assert.AreEqual(first, root.SelectedSectionId);

            s.Pages.SelectAdjacentSection(-1);
            Assert.AreEqual(root.Tab.Sections[root.Tab.Sections.Count - 1].Id, root.SelectedSectionId, "wraps");
        }

        [Test]
        public void PanelActions_ListenWhileThePinPadIsShown()
        {
            using var s = TestDebugger.Create(settings: c =>
            {
                c.EntryCode.Required = true;
                c.EntryCode.Code = "1234";
            });
            var navigate = s.Input.Find(DebugInputActions.Navigate);
            Assert.IsFalse(navigate.enabled);

            s.Panel.Show();
            Assert.IsTrue(s.Panel.IsEntryCodeShown);
            s.Tick(0.016f);
            Assert.IsTrue(s.Input.IsCapturing);
            Assert.IsTrue(navigate.enabled, "the PIN pad is navigated with the same actions");
        }

        [Test]
        public void ReadValue_IsDefault_OutOfScope()
        {
            using var s = TestDebugger.Create();
            Assert.AreEqual(Vector2.zero, s.Input.ReadValue<Vector2>(DebugInputActions.Navigate));
            Assert.AreEqual(Vector2.zero, s.Input.ReadValue<Vector2>("missing"));
        }
    }
}
