using FSO.SimAntics;
using FSO.SimAntics.Engine.TSOTransaction;
using FSO.SimAntics.Model;
using FSO.SimAntics.NetPlay.Drivers;
using FSO.SimAntics.NetPlay.Model;
using FSO.SimAntics.NetPlay.Model.Commands;
using FSO.SimAntics.Primitives;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// The host's VM driver while a co-op session is open. It is FreeSO's server driver with the
    /// TS1 specific rules FreeSO does not have:
    ///  - the game speed of every tick is recorded, so guests can run each tick at the host's speed;
    ///  - so is the family's money, as purchases are paid for on the host alone, outside the simulation;
    ///  - guests do not get a Sim assigned (or sent off the lot) by the TSO join/leave commands;
    ///  - nobody can take a Sim that another connected player controls, and guests can only take family members.
    /// </summary>
    public class CoopServerDriver : VMServerDriver
    {
        /// <summary>IDs of the guests that are connected right now. Maintained by <see cref="CoopHost"/>.</summary>
        public readonly HashSet<uint> GuestIDs = new HashSet<uint>();

        /// <summary>
        /// The host's neighbourhood (a packed <see cref="CoopWorld"/>) as it was when the lot state that
        /// joining and resyncing guests are sent was taken. Null if it could not be captured.
        /// </summary>
        public byte[] SyncWorld { get; private set; }

        //the base driver starts a new tick history whenever it takes a lot state, and gives no other sign of it
        private static readonly FieldInfo SyncHistoryField = typeof(VMServerDriver).GetField("TicksSinceSync", BindingFlags.NonPublic | BindingFlags.Instance);
        private object LastSyncHistory;
        private static readonly FieldInfo LastSyncField = typeof(VMServerDriver).GetField("LastSync", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo SyncSerializingField = typeof(VMServerDriver).GetField("SyncSerializing", BindingFlags.NonPublic | BindingFlags.Instance);

        private const int FRESH_SYNC_COOLDOWN = 10 * 30; //ticks between host reloads forced by guests losing sync
        private int TicksSinceFreshSync = FRESH_SYNC_COOLDOWN;

        private VM VM;
        private readonly List<short> PendingSpeeds = new List<short>();
        //tick packets are kept by the base driver to catch up joining players, so remember the speeds for each
        private readonly ConditionalWeakTable<byte[], short[]> SpeedsByPacket = new ConditionalWeakTable<byte[], short[]>();
        private readonly List<int> PendingBudgets = new List<int>();
        private readonly ConditionalWeakTable<byte[], int[]> BudgetsByPacket = new ConditionalWeakTable<byte[], int[]>();
        private readonly List<CoopRules> PendingRules = new List<CoopRules>(); //the host's settings in each tick: they change what Sims do
        private readonly ConditionalWeakTable<byte[], CoopRules[]> RulesByPacket = new ConditionalWeakTable<byte[], CoopRules[]>();
        public const int NoBudget = int.MinValue; //no family on the lot
        //Sims claimed by a command that has not run yet, so two players cannot take the same Sim in one tick
        private readonly Dictionary<short, uint> PendingClaims = new Dictionary<short, uint>();
        private volatile bool ArchitecturePending; //something built is about to change the lot
        /// <summary>Set while a lot is being loaded: whether it is one without a household (game global 32), to apply once it has.</summary>
        public bool? LoadingSimless;
        private bool DialogAnswerPending; //the open question has been answered by a command that has not run yet

        #region The open question

        private class Question
        {
            public string ID;
            public short Sim;         //the Sim or object that asks
            public string[] Options;  //what can be voted for, or null if one answer is enough
            public HashSet<uint> Voters;
            public readonly Dictionary<uint, byte> Votes = new Dictionary<uint, byte>();
            public System.DateTime Until;
        }

        private const double VoteTime = 30; //seconds after the first vote before the rest no longer count
        private const char IDMark = '\u0001';
        private static readonly System.Random Coin = new System.Random();
        private Question Asked;

        /// <summary>The same for everyone who is shown this question, and different from the one before or after it.</summary>
        public static string QuestionID(VMDialogInfo info)
        {
            return info.DialogID.ToString("x") + ":" + (info.Caller?.ObjectID ?? 0);
        }

        /// <summary>
        /// The text to send with an answer. It says which question it is for: by the time it gets to the host,
        /// somebody else may have answered that one, and another may be open.
        /// </summary>
        public static string MarkAnswer(string questionID, string text)
        {
            return IDMark + questionID + IDMark + text;
        }

        /// <summary>
        /// The game now waits for this question to be answered. With options, everyone votes; otherwise the first answer counts.
        /// </summary>
        public void Ask(VMDialogInfo info, string[] options)
        {
            Asked = new Question
            {
                ID = QuestionID(info),
                Sim = info.Caller?.ObjectID ?? 0,
                Options = options,
                Voters = new HashSet<uint>(GuestIDs) { CoopProtocol.HostPlayerID }
            };
        }

        /// <summary>An answer from a player. Returns true if it goes on to the game, false if it was only a vote or too late.</summary>
        private bool TakeAnswer(VMNetDialogResponseCmd answer)
        {
            var text = answer.ResponseText ?? "";
            if (text.Length > 0 && text[0] == IDMark)
            {
                var end = text.IndexOf(IDMark, 1);
                if (end < 0 || Asked == null || text.Substring(1, end - 1) != Asked.ID) return false;
                answer.ResponseText = text.Substring(end + 1);
            }
            //only the first answer to a question counts. Another would find nothing to answer, and leave the
            //game paused: the speed to go back to has been used up.
            if (DialogAnswerPending || (VM.GlobalBlockingDialog == null && VM.LastSpeedMultiplier == 0)) return false;
            if (Asked?.Options != null)
            {
                Vote(answer.ActorUID, answer.ResponseCode);
                return false;
            }
            Asked = null;
            DialogAnswerPending = true;
            return true;
        }

        private void Vote(uint player, byte option)
        {
            if (option >= Asked.Options.Length || !Asked.Voters.Contains(player) || Asked.Votes.ContainsKey(player)) return;
            if (Asked.Votes.Count == 0) Asked.Until = System.DateTime.UtcNow.AddSeconds(VoteTime);
            Asked.Votes[player] = option;
            if (Asked.Voters.Count > 1) CoopManager.TellAll(CoopManager.PlayerName(player) + " voted: " + Asked.Options[option], player);
            CountVotes();
        }

        /// <summary>Gives the game its answer once everyone has voted, the rest could not change it, or they took too long.</summary>
        private void CountVotes()
        {
            if (Asked?.Options == null || Asked.Votes.Count == 0 || DialogAnswerPending) return;
            if (VM.GlobalBlockingDialog == null)
            {
                Asked = null; //the game gave up waiting
                return;
            }
            var counts = new int[Asked.Options.Length];
            foreach (var vote in Asked.Votes.Values) counts[vote]++;
            var most = counts.Max();
            var winners = Enumerable.Range(0, counts.Length).Where(x => counts[x] == most).ToList();
            var second = (winners.Count > 1) ? most : counts.Where(x => x != most).DefaultIfEmpty(0).Max();
            var missing = Asked.Voters.Count(x => IsConnectedPlayer(x) && !Asked.Votes.ContainsKey(x));
            if (missing > 0 && System.DateTime.UtcNow < Asked.Until && most <= second + missing) return;

            var winner = winners[0];
            var why = "The vote: ";
            if (winners.Count > 1)
            {
                //it is their Sim's business first
                var owner = VM.GetObjectById(Asked.Sim)?.PersistID ?? 0;
                if (IsConnectedPlayer(owner) && Asked.Votes.TryGetValue(owner, out var own) && winners.Contains(own))
                {
                    winner = own;
                    why = "A tie, so " + CoopManager.PlayerName(owner) + " decides for their Sim: ";
                }
                else
                {
                    winner = winners[Coin.Next(winners.Count)];
                    why = "A tie, decided by a coin toss: ";
                }
            }
            if (Asked.Voters.Count > 1) CoopManager.TellAll(why + Asked.Options[winner]);
            Asked = null;
            DialogAnswerPending = true;
            base.SendCommand(new VMNetDialogResponseCmd { ActorUID = VM.MyUID, ResponseCode = (byte)winner, ResponseText = "" });
        }

        #endregion

        /// <summary>Whether this command is about an object another player is moving.</summary>
        private bool IsHeld(uint actor, short objectID)
        {
            var obj = VM?.GetObjectById(objectID);
            return obj != null && CoopManager.HeldByOther(obj.MultitileGroup.BaseObject.ObjectID, actor) != 0;
        }

        //the Sim (by GUID) each player last controlled, to give it back to them on the next lot
        private static readonly Dictionary<uint, uint> LastSims = new Dictionary<uint, uint>();

        /// <summary>
        /// The host arriving on a lot. The base command gives the host the first family member there, and on a trip that
        /// one Sim made alone, that is the Sim. This gives every player the one they had before instead. It has to happen
        /// in the command: the state guests are sent is taken in the same tick.
        /// </summary>
        private class HostJoinCmd : VMNetSimJoinCmd
        {
            static HostJoinCmd()
            {
                //commands are looked up by type. Guests never see this one: they are sent the lot as it leaves it
                VMNetCommand.ReverseMap[typeof(HostJoinCmd)] = VMCommandType.SimJoin;
            }

            private readonly CoopServerDriver Driver;

            public HostJoinCmd(CoopServerDriver driver, VMNetSimJoinCmd original)
            {
                Driver = driver;
                ActorUID = original.ActorUID;
                AvatarState = original.AvatarState;
            }

            public override bool Execute(VM vm)
            {
                CoopTrip.Arrive(vm);
                var result = base.Execute(vm);
                var family = vm.TS1State?.CurrentFamily?.FamilyGUIDs;
                if (family == null) return result;
                var sims = vm.Entities.OfType<VMAvatar>().Where(x => family.Contains(x.Object.OBJ.GUID)).ToList();
                var returned = new Dictionary<uint, VMAvatar>();
                foreach (var player in Driver.GuestIDs.Append(ActorUID))
                {
                    if (!LastSims.TryGetValue(player, out var guid)) continue;
                    var sim = sims.FirstOrDefault(x => x.Object.OBJ.GUID == guid);
                    if (sim != null && !returned.ContainsValue(sim)) returned[player] = sim;
                }

                var taken = sims.FirstOrDefault(x => x.PersistID == ActorUID);
                if (taken != null && (returned.ContainsKey(ActorUID) || returned.ContainsValue(taken)))
                {
                    vm.Context.ObjectQueries.RemoveAvatarPersist(ActorUID);
                    taken.PersistID = 0;
                }
                foreach (var pair in returned)
                {
                    pair.Value.PersistID = pair.Key;
                    vm.Context.ObjectQueries.RegisterAvatarPersist(pair.Value, pair.Key);
                }
                if (returned.TryGetValue(ActorUID, out var own)) vm.SetGlobalValue(3, own.ObjectID); //the selected Sim
                return result;
            }
        }

        /// <summary>
        /// A lot being built from its file, with whoever came along on the trip there put on it at once: the state
        /// guests are sent is taken in the same tick.
        /// </summary>
        private class ArriveCmd : VMBlueprintRestoreCmd
        {
            static ArriveCmd()
            {
                VMNetCommand.ReverseMap[typeof(ArriveCmd)] = VMCommandType.BlueprintRestore; //see HostJoinCmd
            }

            public ArriveCmd(VMBlueprintRestoreCmd original)
            {
                foreach (var field in typeof(VMBlueprintRestoreCmd).GetFields(BindingFlags.Public | BindingFlags.Instance))
                    field.SetValue(this, field.GetValue(original));
            }

            public override bool Execute(VM vm)
            {
                var result = base.Execute(vm);
                CoopTrip.Arrive(vm);
                return result;
            }
        }

        /// <summary>For a new session, whose guests are not the last one's.</summary>
        public static void ForgetSims()
        {
            LastSims.Clear();
        }

        private static VMAvatar SimOf(VM vm, uint player)
        {
            var sim = vm.GetAvatarByPersist(player);
            return (sim != null && !sim.Dead && sim.PersistID == player) ? sim : null;
        }

        /// <summary>
        /// Gives players who control nobody the Sim they had last, if it has turned up: on a trip, that is a moment
        /// after the lot is loaded. Until then nobody else can take it (see <see cref="CanTakeControl"/>).
        /// </summary>
        private void ReturnSims(VM vm)
        {
            if (GuestIDs.Count == 0 || vm.Context.Architecture == null) return;
            foreach (var player in GuestIDs.Append(vm.MyUID))
            {
                if (SimOf(vm, player) != null || PendingClaims.ContainsValue(player) || !LastSims.TryGetValue(player, out var guid)) continue;
                var sim = vm.Context.ObjectQueries.Avatars.FirstOrDefault(x => x.Object.OBJ.GUID == guid);
                if (sim != null && CanTakeControl(player, sim.ObjectID)) SendCommand(new VMNetChangeControlCmd { ActorUID = player, TargetID = sim.ObjectID });
            }
        }

        private void RememberSims(VM vm)
        {
            foreach (var player in GuestIDs.Append(vm.MyUID))
            {
                var sim = vm.GetAvatarByPersist(player);
                if (sim != null && sim.PersistID == player) LastSims[player] = sim.Object.OBJ.GUID;
            }
        }

        public CoopServerDriver(IVMTSOGlobalLink globalLink) : base(globalLink)
        {
            //subscribed first, so the speeds are stored before any other handler asks for them
            OnTickBroadcast += (msg, ignore) =>
            {
                RecordBudget(); //sent from inside the last of these ticks, but after it has run
                SpeedsByPacket.AddOrUpdate(msg.Data, PendingSpeeds.ToArray());
                BudgetsByPacket.AddOrUpdate(msg.Data, PendingBudgets.ToArray());
                RulesByPacket.AddOrUpdate(msg.Data, PendingRules.ToArray());
                PendingRules.Clear();
                PendingSpeeds.Clear();
                PendingBudgets.Clear();
            };
        }

        /// <summary>
        /// The game speed the host ran each tick of this packet at, or null if it is not a tick packet (eg. a state sync).
        /// </summary>
        public short[] GetSpeeds(byte[] packet)
        {
            return SpeedsByPacket.TryGetValue(packet, out var speeds) ? speeds : null;
        }

        /// <summary>
        /// The family's money on the host after each tick of this packet, or null if it is not a tick packet.
        /// </summary>
        public int[] GetBudgets(byte[] packet)
        {
            return BudgetsByPacket.TryGetValue(packet, out var budgets) ? budgets : null;
        }

        /// <summary>
        /// Whether Sims had free will on the host in each tick of this packet, or null if it is not a tick packet.
        /// </summary>
        public CoopRules[] GetRules(byte[] packet)
        {
            return RulesByPacket.TryGetValue(packet, out var rules) ? rules : null;
        }

        private void RecordBudget()
        {
            if (PendingBudgets.Count < PendingSpeeds.Count) PendingBudgets.Add(VM?.TS1State?.CurrentFamily?.Budget ?? NoBudget);
        }

        public override bool Tick(VM vm)
        {
            VM = vm;
            FixSimulationInfo(vm);
            CountVotes();
            if (TicksSinceFreshSync < FRESH_SYNC_COOLDOWN) TicksSinceFreshSync++;
            if (vm.SpeedMultiplier >= 0 && vm.GlobalBlockingDialog != null && !vm.GlobalBlockingDialog.Dead)
            {
                //the host picked a speed while the game waits for a question to be answered, which it may not even
                //know: it can be a guest's. Playing on would leave the Sim who asked behind. It gets its speed after.
                vm.LastSpeedMultiplier = vm.SpeedMultiplier;
                vm.SpeedMultiplier = -2;
            }
            PendingSpeeds.Add((short)System.Math.Max(short.MinValue, System.Math.Min(short.MaxValue, vm.SpeedMultiplier)));
            CoopReactions.Active = FSO.Client.GlobalSettings.Default.CoopReactions && GuestIDs.Count > 0;
            PendingRules.Add((VM.FreeWillEnabled ? CoopRules.FreeWill : 0) | (CoopReactions.Active ? CoopRules.Reactions : 0));
            var redraw = ArchitecturePending; //set once the command is queued, so if it is set, this tick runs it
            ArchitecturePending = false;
            Utils.SimOutfits.Complete(vm);
            ReturnSims(vm);
            var camera = CoopCamera.Save(vm);
            var switching = PendingClaims.Count > 0;
            var ownSwitch = PendingClaims.ContainsValue(vm.MyUID);
            var result = base.Tick(vm);
            if (switching) camera.Restore(vm, ownSwitch);
            RecordBudget();
            RememberSims(vm);
            if (LoadingSimless != null)
            {
                //before the state guests get is accompanied with the rest, below
                vm.SetGlobalValue(32, (short)(LoadingSimless.Value ? 1 : 0));
                LoadingSimless = null;
            }
            if (redraw) vm.Context.Architecture.SignalRedraw();
            //again, now: a lot is loaded by a command inside the tick, and the state for guests is taken at the
            //end of that same tick. It is written out in the background with this part last, well after we return.
            FixSimulationInfo(vm);
            PendingClaims.Clear(); //everything queued before this tick has now run
            DialogAnswerPending = false;
            if (vm.GlobalBlockingDialog?.Dead == true) RelinkDialog(vm); //the lot was reloaded while a question was open

            var history = SyncHistoryField?.GetValue(this);
            if (history != null && !ReferenceEquals(history, LastSyncHistory))
            {
                //a lot state was just taken. Guests replay every tick since it, so the neighbourhood
                //they get must be from this same moment.
                LastSyncHistory = history;
                CaptureWorld(vm);
            }
            else if (SyncHistoryField == null && SyncWorld == null && GuestIDs.Count > 0)
            {
                CaptureWorld(vm); //a different FreeSO: the best we can do is the neighbourhood as the first guest joins
            }
            return result;
        }

        /// <summary>
        /// FreeSO writes the lot's SIMI in the long layout when it came from a newer game file, but always labels
        /// and reads it as the short one - which makes the whole lot state unreadable for guests. This marks it
        /// short, as saving the lot does (VMTS1LotState.UpdateSIMI).
        /// </summary>
        private static void FixSimulationInfo(VM vm)
        {
            var simi = vm.TS1State?.SimulationInfo;
            if (simi != null && simi.Version > 0x3E) simi.Version = 0x3E;
        }

        /// <summary>
        /// Loading a lot state replaces every object, but not the VM's note of which one the game is stopped for,
        /// waiting for a question to be answered. Without it the answer never reaches the object that asked.
        /// </summary>
        public static void RelinkDialog(VM vm)
        {
            var asking = vm.Entities.FirstOrDefault(x => x.Thread?.BlockingState is VMDialogResult result && !result.Responded);
            if (asking != null) vm.GlobalBlockingDialog = asking;
        }

        private static bool HostHasObject(uint guid)
        {
            var objects = FSO.Content.Content.Get().WorldObjects;
            lock (objects.Entries) return objects.Entries.ContainsKey(guid);
        }

        /// <summary>
        /// A guest has come to a lot that is already being played. A lot in play is not quite the same as that lot
        /// saved and loaded (Sims in mid step, say), so the host reloads its own and sends the guest what that gives.
        /// </summary>
        public void GuestJoined()
        {
            if (VM?.Context.Architecture == null) return; //not running yet: loading the lot does this itself
            ForceFreshSync();
        }

        private void RequestFreshSync()
        {
            if (TicksSinceFreshSync < FRESH_SYNC_COOLDOWN) return;
            ForceFreshSync();
        }

        private void ForceFreshSync()
        {
            TicksSinceFreshSync = 0;
            SelfResync = true;
            try
            {
                //drop the state kept for joiners, unless one is being written right now, so a new one is taken
                if (LastSyncField != null && SyncHistoryField != null && SyncSerializingField != null
                    && !(bool)SyncSerializingField.GetValue(this))
                {
                    LastSyncField.SetValue(this, null);
                    SyncHistoryField.SetValue(this, null);
                }
            }
            catch (System.Exception) { } //a different FreeSO: guests wait for the base driver instead
        }

        private void CaptureWorld(VM vm)
        {
            try
            {
                var world = CoopWorld.Capture();
                world.ResumeSpeed = (short)vm.LastSpeedMultiplier;
                world.Simless = vm.GetGlobalValue(32);
                SyncWorld = world.Pack();
            }
            catch (System.Exception e)
            {
                SyncWorld = null;
                System.Console.WriteLine("COOP could not capture the neighbourhood for guests: " + e.Message);
            }
        }

        public override void SendCommand(VMNetCommandBodyAbstract cmd)
        {
            if (CoopProtocol.IsGuestID(cmd.ActorUID) && (cmd is VMNetSimJoinCmd || cmd is VMNetSimLeaveCmd))
            {
                //in TS1 mode a join grabs the first family member (often the host's Sim) and a leave walks
                //the Sim off the lot. Guests pick a free Sim themselves and just let go of it when they leave.
                return;
            }

            if (cmd is VMBlueprintRestoreCmd restore && CoopTrip.IsArriving) cmd = new ArriveCmd(restore);
            if (cmd is VMNetSimJoinCmd join && (GuestIDs.Count > 0 || CoopTrip.IsArriving)) cmd = new HostJoinCmd(this, join);

            if (GuestIDs.Count > 0)
            {
                //A lot that was just built from a house file is not quite the same as that lot saved and loaded
                //again, and saved and loaded is what guests get. So with guests around, the host reloads its own
                //lot from a save as well (FreeSO's "self resync") in the tick the house is built - which is before
                //the state for guests is taken - so both sides start from exactly the same thing.
                if (cmd is VMBlueprintRestoreCmd) SelfResync = true;
                //and if a guest still loses sync, do the same again and send everyone a state taken right after,
                //rather than leave them out of step until the base driver next gets round to it (up to 30 seconds)
                else if (cmd is VMRequestResyncCmd && CoopProtocol.IsGuestID(cmd.ActorUID)) RequestFreshSync();
            }

            if (cmd is VMNetBuyObjectCmd buy && CoopProtocol.IsGuestID(cmd.ActorUID) && !HostHasObject(buy.GUID))
            {
                //something from the guest's own downloads. Guests are sent the host's objects, not the other way
                //round, so it would appear on the guest's lot and nowhere else.
                return;
            }

            if (cmd is VMNetDialogResponseCmd answer && VM != null && !TakeAnswer(answer)) return;
            if (cmd is VMNetMoveObjectCmd move && IsHeld(cmd.ActorUID, move.ObjectID)) return;
            if (cmd is VMNetDeleteObjectCmd delete && IsHeld(cmd.ActorUID, delete.ObjectID)) return;

            if (cmd is VMNetChangeControlCmd control)
            {
                if (!CanTakeControl(control.ActorUID, control.TargetID)) return;
                PendingClaims[control.TargetID] = control.ActorUID;
            }

            base.SendCommand(cmd);
            //filling a room does not ask for a redraw: whoever does it gets one from their own cursor, the others do not
            if (cmd is VMNetArchitectureCmd arch && arch.Verified) ArchitecturePending = true;
        }

        /// <summary>
        /// True if this player currently controls a Sim. Players that left keep their ID on the Sim
        /// they had until someone else takes it, so only connected players count.
        /// </summary>
        public bool IsConnectedPlayer(uint id)
        {
            if (id == 0) return false;
            return (VM != null && id == VM.MyUID) || GuestIDs.Contains(id);
        }

        public bool CanTakeControl(uint actor, short targetID)
        {
            if (VM == null) return true;
            var target = VM.GetObjectById(targetID) as VMAvatar;
            if (target == null) return true; //the command rejects this itself
            if (CoopTrip.StaysHome(actor)) return false; //theirs did not come along. Whoever this is, is only passing by

            if (target.PersistID != actor && IsConnectedPlayer(target.PersistID)) return false;
            if (PendingClaims.TryGetValue(targetID, out var claimer) && claimer != actor) return false;

            foreach (var pair in LastSims)
            {
                //another player's, about to be given back to them
                if (pair.Key != actor && pair.Value == target.Object.OBJ.GUID && IsConnectedPlayer(pair.Key) && SimOf(VM, pair.Key) == null
                    && !(LastSims.TryGetValue(actor, out var own) && own == pair.Value)) return false;
            }

            if (CoopProtocol.IsGuestID(actor))
            {
                var family = VM.TS1State?.CurrentFamily;
                //any member of the family on the lot, not just its active ones: see TS1GameScreen.IsPlayable
                if (family?.FamilyGUIDs == null || !family.FamilyGUIDs.Contains(target.Object.OBJ.GUID)) return false;
            }
            return true;
        }
    }
}
