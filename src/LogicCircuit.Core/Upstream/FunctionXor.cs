// Derived from LogicCircuit.org (Copyright 2026), Apache-2.0.
// Upstream: https://github.com/eugenelepekhin/LogicCircuit/blob/aec3418df0e5028ce9cb8fd947f2d21a3b058a5f/Sources/LogicCircuit/Function/FunctionXor.cs
// Pilot changes: Added provenance header; normalized UTF-8 BOM and line endings. Algorithm unchanged.

using System;

namespace LogicCircuit {
	public abstract class FunctionXor : CircuitFunction {
		public static FunctionXor Create(CircuitState circuitState, int[] parameter, int result) {
			return new FunctionXorCommon(circuitState, parameter, result);
		}

		protected FunctionXor(CircuitState circuitState, int[] parameter, int result) : base(circuitState, parameter, result) {}

		public override string ReportName { get { return Properties.Resources.ReportGateName(Properties.Resources.GateXorName, this.ParameterCount); } }

		private sealed class FunctionXorCommon : FunctionXor {
			public FunctionXorCommon(CircuitState circuitState, int[] parameter, int result) : base(circuitState, parameter, result) {}

			public override bool Evaluate() {
				return this.SetResult0(CircuitFunction.FromBool((this.Count(State.On1) & 1) == 1));
			}
		}
	}
}
