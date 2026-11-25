// New pilot adapter: only text needed by the extracted upstream core.
// This does not initialize the WPF resource system or reproduce its UI.
using System.Globalization;

namespace LogicCircuit.Properties {
    internal static class Resources {
        public static string GateAndName => "AND";
        public static string GateXorName => "XOR";
        public static string TriStateGroupName => "Tri-state group";

        public static string ReportGateName(string name, int parameterCount) =>
            string.Format(CultureInfo.InvariantCulture, "{0} ({1} inputs)", name, parameterCount);

        public static string FunctionParameter(string name, int minimumParameterCount) =>
            string.Format(CultureInfo.InvariantCulture,
                "{0} needs at least {1} input(s).", name, minimumParameterCount);

        public static string UnknownState(State state) =>
            string.Format(CultureInfo.InvariantCulture, "Unknown logic state: {0}.", (int)state);

        public static string UnknownStateCharacter(char character) =>
            string.Format(CultureInfo.InvariantCulture, "Unknown logic state character: {0}.", character);
    }
}
