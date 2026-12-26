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
        public static string ChooseHouse => "Choose a house here, or on " + OtherScreen + ".";
        public static string ChooseLot => "Choose a lot for the family here, or on " + OtherScreen + ".";
        // the list of houses: what's under a house's name
        /// <summary>A family's house: who they are and what they're worth (as the house's own panel counts it).</summary>
        public static string FamilyLine(string family, string worth) => family + " \u00B7 " + worth;
        public static string ForSale(string price) => "For sale \u00B7 " + price;
        public const string CommunityLot = "Community lot";
        /// <summary>A lot the game has no name or address for.</summary>
        public static string LotNumber(int number) => "Lot " + number;
        public static string FamilyEditHint => "Add Sims with +, and tap one to edit or delete them. Name the family above, then Done. The family stands on "
            + OtherScreen + ".";
        public const string CreateASim = "Create a Sim";

        // ---- on a lot
        /// <summary>The pages' names when there's no lot to ask (the main panel's, in its order).</summary>
        public static readonly string[] DefaultPageNames = { "Needs", "Job", "Personality", "Relationships", "Inventory" };
        /// <summary>A page's title: whose it is, and which.</summary>
        public static string PageTitle(string sim, string page) => string.IsNullOrEmpty(sim) ? page : sim + " \u00B7 " + page;
        public const string NoSim = "No Sim selected";
        /// <summary>The page after the Sim's: the lot's plan.</summary>
        public const string PlanPage = "Lot plan";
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

        /// <summary>What Back's place does with a build tool out (as the pad's B).</summary>
        public const string PutAway = "Put away";
        public const string TurnLeft = "Turn it left";
        public const string TurnRight = "Turn it right";
        // a build tool's two switches (the pad's held X and Y, a keyboard's Shift and Ctrl): what they do differs by tool
        public const string WholeRoom = "Whole room";
        public const string Erase = "Erase";
        /// <summary>The wall tool's: drag out four walls at once.</summary>
        public const string Room = "Room";
        /// <summary>Raising and lowering the ground: in small steps; and keeping the slope around it gentle.</summary>
        public const string FineSteps = "Fine";
        public const string Smooth = "Smooth";
        /// <summary>The grass tool's: a lighter touch; and bare earth in place of grass.</summary>
        public const string Gentle = "Gentle";
        public const string BareEarth = "Bare earth";

        public const string Back = "Back";

        // ---- options
        public const string Options = "Options";
        public const string Controls = "Controls";
        /// <summary>In place of Save's name for a moment, once it has.</summary>
        public const string Saved = "Saved";
        public const string On = "On";
        public const string Off = "Off";
        public static string FreeWill(bool on) => "Free Will: " + (on ? On : Off);
        /// <summary>Beside the switch for the controller's hints on the screen the game is on.</summary>
        public static string HintsLabel => "Button hints on " + OtherScreen;

        // ---- the marker on the game's screen while a message or a question waits on this one
        public static string ReadOnOther => "Read it on " + OtherScreen;
        public static string AnswerOnOther => "Answer on " + OtherScreen;

        /// <summary>
        /// One line of the controls list: the controller's button or buttons, by the names UIDualOptions knows (LS, RS,
        /// DPAD, A, B, X, Y, LB, RB, LT, RT, SELECT, START, L3, R3; A, B, X and Y are the Xbox places, whatever the
        /// pad calls them), and what they do.
        /// </summary>
        public struct ControlLine
        {
            public readonly string Buttons;
            public readonly string Does;
            public ControlLine(string buttons, string does)
            {
                Buttons = buttons;
                Does = does;
            }
        }

        /// <summary>The controls list's parts: what the controller does in any mode, in live mode, and in buy and build.</summary>
        public static readonly string[] ControlSections = { "Any mode", "Live", "Buy and build" };

        /// <summary>The controller's buttons, a part of the list at a time (see UILotControlPadHelper, which reads them).</summary>
        public static readonly ControlLine[][] ControlLines =
        {
            new[]
            {
                new ControlLine("RS", "Zoom, and turn the view"),
                new ControlLine("SELECT", "Next mode. Hold: choose one"),
                new ControlLine("START", "Pause, and carry on"),
                new ControlLine("L3", "Walls: down, cut away, up, roof"),
                new ControlLine("R3", "Find your Sim"),
                new ControlLine("LB RB LT RT", "All held: the cheat box"),
            },
            new[]
            {
                new ControlLine("LS", "Move the cursor (or walk, in direct control)"),
                new ControlLine("A", "Use what it's on, or go there"),
                new ControlLine("DPAD", "Up, down: floor. Left, right: speed"),
                new ControlLine("LB RB", "Previous, next Sim"),
                new ControlLine("LT RT", "Previous, next page on this screen"),
                new ControlLine("Y", "To this screen's controls, and back"),
                new ControlLine("X", "Direct control, and back (3D view)"),
                new ControlLine("B", "Back, from a menu or from this screen"),
            },
            new[]
            {
                new ControlLine("LS", "Scroll the lot under the cursor"),
                new ControlLine("A", "Pick up, place, or use a tool (hold to drag)"),
                new ControlLine("DPAD", "Up, down: floor"),
                new ControlLine("LB RB", "Turn what's in hand"),
                new ControlLine("X", "Copy what it's on. Tool: hold for its first switch"),
                new ControlLine("Y", "Sell what's in hand. Tool: hold for its second switch"),
                new ControlLine("B", "Put it back, or put the tool away"),
                new ControlLine("LT", "To the catalog on this screen (there, Y searches), and back"),
                new ControlLine("RT", "Next category"),
            },
        };
    }
}
