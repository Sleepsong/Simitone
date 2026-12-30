using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics;
using FSO.SimAntics.Engine;
using FSO.SimAntics.Engine.Primitives;
using FSO.SimAntics.Engine.Scopes;
using FSO.SimAntics.Model;
using FSO.SimAntics.NetPlay.Model;
using FSO.SimAntics.Primitives;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// When a player has their Sim do something with another player's Sim, that player can choose how theirs takes it.
    ///
    /// The game's own social interactions have a switch for this, left over from when it was made: before a Sim makes up
    /// their mind they run "enable social outcome choice?", and if that says yes, a "Choose Outcome" dialog (Good, Bad,
    /// Accept, Decline and so on) decides instead. Here that switch waits until the other player has chosen, and then the
    /// dialog is answered with it without being shown. If they leave it to their Sim or take too long, the switch says no
    /// and everything goes as usual.
    ///
    /// This runs in the simulation, so it only goes by what is the same for everyone in the session. What there is to
    /// remember is kept in the arguments of the script's stack frame, so it is part of the lot state sent to guests.
    /// </summary>
    public static class CoopReactions
    {
        /// <summary>The answer that leaves it to the Sim.</summary>
        public const byte LetThemDecide = 3;

        /// <summary>Whether players choose in this tick. Set for every tick by the host.</summary>
        public static bool Active;

        private const ushort Switch = 0x18D;     //global script "enable social outcome choice?"
        private const short DebugFlags = 25;     //in Global. The switch only looks at one flag in this
        private const short OutcomeChoice = 2;
        private const short Outcome = 9;         //in the attributes of a social interaction object
        private const short OtherSim = 0;        //likewise
        private const ushort DialogOpcode = 36;
        private const ushort ExpressionOpcode = 2;

        //what the arguments of the waiting stack frame are used for
        private const short Mark = 0x5243;
        private const int MarkArg = 0, TimeArg = 1, TicksArg = 2, AnswerArg = 3;

        private const int TimePerTick = 25;              //at normal speed. Less when the game runs faster
        private const int MaxTime = 10 * 30 * TimePerTick; //10 seconds
        private const int MaxTicks = 90 * 30;            //but no more than an hour and a half for the Sims

        public class Choice
        {
            public byte Answer;
            public string Text;
            public int Order;
        }

        public class Waiting
        {
            public VMAvatar From;
            public VMAvatar To;
            public string Action;
            public List<Choice> Choices;
            public float TimeLeft; //from 1 to 0
        }

        public static void Install()
        {
            VMNetCommand.CmdMap[CoopReactionCmd.Type] = typeof(CoopReactionCmd);
            VMNetCommand.ReverseMap[typeof(CoopReactionCmd)] = CoopReactionCmd.Type;
        }

        /// <summary>
        /// Runs in place of the check in the game's switch. Returns false if this is something else, or not for a player.
        /// </summary>
        public static bool Decide(VMStackFrame context, VMExpressionOperand operand, out VMPrimitiveExitCode result)
        {
            result = VMPrimitiveExitCode.GOTO_FALSE;
            if (operand.Operator != VMExpressionOperator.IsFlagSet || operand.LhsOwner != VMVariableScope.Global || operand.LhsData != DebugFlags
                || operand.RhsOwner != VMVariableScope.Literal || operand.RhsData != OutcomeChoice) return false;
            if (!context.ActionTree || context.Routine.ID != Switch || context.Args == null || context.Args.Length < 4) return false;

            var args = context.Args;
            var social = Social(context.Thread, context);
            if (args[MarkArg] != Mark)
            {
                if (!Active || social == null) return false;
                args[MarkArg] = Mark;
                args[TimeArg] = args[TicksArg] = args[AnswerArg] = 0;
                result = VMPrimitiveExitCode.CONTINUE_NEXT_TICK;
                return true;
            }

            var answer = args[AnswerArg] - 1;
            if (answer >= 0 && answer < LetThemDecide && social != null)
            {
                args[MarkArg] = 0;
                if (social.Decided != -1 && answer != 0)
                {
                    //go on as if the Sim had decided this
                    context.StackObject.SetAttribute(Outcome, social.Accepted);
                    social.Frame.InstructionPointer = (byte)social.Decided;
                    result = VMPrimitiveExitCode.GOTO_TRUE;
                    return true;
                }
                //the dialog comes right after this, and finds that it has been answered
                context.Thread.BlockingState = new VMDialogResult { Type = social.Dialog.Type, HasDisplayed = true, Responded = true, ResponseCode = (byte)answer };
                result = VMPrimitiveExitCode.GOTO_TRUE;
                return true;
            }

            args[TimeArg] += (short)System.Math.Max(1, TimePerTick / System.Math.Max(1, context.VM.SpeedMultiplier));
            args[TicksArg]++;
            if (answer >= 0 || !Active || social == null || context.Caller.GetFlag(VMEntityFlags.InteractionCanceled)
                || args[TimeArg] >= MaxTime || args[TicksArg] >= MaxTicks)
            {
                args[MarkArg] = 0;
                return true; //the Sim decides
            }
            result = VMPrimitiveExitCode.CONTINUE_NEXT_TICK;
            return true;
        }

        private class SocialInfo
        {
            public VMAvatar From;
            public VMAvatar To;
            public VMStackFrame Frame;
            public VMDialogOperand Dialog;
            public bool Third; //whether the third answer does something else than the second
            public int Decided = -1; //where the script stores what the Sim decided, if it goes on to look at that
            public short Accepted; //and what it looks for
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
            //no and cancel go on in the same place, and only some look at which of them it was
            var third = operand.Type == VMDialogType.YesNoCancel && Instruction(parent, dialog.FalsePointer) is VMInstruction no && no.Opcode == ExpressionOpcode
                && no.Operand is VMExpressionOperand which && which.LhsOwner == VMVariableScope.Temps;
            var info = new SocialInfo { From = from, To = to, Frame = parent, Dialog = operand, Third = third };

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
                info.Accepted = looks.RhsData;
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
            return sim?.Thread?.Stack.LastOrDefault(x => x.Routine?.ID == Switch && x.Args != null && x.Args.Length >= 4 && x.Args[MarkArg] == Mark);
        }

        /// <summary>
        /// What this player is asked to choose now, or with asked false, what their own Sim waits for. Null if nothing.
        /// </summary>
        public static Waiting Find(VM vm, uint player, bool asked)
        {
            if (!Active || vm == null || player == 0) return null;
            foreach (var sim in vm.Context.ObjectQueries.Avatars)
            {
                if (!asked && sim.PersistID != player) continue;
                var frame = WaitingFrame(sim);
                if (frame == null || frame.Args[AnswerArg] != 0) continue;
                var social = Social(sim.Thread, frame);
                if (social == null || (asked && social.To.PersistID != player)) continue;
                return new Waiting
                {
                    From = social.From,
                    To = social.To,
                    Action = sim.Thread.ActiveAction.Name,
                    Choices = Choices(social),
                    TimeLeft = 1 - System.Math.Max(frame.Args[TimeArg] / (float)MaxTime, frame.Args[TicksArg] / (float)MaxTicks)
                };
            }
            return null;
        }

        private static List<Choice> Choices(SocialInfo social)
        {
            var strings = social.Frame.ScopeResource.Get<STR>(301);
            var ids = new List<byte> { social.Dialog.YesStringID, social.Dialog.NoStringID };
            if (social.Dialog.Type == VMDialogType.YesNoCancel) ids.Add(social.Dialog.CancelStringID);
            var choices = ids.Select((id, i) => NewChoice((byte)i, (id == 0) ? null : strings?.GetString(id - 1))).ToList();
            if (choices.Count == 3 && !social.Third)
            {
                //one choice, by the name that says most
                if (choices[2].Order != 1 && choices[1].Order == 1)
                {
                    choices[1].Text = choices[2].Text;
                    choices[1].Order = choices[2].Order;
                }
                choices.RemoveAt(2);
            }
            choices = choices.OrderBy(x => x.Order).ToList();
            if (choices.Count == 2 && choices[0].Order == 1) choices[0].Text = "Accept"; //nothing better to choose
            return choices;
        }

        private static Choice NewChoice(byte answer, string text)
        {
            var choice = new Choice { Answer = answer, Text = text, Order = 2 };
            //the game's words were not meant for players
            switch (text)
            {
                case "Accept": choice.Order = 0; break;
                case "Good": choice.Order = 0; choice.Text = "Take it well"; break;
                case "Middle": choice.Order = 1; choice.Text = "So-so"; break;
                case "Bad": choice.Order = 3; choice.Text = "Take it badly"; break;
                case "Decline": choice.Order = 3; break;
                case null:
                case "": choice.Text = new[] { "Yes", "No", "Neither" }[answer]; break;
            }
            return choice;
        }

        /// <summary>The player of one Sim has chosen how they take what the other one does.</summary>
        public static bool Answer(VM vm, VMAvatar to, short fromID, byte answer)
        {
            if (to == null || answer > LetThemDecide) return false;
            var from = vm.GetObjectById(fromID);
            var frame = WaitingFrame(from);
            if (frame == null || frame.Args[AnswerArg] != 0) return false;
            var social = Social(from.Thread, frame);
            if (social == null || social.To != to || (answer == 2 && !social.Third)) return false;
            frame.Args[AnswerArg] = (short)(answer + 1);
            return true;
        }
    }

    /// <summary>A player's choice, see <see cref="CoopReactions"/>. The actor is their Sim.</summary>
    public class CoopReactionCmd : VMNetCommandBodyAbstract
    {
        public const VMCommandType Type = (VMCommandType)200; //well past the engine's own

        public short From;
        public byte Answer;

        public override bool Execute(VM vm, VMAvatar caller)
        {
            return CoopReactions.Answer(vm, caller, From, Answer);
        }

        public override void SerializeInto(BinaryWriter writer)
        {
            base.SerializeInto(writer);
            writer.Write(From);
            writer.Write(Answer);
        }

        public override void Deserialize(BinaryReader reader)
        {
            base.Deserialize(reader);
            From = reader.ReadInt16();
            Answer = reader.ReadByte();
        }
    }
}
