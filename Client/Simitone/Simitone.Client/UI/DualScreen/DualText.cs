namespace Simitone.Client.UI.DualScreen
{
    /// <summary>
    /// The second screen's own words, in one place.
    /// Where the game already has the words, they come from there, so the two screens can't disagree: the needs'
    /// names from the game's string tables (as the main screen has them), and the pages', categories' and floors'
    /// names from the main panel's lists. What's left is here, to be changed or translated together.
    /// </summary>
    public static class DualText
    {
        /// <summary>
        /// What the controls' screen calls the screen the game is on. Not "the top screen": the controls can be under
        /// the game (the Thor), over it (Swap Screens there) or in the hand with the game on a TV, and the game can't
        /// tell which. This is right for all of them.
        /// </summary>
        public const string OtherScreen = "the other screen";

        // ---- away from a lot
        public const string IdleHint = "On a lot, your Sims' controls show up here.";
        public static string ChooseHouse => "Choose a house on " + OtherScreen + ".";
        public static string ChooseLot => "Choose a lot for the family on " + OtherScreen + ".";
        public static string FamilyEditHint => "Add Sims with +, and tap one to edit or delete them. Name the family above, then Done. The family stands on "
            + OtherScreen + ".";
        public const string CreateASim = "Create a Sim";

        // ---- on a lot
        /// <summary>The pages' names when there's no lot to ask (the main panel's, in its order).</summary>
        public static readonly string[] DefaultPageNames = { "Needs", "Job", "Personality", "Relationships", "Inventory" };
        /// <summary>A page's title: whose it is, and which.</summary>
        public static string PageTitle(string sim, string page) => string.IsNullOrEmpty(sim) ? page : sim + " \u00B7 " + page;
        public const string NoSim = "No Sim selected";
        /// <summary>The wall views, in the game's order (for the pad's label on each).</summary>
        public static readonly string[] WallViews = { "Walls down", "Walls cut away", "Walls up", "Roof" };
        public const string FloorUp = "Up a floor";
        public const string FloorDown = "Down a floor";
        /// <summary>The clock's buttons, in its order.</summary>
        public static readonly string[] Speeds = { "Normal speed", "Fast", "Very fast", "Pause" };

        // ---- buy and build
        public const string Search = "Search";
        public const string SearchPrompt = "Search all items\u2026";
        public const string ChooseKind = "Choose a kind of item, or search";
        public const string OneFound = "1 item found";
        public static string ManyFound(int count) => count + " items found";
        public const string PutBack = "Put back";
        public const string Sell = "Sell";
        public const string Close = "Close";
        public const string CantSell = "It can't be sold. Place it somewhere else, or put it back.";
        public static string SellFor(string price) => "Sell it for " + price + ", place it somewhere else, or put it back.";
        public const string ThrowAway = "Throw it away, place it somewhere else, or put it back.";

        public const string Back = "Back";
    }
}
