param(
    [string]$AndroidSdkDirectory = "",
    [string]$JavaSdkDirectory = ""
)

$ErrorActionPreference = "Stop"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "Install the .NET 10 SDK first. See README.zh-CN.md."
}

Push-Location $PSScriptRoot
try {
    # Run the actual extracted C# engine before packaging Android.
    & dotnet run --project "tests/LogicCircuit.Core.Checks/LogicCircuit.Core.Checks.csproj" -c Release
    if ($LASTEXITCODE -ne 0) { throw "Core checks failed; Android packaging stopped." }

    $buildArgs = @(
        "build", "src/LogicCircuit.Android/LogicCircuit.Android.csproj",
        "-c", "Debug", "-f", "net10.0-android", "-t:SignAndroidPackage"
    )
    if ($AndroidSdkDirectory) { $buildArgs += "-p:AndroidSdkDirectory=$AndroidSdkDirectory" }
    if ($JavaSdkDirectory) { $buildArgs += "-p:JavaSdkDirectory=$JavaSdkDirectory" }
    & dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "Android build/sign failed. See the preceding error." }

    $apkFiles = @(Get-ChildItem "src/LogicCircuit.Android/bin/Debug" -Recurse -File -Filter "*-Signed.apk")
    if ($apkFiles.Count -ne 1) {
        throw "Expected one signed APK; inspect src/LogicCircuit.Android/bin/Debug."
    }
    $artifactDir = Join-Path $PSScriptRoot "artifacts"
    New-Item -ItemType Directory -Path $artifactDir -Force | Out-Null
    $artifactPath = Join-Path $artifactDir "logiccircuit-core-pilot-debug.apk"
    Copy-Item -LiteralPath $apkFiles[0].FullName -Destination $artifactPath -Force
    Write-Output "Signed debug APK: $artifactPath"
    Write-Output "This verifies the built-in half adder; the full editor has not been ported."
} finally {
    Pop-Location
}
