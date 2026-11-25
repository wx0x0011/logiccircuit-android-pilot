// New pilot adapter over the original UI-free Probe base class.
// Stores observations without CircuitSymbol, TextBlock, or other WPF types.
using System;

namespace LogicCircuit.MobilePilot {
    public sealed class SnapshotProbe : Probe {
        public SnapshotProbe(CircuitState circuitState, int[] parameters)
            : base(circuitState, parameters) {
        }

        public int SampleCount { get; private set; }

        public override string ReportName => "Probe";

        public override bool Evaluate() {
            if (this.GetState()) {
                this.SampleCount++;
            }
            // A probe has no output nets, matching the original FunctionProbe.
            return false;
        }

        public State[] Snapshot() {
            State[] snapshot = new State[this.BitWidth];
            this.CopyTo(snapshot);
            return snapshot;
        }
    }
}
