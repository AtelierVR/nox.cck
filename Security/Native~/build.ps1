param(
    [string]$Target = ''
)

$ErrorActionPreference = 'Stop'

function Get-LibraryName {
    param([string]$TargetTriple)

    if ($TargetTriple -like '*windows*') { return 'nox_passkey.dll' }
    if ($TargetTriple -like '*apple*') { return 'libnox_passkey.dylib' }
    return 'libnox_passkey.so'
}

Push-Location $PSScriptRoot

try {
    if ([string]::IsNullOrWhiteSpace($Target)) {
        $Target = (rustc -vV | Select-String -Pattern '^host:').ToString().Split(':')[1].Trim()
    }

    cargo build --release --target $Target
    cargo test --release --target $Target

    $name = Get-LibraryName $Target
    $library = Join-Path $PSScriptRoot (Join-Path "target\$Target\release" $name)

    if (-not (Test-Path $library)) {
        throw "The plugin was not produced: $library"
    }

    $outputs = @(
        (Join-Path $PSScriptRoot 'build')
        (Join-Path $PSScriptRoot (Join-Path '..\..\Plugins' (Get-PluginFolder $Target)))
    )

    foreach ($output in $outputs) {
        if (-not (Test-Path $output)) {
            New-Item -ItemType Directory -Force -Path $output | Out-Null
        }

        try {
            Copy-Item -Path $library -Destination $output -Force
            Write-Host "$name installed in $output"
        } catch {
            Write-Warning "Could not install $name in $output`: close the editor holding it, then run the script again."
        }
    }
} finally {
    Pop-Location
}
