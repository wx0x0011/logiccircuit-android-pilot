// Derived from LogicCircuit.org (Copyright 2026), Apache-2.0.
// Upstream: https://github.com/eugenelepekhin/LogicCircuit/blob/aec3418df0e5028ce9cb8fd947f2d21a3b058a5f/Sources/LogicCircuit/Function/State.cs
// Pilot changes: Added provenance header; normalized UTF-8 BOM and line endings. Algorithm unchanged.

namespace LogicCircuit {
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Microsoft.Design", "CA1028:EnumStorageShouldBeInt32")]
	public enum State : byte {
		Off,
		On0,
		On1
	}
}
