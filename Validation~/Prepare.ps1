param([string]$Andc = "$PSScriptRoot/../../../TNMC")
$ErrorActionPreference = 'Stop'
$fixtures = New-Item -Type Directory -Force "$PSScriptRoot/Assets/Fixtures"
$lights = "$Andc/Validation~/Assets/Generated/Lights.andc"
if (Test-Path -LiteralPath $lights) {
    Copy-Item -LiteralPath $lights -Destination $fixtures.FullName
}
foreach ($path in 'Generated/Linear128.andc', 'Generated/Budget128.andc', 'Fixtures/Rig.fbx', 'Fixtures/Rig.fbx.meta') {
    Copy-Item -LiteralPath "$Andc/Validation~/Assets/$path" -Destination $fixtures.FullName
}
Copy-Item -LiteralPath "$Andc/Validation~/Results/holdout.andcposes" -Destination $fixtures.FullName
