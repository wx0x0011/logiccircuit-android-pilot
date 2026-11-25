// New pilot console entry point. No third-party test framework is required.
using LogicCircuit.MobilePilot;

var results = CoreChecks.Run();
foreach (var result in results) {
    Console.WriteLine(
        "{0}  {1}: {2}",
        result.Passed ? "PASS" : "FAIL",
        result.Name,
        result.Detail);
}

int failed = results.Count(result => !result.Passed);
Console.WriteLine("{0}/{1} checks passed.", results.Count - failed, results.Count);
return failed == 0 ? 0 : 1;
