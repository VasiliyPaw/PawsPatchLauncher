param(
    [Parameter(Mandatory=$true)][string]$WorkDirectory,
    [string]$DotnetPath='dotnet'
)
$ErrorActionPreference='Stop'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='false'
$taskRepo=Split-Path $PSScriptRoot -Parent
$taskRoot=[IO.Path]::GetFullPath($WorkDirectory)
$taskReports=Join-Path $taskRoot 'reports'
New-Item -ItemType Directory -Force -Path $taskReports | Out-Null
Push-Location $taskRepo
try {
    & $DotnetPath build tools/PreviewRenderer/PreviewRenderer.csproj -c Release -p:PawComponentsTestBuild=false -p:PawLegacyComponentContractTests=false -p:UseSharedCompilation=false --artifacts-path (Join-Path $taskRoot 'artifacts')
    if($LASTEXITCODE -ne 0){throw 'Production component fixture build failed.'}
    foreach($taskLanguage in @('ru','en','uk','cs','de','fr')) {
        $taskProfile=Join-Path $taskRoot ('profiles/'+$taskLanguage)
        & $DotnetPath (Join-Path $taskRoot 'artifacts/bin/PreviewRenderer/release/PreviewRenderer.dll') `
            (Join-Path $taskReports 'fixture.png') --smoke-test --help-overview "--paw-components-checks=$taskRepo" `
            "--language=$taskLanguage" "--test-profile=$taskProfile"
        if($LASTEXITCODE -ne 0){throw "Production component controls failed: $taskLanguage"}
        & $DotnetPath (Join-Path $taskRoot 'artifacts/bin/PreviewRenderer/release/PreviewRenderer.dll') `
            (Join-Path $taskReports 'fixture.png') --smoke-test --friend-configuration-card-checks `
            "--language=$taskLanguage" "--test-profile=$taskProfile"
        if($LASTEXITCODE -ne 0){throw "Player profile/configuration controls failed: $taskLanguage"}
        & $DotnetPath (Join-Path $taskRoot 'artifacts/bin/PreviewRenderer/release/PreviewRenderer.dll') `
            (Join-Path $taskReports 'fixture.png') --smoke-test "--vulkan-checks=$taskRepo" `
            "--language=$taskLanguage" "--test-profile=$taskProfile"
        if($LASTEXITCODE -ne 0){throw "Vulkan controls failed: $taskLanguage"}
    }
}
finally { Pop-Location }
