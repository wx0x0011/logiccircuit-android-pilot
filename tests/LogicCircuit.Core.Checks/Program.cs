// The same checks run before producing an APK on Windows, Linux or in Android Studio.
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
foreach (var suite in RegressionSuites.All) {
    try { suite.Run(); Console.WriteLine("PASS  " + suite.Name); }
    catch (Exception e) { failed++; Console.Error.WriteLine("FAIL  " + suite.Name + Environment.NewLine + e); }
}
return failed == 0 ? 0 : 1;
