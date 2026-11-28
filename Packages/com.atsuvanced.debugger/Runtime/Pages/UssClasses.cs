namespace Atsuvanced.Debugger
{
    /// <summary>USS class names shared by the panel and pages. Use them in custom pages to match the built-in UI.</summary>
    public static class UssClasses
    {
        /// <summary>Hides an element (<c>display: none</c>). Toggle it with <c>EnableInClassList</c>.</summary>
        public const string Hidden = "atsu-hidden";

        /// <summary>
        ///     A non-control element that navigation can focus (<see cref="DebugNavigation.MakeFocusStop" />). The built-in
        ///     theme highlights it while focused.
        /// </summary>
        public const string FocusStop = "atsu-focus-stop";
    }
}