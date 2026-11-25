// New pilot acceptance checks, executable from both the CLI and the Android shell.
// Expected tables follow the audited upstream behavior, including its treatment of Off.
// No check is claimed to pass until Run() has actually executed in a .NET runtime.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LogicCircuit.MobilePilot {
    public readonly record struct CoreCheckResult(string Name, bool Passed, string Detail);

    public static class CoreChecks {
        private static readonly (bool A, bool B, bool Sum, bool Carry)[] HalfAdderCases = {
            (false, false, false, false),
            (false, true, true, false),
            (true, false, true, false),
            (true, true, false, true)
        };

        public static IReadOnlyList<CoreCheckResult> Run() {
            var results = new List<CoreCheckResult>();
            Check(results, "Half adder: four binary combinations", CheckHalfAdder);
            Check(results, "Half adder: 1,280 successive updates", CheckRepeatedUpdates);
            Check(results, "Upstream three-state AND/XOR semantics", CheckThreeStates);
            Check(results, "Upstream tri-state group resolution", CheckTriStateGroup);
            Check(results, "Headless probe registration and snapshots", CheckProbe);
            return results.AsReadOnly();
        }

        private static void Check(List<CoreCheckResult> results, string name, Action action) {
            try {
                action();
                results.Add(new CoreCheckResult(name, true, "All assertions passed."));
            } catch (Exception error) {
                results.Add(new CoreCheckResult(name, false,
                    error.GetType().Name + ": " + error.Message));
            }
        }

        private static void CheckHalfAdder() {
            var session = new HalfAdderSession();
            Equal(new HalfAdderOutput(false, false), session.Output, "Initial output");
            foreach (var item in HalfAdderCases) {
                Equal(new HalfAdderOutput(item.Sum, item.Carry),
                    session.SetInputs(item.A, item.B),
                    "Inputs " + Bit(item.A) + Bit(item.B));
            }
        }

        private static void CheckRepeatedUpdates() {
            var session = new HalfAdderSession();
            for (int cycle = 0; cycle < 256; cycle++) {
                foreach (var item in HalfAdderCases) {
                    Equal(new HalfAdderOutput(item.Sum, item.Carry),
                        session.SetInputs(item.A, item.B),
                        "Cycle " + cycle + ", inputs " + Bit(item.A) + Bit(item.B));
                }
                Equal(new HalfAdderOutput(false, false),
                    session.SetInputs(false, false), "Return to 00, cycle " + cycle);
            }
        }

        private static void CheckThreeStates() {
            var rig = new GateRig();
            // These expectations deliberately retain upstream behavior:
            // AND tests for any On0; XOR counts On1 inputs; Off is not a Boolean zero.
            (State A, State B, State Sum, State Carry)[] cases = {
                (State.Off, State.Off, State.On0, State.On1),
                (State.Off, State.On0, State.On0, State.On0),
                (State.Off, State.On1, State.On1, State.On1),
                (State.On0, State.Off, State.On0, State.On0),
                (State.On0, State.On0, State.On0, State.On0),
                (State.On0, State.On1, State.On1, State.On0),
                (State.On1, State.Off, State.On1, State.On1),
                (State.On1, State.On0, State.On1, State.On0),
                (State.On1, State.On1, State.On0, State.On1)
            };
            foreach (var item in cases) {
                rig.Set(item.A, item.B);
                Equal(item.Sum, rig.Circuit[2], "XOR: " + item.A + "/" + item.B);
                Equal(item.Carry, rig.Circuit[3], "AND: " + item.A + "/" + item.B);
            }
            Equal('z', CircuitFunction.ToChar(State.Off), "Off notation");
            Equal('0', CircuitFunction.ToChar(State.On0), "On0 notation");
            Equal('1', CircuitFunction.ToChar(State.On1), "On1 notation");
        }

        private static void CheckTriStateGroup() {
            var state = new CircuitState(3);
            var a = new OneBitConst(state, State.On0, 0);
            var b = new OneBitConst(state, State.On0, 1);
            _ = new FunctionTriStateGroup(state, new[] { 0, 1 }, 2);
            state.EndDefinition();
            Require(state.Evaluate(false), "Initial tri-state group did not settle.");
            (State A, State B, State Expected)[] cases = {
                (State.Off, State.Off, State.Off),
                (State.Off, State.On0, State.On0),
                (State.Off, State.On1, State.On1),
                (State.On0, State.Off, State.On0),
                (State.On0, State.On0, State.On0),
                (State.On0, State.On1, State.On0),
                (State.On1, State.Off, State.On1),
                (State.On1, State.On0, State.On0),
                (State.On1, State.On1, State.On1)
            };
            foreach (var item in cases) {
                a.SetState(item.A);
                b.SetState(item.B);
                Require(state.Evaluate(false), "Tri-state group did not settle.");
                Equal(item.Expected, state[2], "Group: " + item.A + "/" + item.B);
            }
        }

        private static void CheckProbe() {
            var rig = new GateRig();
            Require(rig.Circuit.HasProbes, "Probe was not registered.");
            Equal(1, rig.Circuit.Probes.Count(), "Probe count");
            Require(ReferenceEquals(rig.Probe, rig.Circuit.Probes.Single()),
                "Registered probe differs from the created probe.");
            Equal(2, rig.Probe.BitWidth, "Probe bit width");
            State[] initial = rig.Probe.Snapshot();
            Equal(State.On0, initial[0], "Initial probe sum");
            Equal(State.On0, initial[1], "Initial probe carry");

            int initialSamples = rig.Probe.SampleCount;
            rig.Set(State.On1, State.On0);
            State[] changed = rig.Probe.Snapshot();
            Equal(State.On1, changed[0], "Changed probe sum");
            Equal(State.On0, changed[1], "Changed probe carry");
            Require(rig.Probe.SampleCount > initialSamples, "Probe missed a propagated update.");

            int changedSamples = rig.Probe.SampleCount;
            rig.Set(State.On1, State.On0);
            Equal(changedSamples, rig.Probe.SampleCount,
                "An unchanged input must not create a changed sample");

            changed[0] = State.Off;
            Equal(State.On1, rig.Probe.Snapshot()[0],
                "A caller mutated the probe through a returned snapshot");
        }

        private static int Bit(bool value) => value ? 1 : 0;

        private static void Require(bool condition, string message) {
            if (!condition) {
                throw new InvalidOperationException(message);
            }
        }

        private static void Equal<T>(T expected, T actual, string context) {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) {
                throw new InvalidOperationException(
                    context + ": expected " + expected + ", got " + actual + ".");
            }
        }

        private sealed class GateRig {
            private readonly OneBitConst a;
            private readonly OneBitConst b;

            public GateRig() {
                this.Circuit = new CircuitState(4);
                this.a = new OneBitConst(this.Circuit, State.On0, 0);
                this.b = new OneBitConst(this.Circuit, State.On0, 1);
                FunctionXor.Create(this.Circuit, new[] { 0, 1 }, 2);
                FunctionAnd.Create(this.Circuit, new[] { 0, 1 }, 3);
                this.Probe = new SnapshotProbe(this.Circuit, new[] { 2, 3 });
                this.Circuit.EndDefinition();
                // Prime from known binary inputs before examining floating-input behavior.
                this.Set(State.On0, State.On0);
            }

            public CircuitState Circuit { get; }
            public SnapshotProbe Probe { get; }

            public void Set(State inputA, State inputB) {
                this.a.SetState(inputA);
                this.b.SetState(inputB);
                Require(this.Circuit.Evaluate(false), "Gate fixture did not settle.");
            }
        }
    }
}
