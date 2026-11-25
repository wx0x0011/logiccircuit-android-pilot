// Derived from LogicCircuit.org (Copyright 2026), Apache-2.0.
// Upstream: https://github.com/eugenelepekhin/LogicCircuit/blob/aec3418df0e5028ce9cb8fd947f2d21a3b058a5f/Sources/LogicCircuit/Function/FunctionTriStateGroup.cs
// Pilot changes: Added provenance header; normalized UTF-8 BOM and line endings. Algorithm unchanged.

using System;
using System.Diagnostics.CodeAnalysis;

namespace LogicCircuit {
	[SuppressMessage("Microsoft.Naming", "CA1702:CompoundWordsShouldBeCasedCorrectly", MessageId = "TriState")]
	public class FunctionTriStateGroup : CircuitFunction {
		public FunctionTriStateGroup(CircuitState circuitState, int[] parameter, int result) : base(circuitState, parameter, result) {
		}
		public override bool Evaluate() {
			return this.SetResult0(this.TriStateGroup());
		}

		public override string ReportName { get { return Properties.Resources.TriStateGroupName; } }
	}
}
