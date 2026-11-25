// New pilot facade. Computation uses the extracted upstream gate and propagation code.
// This fixed circuit is a validation fixture, not a circuit editor or project importer.
using System;

namespace LogicCircuit.MobilePilot {
    public readonly record struct HalfAdderOutput(bool Sum, bool Carry);

    /// <summary>
    /// A fixed XOR + AND half adder. Call its methods from one thread.
    /// Simulation runs locally and synchronously; this class supplies no wall-clock timer.
    /// </summary>
    public sealed class HalfAdderSession {
        private readonly CircuitState state;
        private readonly OneBitConst inputA;
        private readonly OneBitConst inputB;

        public HalfAdderSession() {
            this.state = new CircuitState(4);
            this.inputA = new OneBitConst(this.state, State.On0, 0);
            this.inputB = new OneBitConst(this.state, State.On0, 1);
            FunctionXor.Create(this.state, new[] { 0, 1 }, 2);
            FunctionAnd.Create(this.state, new[] { 0, 1 }, 3);
            this.state.EndDefinition();
            this.Output = this.SetInputs(false, false);
        }

        public HalfAdderOutput Output { get; private set; }

        public HalfAdderOutput SetInputs(bool a, bool b) {
            this.inputA.SetState(CircuitFunction.FromBool(a));
            this.inputB.SetState(CircuitFunction.FromBool(b));
            if (!this.state.Evaluate(false)) {
                throw new InvalidOperationException("The half-adder circuit did not settle.");
            }
            this.Output = new HalfAdderOutput(
                ReadBinary(this.state[2]), ReadBinary(this.state[3]));
            return this.Output;
        }

        private static bool ReadBinary(State value) => value switch {
            State.On0 => false,
            State.On1 => true,
            _ => throw new InvalidOperationException("A binary half-adder output is floating.")
        };
    }
}
