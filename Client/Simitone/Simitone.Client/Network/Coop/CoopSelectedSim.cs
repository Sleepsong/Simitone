using FSO.SimAntics;
using FSO.SimAntics.Engine;
using FSO.SimAntics.Engine.Primitives;
using FSO.SimAntics.Engine.Scopes;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// The game knows one selected Sim (game global 3), and its scripts ask "am I the selected Sim?" to tell whoever is
    /// being played from everyone else: only that Sim can shop or pays on a community lot, and every other one goes home
    /// from Downtown when it feels like it. In co-op each player has a Sim, so the answer is yes for all of those.
    ///
    /// This runs in the simulation, so it only goes by what is the same for everyone in the session.
    /// </summary>
    public class CoopSelectedSim : VMExpression
    {
        private const short SelectedSim = 3; //in Global
        private const short ObjectID = 11;   //in MyObject

        /// <summary>Puts this in place of the engine's own expressions. To be called once those are set up.</summary>
        public static void Install()
        {
            CoopReactions.Install();
            VMContext.AddPrimitive(new VMPrimitiveRegistration(new CoopSelectedSim())
            {
                Opcode = 2,
                Name = "expression",
                OperandModel = typeof(VMExpressionOperand)
            });
        }

        public override VMPrimitiveExitCode Execute(VMStackFrame context, VMPrimitiveOperand args)
        {
            var operand = (VMExpressionOperand)args;
            if (CoopReactions.Decide(context, operand, out var reaction)) return reaction;
            if ((operand.Operator == VMExpressionOperator.Equals || operand.Operator == VMExpressionOperator.NotEqualTo) && AsksIfSelected(operand)
                && CoopManager.InSession && context.VM.TS1 && context.Caller is VMAvatar sim && (sim.PersistID == CoopProtocol.HostPlayerID || CoopProtocol.IsGuestID(sim.PersistID)))
            {
                return (operand.Operator == VMExpressionOperator.Equals) ? VMPrimitiveExitCode.GOTO_TRUE : VMPrimitiveExitCode.GOTO_FALSE;
            }
            return base.Execute(context, args);
        }

        private static bool AsksIfSelected(VMExpressionOperand x)
        {
            return (x.LhsOwner == VMVariableScope.Global && x.LhsData == SelectedSim && x.RhsOwner == VMVariableScope.MyObject && x.RhsData == ObjectID)
                || (x.RhsOwner == VMVariableScope.Global && x.RhsData == SelectedSim && x.LhsOwner == VMVariableScope.MyObject && x.LhsData == ObjectID);
        }
    }
}
