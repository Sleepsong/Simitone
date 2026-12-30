using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Content;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using FSO.SimAntics.Primitives;
using Simitone.Client.UI.Panels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// Trips one Sim makes alone (Downtown, say). The game only brings the Sim who called the cab, which leaves the
    /// other player with nobody to play. So before the lot changes, whoever plays another member of the family is asked
    /// whether they come along, and if so their Sim is put on the lot too and brought home again.
    ///
    /// This runs on the host. Guests answer the question and are sent the lot with everyone already on it.
    /// </summary>
    public static class CoopTrip
    {
        private const double AnswerTime = 45; //seconds before no answer counts as no

        private static readonly VMMotive[] Needs =
        {
            VMMotive.Energy, VMMotive.Comfort, VMMotive.Hunger, VMMotive.Hygiene, VMMotive.Bladder, VMMotive.Social, VMMotive.Fun
        };

        //the question that is open: the Sim each player who has not answered yet would bring
        private static Dictionary<uint, uint> Asked;
        private static double TimeLeft;
        private static UIMobileAlert Dialog; //on this screen: the question, or that somebody else is being asked it

        private static readonly HashSet<uint> Companions = new HashSet<uint>(); //who came along, by GUID
        private static readonly Dictionary<uint, short[]> NeedsOf = new Dictionary<uint, short[]>(); //everyone in the party, as they left the last lot
        private static readonly Dictionary<uint, uint> PlayerOf = new Dictionary<uint, uint>(); //and who was playing them
        private static readonly HashSet<uint> AtHome = new HashSet<uint>(); //players whose Sim stayed behind
        private static uint Traveller; //the Sim who set out from home
        private static bool Arriving, GoingHome;

        /// <summary>True if the lot that is about to load has to take in Sims from the last one.</summary>
        public static bool IsArriving { get { return Arriving; } }

        /// <summary>
        /// Whether this player's Sim is at home while the lot being played is somewhere else. The Sim may well turn up there
        /// as a passer-by, as anyone in the neighbourhood does, but is not theirs to play.
        /// </summary>
        public static bool StaysHome(uint player)
        {
            return AtHome.Contains(player);
        }

        /// <summary>For a new session, or when the lot is closed.</summary>
        public static void Reset()
        {
            if (Asked != null) CoopManager.Host?.SendToGuests(CoopFrameKind.TripQuestion, new byte[0]);
            Asked = null;
            CloseDialog();
            Companions.Clear();
            NeedsOf.Clear();
            PlayerOf.Clear();
            AtHome.Clear();
            Traveller = 0;
            Arriving = false;
        }

        /// <summary>
        /// Called every frame while a lot change is due. Returns true once it can go ahead: at once, unless
        /// another player has to be asked first.
        /// </summary>
        public static bool ReadyToLeave(VM vm, bool fromHome, bool toHome, string place, double seconds)
        {
            if (Asked == null)
            {
                if (!fromHome)
                {
                    Pack(vm, toHome);
                    return true;
                }
                Reset();
                if (!CoopManager.HasGuests || toHome) return true;
                var state = Content.Get().Neighborhood.GameState;
                if (state.LotTransitInfo == 1) return true; //the whole family goes
                Traveller = state.DowntownSimGUID;
                Ask(vm, place);
            }
            else
            {
                TimeLeft -= seconds;
                foreach (var player in Asked.Keys.ToList())
                {
                    if (TimeLeft <= 0 || (player != CoopProtocol.HostPlayerID && CoopManager.Host?.GuestName(player) == null))
                    {
                        Asked.Remove(player);
                        AtHome.Add(player);
                    }
                }
            }

            if (Asked.Count > 0) return false;
            Asked = null;
            CloseDialog();
            CoopManager.Host?.SendToGuests(CoopFrameKind.TripQuestion, new byte[0]); //takes any dialog down
            Pack(vm, toHome);
            return true;
        }

        private static void Ask(VM vm, string place)
        {
            Asked = new Dictionary<uint, uint>();
            TimeLeft = AnswerTime;
            var family = vm.TS1State.CurrentFamily?.FamilyGUIDs;
            var traveller = vm.Context.ObjectQueries.Avatars.FirstOrDefault(x => x.Object.OBJ.GUID == Traveller);
            if (family == null || traveller == null) return;

            var names = new List<string>();
            foreach (var player in CoopManager.Host.GuestIDs().Append(CoopProtocol.HostPlayerID))
            {
                var sim = vm.GetAvatarByPersist(player);
                if (sim == null || sim.PersistID != player || sim == traveller || sim.Dead || sim.IsPet) continue;
                if (sim.Position == LotTilePos.OUT_OF_WORLD || !family.Contains(sim.Object.OBJ.GUID)) continue; //at work, say
                Asked[player] = sim.Object.OBJ.GUID;
                names.Add(sim.Name);
                var question = traveller.Name + " is going " + place + ". Should " + sim.Name + " come along?\n\n" +
                    "If not, " + sim.Name + " stays at home, where time stands still until " + traveller.Name + " is back, and you can only watch.";
                if (player == CoopProtocol.HostPlayerID) ShowQuestion(question, sim.Name);
                else CoopManager.Host.SendTo(player, CoopFrameKind.TripQuestion, PackQuestion(true, question, sim.Name));
            }
            if (Asked.Count == 0) return;
            Console.WriteLine("COOP asking whether " + string.Join(", ", names) + " goes along with " + traveller.Name);

            var waiting = "Asking whether " + string.Join(" and ", names) + " would like to come along with " + traveller.Name + "...";
            foreach (var guest in CoopManager.Host.GuestIDs())
            {
                if (!Asked.ContainsKey(guest)) CoopManager.Host.SendTo(guest, CoopFrameKind.TripQuestion, PackQuestion(false, waiting, ""));
            }
            if (!Asked.ContainsKey(CoopProtocol.HostPlayerID)) ShowWaiting(waiting, true);
        }

        /// <summary>A player has answered the question.</summary>
        public static void Answer(uint player, bool comes)
        {
            if (Asked == null || !Asked.Remove(player, out var sim)) return;
            Console.WriteLine("COOP " + (comes ? "coming along" : "staying at home"));
            if (comes) Companions.Add(sim);
            else AtHome.Add(player);
        }

        /// <summary>Notes how everyone in the party is as they leave a lot.</summary>
        private static void Pack(VM vm, bool toHome)
        {
            Arriving = false;
            if (toHome) AtHome.Clear();
            if (Companions.Count == 0) return;
            NeedsOf.Clear();
            PlayerOf.Clear();
            foreach (var sim in vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>())
            {
                var guid = sim.Object.OBJ.GUID;
                if (sim.Dead || (guid != Traveller && !Companions.Contains(guid))) continue;
                NeedsOf[guid] = Needs.Select(x => sim.GetMotiveData(x)).ToArray();
                if (sim.PersistID == CoopProtocol.HostPlayerID || CoopProtocol.IsGuestID(sim.PersistID)) PlayerOf[guid] = sim.PersistID;
            }
            Arriving = true;
            GoingHome = toHome;
        }

        /// <summary>
        /// Puts the party on the lot that has just loaded. This has to run inside a tick, before the state guests are sent is taken.
        /// The Sim who called the cab is left to the lot's own scripts.
        /// </summary>
        public static void Arrive(VM vm)
        {
            if (!Arriving) return;
            Arriving = false;
            var home = GoingHome;
            var neighbourhood = Content.Get().Neighborhood;
            var caller = neighbourhood.GameState.DowntownSimGUID;
            var family = neighbourhood.GameState.ActiveFamily;
            foreach (var member in NeedsOf)
            {
                var sim = vm.Context.ObjectQueries.Avatars.OfType<VMAvatar>().FirstOrDefault(x => x.Object.OBJ.GUID == member.Key);
                if (!home)
                {
                    if (member.Key == caller) continue;
                    if (sim == null) sim = Create(vm, member.Key, family?.ChunkID);
                }
                if (sim == null) continue;
                for (int i = 0; i < Needs.Length; i++) sim.SetMotiveData(Needs[i], member.Value[i]);
            }
            if (home) Reset();
        }

        private static VMAvatar Create(VM vm, uint guid, ushort? family)
        {
            var sim = vm.Context.CreateObjectInstance(guid, LotTilePos.OUT_OF_WORLD, Direction.NORTH)?.BaseObject as VMAvatar;
            if (sim == null) return null;
            if (family != null) sim.SetPersonData(VMPersonDataVariable.TS1FamilyNumber, (short)family.Value);
            sim.SetPersonData(VMPersonDataVariable.PersonType, 0); //one of the household, not a visitor
            var place = ArrivalObject(vm);
            if (place == null || !VMFindLocationFor.FindLocationFor(sim, place, vm.Context, VMPlaceRequestFlags.Default))
                sim.SetPosition(LotTilePos.FromBigTile(1, 1, 1), Direction.NORTH, vm.Context); //as the game does for want of better
            Console.WriteLine("COOP " + sim.Name + " came along, and is at " + sim.Position);
            if (PlayerOf.TryGetValue(guid, out var player) && vm.GetAvatarByPersist(player) == null)
            {
                //theirs from the start: nobody's Sim may decide to go home in its very first tick
                sim.PersistID = player;
                vm.Context.ObjectQueries.RegisterAvatarPersist(sim, player);
            }
            sim.AvatarState.Permissions = FSO.SimAntics.Model.TSOPlatform.VMTSOAvatarPermissions.Owner;
            vm.Scheduler.RescheduleInterrupt(sim);
            return sim;
        }

        /// <summary>
        /// Something near where the cab stops: the mailbox, or on lots without one, the pay phone closest to the edge.
        /// </summary>
        private static VMEntity ArrivalObject(VM vm)
        {
            var placed = vm.Entities.Where(x => x.Position != LotTilePos.OUT_OF_WORLD).ToList();
            var mailbox = placed.FirstOrDefault(x => x.Object.OBJ.GUID == 0xEF121974 || x.Object.OBJ.GUID == 0x1D95C9B0);
            if (mailbox != null) return mailbox;
            var size = vm.Context.Architecture.Width * 16;
            return placed.Where(x => x.Object.OBJ.GUID == 0x74E7FFA9)
                .OrderBy(x => Math.Min(Math.Min((int)x.Position.x, x.Position.y), Math.Min(size - x.Position.x, size - x.Position.y))).FirstOrDefault();
        }

        #region Dialogs

        private static byte[] PackQuestion(bool answer, string text, string sim)
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, Encoding.UTF8))
                {
                    writer.Write(answer);
                    writer.Write(text);
                    writer.Write(sim);
                }
                return stream.ToArray();
            }
        }

        /// <summary>On a guest: the host asks its player, says somebody else is being asked, or (no data) that it is settled.</summary>
        public static void GuestQuestion(byte[] data)
        {
            CloseDialog();
            if (data.Length == 0) return;
            using (var reader = new BinaryReader(new MemoryStream(data), Encoding.UTF8))
            {
                var answer = reader.ReadBoolean();
                var text = reader.ReadString();
                var sim = reader.ReadString();
                if (answer) ShowQuestion(text, sim);
                else ShowWaiting(text, false);
            }
        }

        private static void ShowQuestion(string text, string sim)
        {
            Show(text, new UIAlertButton[]
            {
                new UIAlertButton(UIAlertButtonType.Yes, (btn) => { CloseDialog(); CoopManager.AnswerTrip(true); }, "Come along"),
                new UIAlertButton(UIAlertButtonType.No, (btn) => { CloseDialog(); CoopManager.AnswerTrip(false); }, "Stay home")
            });
        }

        private static void ShowWaiting(string text, bool canSkip)
        {
            Show(text, canSkip
                ? new UIAlertButton[] { new UIAlertButton(UIAlertButtonType.OK, (btn) => { CloseDialog(); TimeLeft = 0; }, "Go now") }
                : UIAlertButton.Ok((btn) => CloseDialog()));
        }

        private static void Show(string text, UIAlertButton[] buttons)
        {
            CloseDialog();
            Dialog = new UIMobileAlert(new UIAlertOptions() { Title = "Travelling Together", Message = text, Width = 500, Buttons = buttons });
            UIScreen.GlobalShowDialog(Dialog, true);
        }

        public static void CloseDialog()
        {
            Dialog?.Close();
            Dialog = null;
        }

        #endregion
    }
}
