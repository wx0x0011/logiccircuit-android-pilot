param(
    [string]$AndroidSdkDirectory = "",
    [string]$JavaSdkDirectory = "",
    [ValidateSet("host", "device")]
    [string]$VerificationTarget = "host"
)

$ErrorActionPreference = "Stop"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "Install the .NET 10 SDK first. See README.zh-CN.md."
}

Push-Location $PSScriptRoot
try {
    if ($VerificationTarget -eq "host") {
        & dotnet run --project "tests/LogicCircuit.Core.Checks/LogicCircuit.Core.Checks.csproj" -c Release
        if ($LASTEXITCODE -ne 0) { throw "Core checks failed; Android packaging stopped." }
    } else {
        Write-Output "Device verification selected. Run the full checks in the Android app after installation."
    }

    $buildArgs = @(
        "build", "src/LogicCircuit.Android/LogicCircuit.Android.csproj",
        "-c", "Debug", "-f", "net10.0-android", "-t:SignAndroidPackage"
    )
    if ($AndroidSdkDirectory) { $buildArgs += "-p:AndroidSdkDirectory=$AndroidSdkDirectory" }
    if ($JavaSdkDirectory) { $buildArgs += "-p:JavaSdkDirectory=$JavaSdkDirectory" }
    & dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "Android build/sign failed. See the preceding error." }

    $apkFiles = @(Get-ChildItem "src/LogicCircuit.Android/bin/Debug/net10.0-android/android-arm64" -File -Filter "*-Signed.apk")
    if ($apkFiles.Count -ne 1) {
        throw "Expected one signed APK; inspect src/LogicCircuit.Android/bin/Debug."
    }
    $artifactDir = Join-Path $PSScriptRoot "artifacts"
    New-Item -ItemType Directory -Path $artifactDir -Force | Out-Null
    $artifactPath = Join-Path $artifactDir "logiccircuit-android-debug.apk"
    Copy-Item -LiteralPath $apkFiles[0].FullName -Destination $artifactPath -Force
    Write-Output "Signed debug APK: $artifactPath"
} finally {
    Pop-Location
}
