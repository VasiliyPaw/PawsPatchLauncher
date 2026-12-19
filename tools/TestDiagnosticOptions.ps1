param(
    [Parameter(Mandatory=$true)][string]$WorkDirectory,
    [string]$DotnetPath='dotnet'
)
$ErrorActionPreference='Stop'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='false'
$taskRepo=Split-Path $PSScriptRoot -Parent
$taskRoot=[IO.Path]::GetFullPath($WorkDirectory)
$taskReports=Join-Path $taskRoot 'reports'
$taskArtifacts=Join-Path $taskRoot 'artifacts'
New-Item -ItemType Directory -Force -Path $taskReports | Out-Null
Push-Location $taskRepo
try {
    & $DotnetPath build tools/PreviewRenderer/PreviewRenderer.csproj -c Release -p:PawComponentsTestBuild=false -p:UseSharedCompilation=false --artifacts-path $taskArtifacts
    if($LASTEXITCODE -ne 0){throw 'Diagnostic options fixture build failed.'}
    foreach($taskLanguage in @('ru','en','uk','cs','de','fr')) {
        $taskProfile=Join-Path $taskRoot ('profiles/'+$taskLanguage)
        & $DotnetPath (Join-Path $taskArtifacts 'bin/PreviewRenderer/release/PreviewRenderer.dll') `
            (Join-Path $taskReports 'fixture.png') --smoke-test --diagnostic-options-checks `
            "--language=$taskLanguage" "--test-profile=$taskProfile"
        if($LASTEXITCODE -ne 0){throw "Diagnostic options fixture failed: $taskLanguage"}
    }
}
finally { Pop-Location }
