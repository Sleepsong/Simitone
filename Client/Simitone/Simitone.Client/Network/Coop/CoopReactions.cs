using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics;
using FSO.SimAntics.Engine;
using FSO.SimAntics.Engine.Primitives;
using FSO.SimAntics.Engine.Scopes;
using FSO.SimAntics.Model;
using FSO.SimAntics.Primitives;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// When a player has their Sim do something with another player's Sim, that player can choose how theirs takes it.
    ///
    /// The game's own social interactions have a switch for this, left over from when it was made: before a Sim makes up
    /// their mind they run "enable social outcome choice?", and if that says yes, a "Choose Outcome" dialog (Good, Bad,
    /// Accept, Decline and so on) decides instead. Here that switch waits until the other player has chosen, and then the
    /// dialog is answered with it without being shown. If they take too long, the switch says no and the Sim decides.
    ///
    /// Players choose as in FreeSO: a happy and a sad face under the interaction in their Sim's queue. The engine has the
    /// answer to that in the queued action, and a command to give it.
    ///
    /// This runs in the simulation, so it only goes by what is the same for everyone in the session. What there is to
    /// remember is kept in the arguments of the script's stack frame, so it is part of the lot state sent to guests.
    /// </summary>
    public static class CoopReactions
    {
        //in VMQueuedAction.InteractionResult
        private const sbyte NotAsked = -1, Asked = 0, Declined = 1, Accepted = 2, TooLate = 3;

        /// <summary>Whether players choose in this tick. Set for every tick by the host.</summary>
        public static bool Active;

        private const ushort Switch = 0x18D;     //global script "enable social outcome choice?"
        private const short DebugFlags = 25;     //in Global. The switch only looks at one flag in this
        private const short OutcomeChoice = 2;
        private const short Outcome = 9;         //in the attributes of a social interaction object
        private const short OtherSim = 0;        //likewise
        private const short PersonA = 6;         //likewise, the one who started it
        private const ushort DialogOpcode = 36;
        private const ushort ExpressionOpcode = 2;

        //what the arguments of the waiting stack frame are used for
        private const short Mark = 0x5243;
        private const int ArgCount = 3, MarkArg = 0, TimeArg = 1, TicksArg = 2;

        private const int TimePerTick = 25;              //at normal speed. Less when the game runs faster
        private const int MaxTime = 10 * 30 * TimePerTick; //10 seconds
        private const int MaxTicks = 90 * 30;            //but no more than an hour and a half for the Sims

        public class Waiting
        {
            public VMAvatar From;
            public VMAvatar To;
            public VMQueuedAction Action; //in the queue of the Sim it is done to
        }

        /// <summary>
        /// Runs in place of the check in the game's switch. Returns false if this is something else, or not for a player.
        /// </summary>
        public static bool Decide(VMStackFrame context, VMExpressionOperand operand, out VMPrimitiveExitCode result)
        {
            result = VMPrimitiveExitCode.GOTO_FALSE;
            if (operand.Operator != VMExpressionOperator.IsFlagSet || operand.LhsOwner != VMVariableScope.Global || operand.LhsData != DebugFlags
                || operand.RhsOwner != VMVariableScope.Literal || operand.RhsData != OutcomeChoice) return false;
            if (!context.ActionTree || context.Routine.ID != Switch || context.Args == null || context.Args.Length < ArgCount) return false;

            var args = context.Args;
            var social = Social(context.Thread, context);
            if (args[MarkArg] != Mark)
            {
                if (!Active || social == null) return false;
                args[MarkArg] = Mark;
                args[TimeArg] = args[TicksArg] = 0;
                social.Action.InteractionResult = Asked;
                result = VMPrimitiveExitCode.CONTINUE_NEXT_TICK;
                return true;
            }

            var chosen = social?.Action.InteractionResult ?? NotAsked;
            if (chosen == Accepted || chosen == Declined)
            {
                args[MarkArg] = 0;
                var answer = Answer(social, chosen == Accepted);
                if (social.Decided != -1 && answer != 0)
                {
                    //go on as if the Sim had decided this
                    context.StackObject.SetAttribute(Outcome, social.DecidedYes);
                    social.Frame.InstructionPointer = (byte)social.Decided;
                    result = VMPrimitiveExitCode.GOTO_TRUE;
                    return true;
                }
                //the dialog comes right after this, and finds that it has been answered
                context.Thread.BlockingState = new VMDialogResult { Type = social.Dialog.Type, HasDisplayed = true, Responded = true, ResponseCode = answer };
                result = VMPrimitiveExitCode.GOTO_TRUE;
                return true;
            }

            args[TimeArg] += (short)System.Math.Max(1, TimePerTick / System.Math.Max(1, context.VM.SpeedMultiplier));
            args[TicksArg]++;
            if (!Active || social == null || context.Caller.GetFlag(VMEntityFlags.InteractionCanceled)
                || args[TimeArg] >= MaxTime || args[TicksArg] >= MaxTicks)
            {
                args[MarkArg] = 0;
                if (social != null) social.Action.InteractionResult = TooLate;
                return true; //the Sim decides
            }
            result = VMPrimitiveExitCode.CONTINUE_NEXT_TICK;
            return true;
        }

        private class SocialInfo
        {
            public VMAvatar From;
            public VMAvatar To;
            public VMQueuedAction Action;
            public VMStackFrame Frame;
            public VMDialogOperand Dialog;
            public bool Third; //whether the third answer does something else than the second
            public int Decided = -1; //where the script stores what the Sim decided, if it goes on to look at that
            public short DecidedYes; //and what it looks for
        }

        /// <summary>
        /// The social interaction that this run of the switch is for, if it is one that a player started with the Sim of
        /// another player. Otherwise null.
        /// </summary>
        private static SocialInfo Social(VMThread thread, VMStackFrame frame)
        {
            var index = thread.Stack.IndexOf(frame);
            if (index < 1) return null;
            var parent = thread.Stack[index - 1];
            if (!(frame.Caller is VMAvatar from) || !IsPlayed(from) || thread.ActiveAction?.Flags.HasFlag(TTABFlags.FSOUserStarted) != true) return null;

            //other things use the switch too. In a social interaction, yes leads to a dialog, and that to the outcome
            var dialog = Instruction(parent, parent.GetCurrentInstruction().TruePointer);
            if (dialog == null || dialog.Opcode != DialogOpcode || !(dialog.Operand is VMDialogOperand operand)
                || (operand.Type != VMDialogType.YesNo && operand.Type != VMDialogType.YesNoCancel)) return null;
            var yes = Instruction(parent, dialog.TruePointer);
            if (yes == null || yes.Opcode != ExpressionOpcode || !(yes.Operand is VMExpressionOperand set) || set.Operator != VMExpressionOperator.Assign
                || set.LhsOwner != VMVariableScope.StackObjectAttributes || set.LhsData != Outcome) return null;

            var to = thread.Context.VM.GetObjectById(frame.StackObject?.GetAttribute(OtherSim) ?? 0) as VMAvatar;
            if (to == null || to == from || to.Dead || !IsPlayed(to)) return null;
            var action = to.Thread?.Queue.LastOrDefault(x => x.Callee == frame.StackObject);
            if (action == null) return null;
            //no and cancel go on in the same place, and only some look at which of them it was
            var third = operand.Type == VMDialogType.YesNoCancel && Instruction(parent, dialog.FalsePointer) is VMInstruction no && no.Opcode == ExpressionOpcode
                && no.Operand is VMExpressionOperand which && which.LhsOwner == VMVariableScope.Temps;
            var info = new SocialInfo { From = from, To = to, Action = action, Frame = parent, Dialog = operand, Third = third };

            //a kiss that went well can lead to a baby, but only when the Sim decided: the dialog comes out past that. These
            //scripts call the decision, store it as the outcome, and see if that is the one that means yes.
            var decision = Instruction(parent, parent.GetCurrentInstruction().FalsePointer);
            var store = (decision != null && decision.Opcode >= 256) ? Instruction(parent, decision.TruePointer) : null;
            var look = (store != null && store.Opcode == ExpressionOpcode) ? Instruction(parent, store.TruePointer) : null;
            if (look != null && look.Opcode == ExpressionOpcode && store.Operand is VMExpressionOperand stores && look.Operand is VMExpressionOperand looks
                && stores.Operator == VMExpressionOperator.Assign && stores.LhsOwner == VMVariableScope.StackObjectAttributes && stores.LhsData == Outcome && stores.RhsOwner == VMVariableScope.Temps
                && looks.Operator == VMExpressionOperator.Equals && looks.LhsOwner == VMVariableScope.StackObjectAttributes && looks.LhsData == Outcome && looks.RhsOwner == VMVariableScope.Literal
                && set.RhsOwner == VMVariableScope.Literal && set.RhsData != looks.RhsData)
            {
                info.Decided = decision.TruePointer;
                info.DecidedYes = looks.RhsData;
                info.Third = false; //what the Sim could not have decided
            }
            return info;
        }

        private static VMInstruction Instruction(VMStackFrame frame, byte index)
        {
            var all = frame.Routine.Instructions;
            return (index < all.Length) ? all[index] : null;
        }

        private static bool IsPlayed(VMAvatar sim)
        {
            return sim.PersistID == CoopProtocol.HostPlayerID || CoopProtocol.IsGuestID(sim.PersistID);
        }

        private static VMStackFrame WaitingFrame(VMEntity sim)
        {
            return sim?.Thread?.Stack.LastOrDefault(x => x.Routine?.ID == Switch && x.Args != null && x.Args.Length >= ArgCount && x.Args[MarkArg] == Mark);
        }

        /// <summary>What the Sim of this player is waiting to hear from another one. Null if nothing.</summary>
        public static Waiting Find(VM vm, uint player)
        {
            if (!Active || vm == null || player == 0) return null;
            foreach (var sim in vm.Context.ObjectQueries.Avatars)
            {
                var frame = (sim.PersistID == player) ? WaitingFrame(sim) : null;
                var social = (frame == null) ? null : Social(sim.Thread, frame);
                if (social != null) return new Waiting { From = social.From, To = social.To, Action = social.Action };
            }
            return null;
        }

        /// <summary>
        /// Which faces to show under an action in a Sim's queue: 0 for both, to choose from, 1 if this was declined, 2 if
        /// accepted, 3 if it is too late to choose, and -1 for none. The engine marks more actions as asking than do.
        /// </summary>
        public static sbyte Faces(VMEntity sim, VMQueuedAction action)
        {
            if (!Active || action.InteractionResult != Asked) return Active ? action.InteractionResult : NotAsked;
            var from = sim.Thread.Context.VM.GetObjectById((action.Callee as VMGameObject)?.GetAttribute(PersonA) ?? 0);
            var frame = WaitingFrame(from);
            return (frame != null && Social(from.Thread, frame)?.Action == action) ? Asked : NotAsked;
        }

        /// <summary>Which button of the game's dialog is the best (or worst) way to take it.</summary>
        private static byte Answer(SocialInfo social, bool best)
        {
            var strings = social.Frame.ScopeResource.Get<STR>(301);
            var ids = new List<byte> { social.Dialog.YesStringID, social.Dialog.NoStringID };
            if (social.Third) ids.Add(social.Dialog.CancelStringID);
            var ranks = ids.Select(id => (id == 0) ? 1 : Rank(strings?.GetString(id - 1))).ToList();
            //without words to go by, the first is yes and the last is no
            return (byte)(best ? ranks.IndexOf(ranks.Min()) : ranks.LastIndexOf(ranks.Max()));
        }

        private static int Rank(string text)
        {
            switch (text)
            {
                case "Accept":
                case "Good": return 0;
                case "Decline":
                case "Bad": return 2;
                default: return 1;
            }
        }
    }
}
