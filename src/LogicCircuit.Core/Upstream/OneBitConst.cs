// Derived from LogicCircuit.org (Copyright 2026), Apache-2.0.
// Upstream: https://github.com/eugenelepekhin/LogicCircuit/blob/aec3418df0e5028ce9cb8fd947f2d21a3b058a5f/Sources/LogicCircuit/Function/OneBitConst.cs
// Pilot changes: Added provenance header; normalized UTF-8 BOM and line endings. Algorithm unchanged.

using System;

namespace LogicCircuit {
	public class OneBitConst : CircuitFunction {
		private State state;
		public State State { get { return this.state; } }
		public void SetState(State newState) {
			if(this.state != newState) {
				this.state = newState;
				this.CircuitState.MarkUpdated(this);
			}
		}

		public OneBitConst(CircuitState circuitState, State state, int result) : base(circuitState, null, new int[] { result }) {
			this.state = state;
		}
		public override bool Evaluate() {
			return this.SetResult0(this.state);
		}

		public override string ReportName { get { throw new InvalidOperationException(); } }
	}
}
