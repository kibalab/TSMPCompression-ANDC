param(
    [Parameter(Mandatory=$true)][string]$Project,
    [Parameter(Mandatory=$true)][string]$Template
)
$ErrorActionPreference = 'Stop'
if (Test-Path $Project) { throw 'Choose an empty, new validation project path.' }
$Project = (New-Item -Type Directory -Path $Project).FullName
Copy-Item -LiteralPath "$Template/ProjectSettings" -Destination $Project -Recurse
$settings = Join-Path $Project 'ProjectSettings/ProjectSettings.asset'
$player = [IO.File]::ReadAllText($settings)
[IO.File]::WriteAllText($settings, $player.Replace('activeInputHandler: 0','activeInputHandler: 2'))
New-Item -Type Directory "$Project/Packages" | Out-Null
New-Item -Type Directory "$Project/Assets" | Out-Null
$manifest = Get-Content -Raw "$Template/Packages/manifest.json" | ConvertFrom-Json
$native = Get-Content -Raw "$PSScriptRoot/Packages/manifest.json" | ConvertFrom-Json
foreach ($pair in $native.dependencies.psobject.Properties) {
    if (!$pair.Name.StartsWith("com.kibalab.")) { continue }
    $path = (Resolve-Path "$PSScriptRoot/Packages/$($pair.Value.Substring(5))").Path.Replace('\','/')
    $manifest.dependencies | Add-Member -MemberType NoteProperty -Name $pair.Name -Value "file:$path" -Force
}
foreach ($pkg in 'com.vrchat.base','com.vrchat.worlds') {
    $path = (Resolve-Path "$Template/Packages/$pkg").Path.Replace('\','/')
    $manifest.dependencies | Add-Member -MemberType NoteProperty -Name $pkg -Value "file:$path" -Force
}
$manifest | ConvertTo-Json -Depth 12 | Set-Content -Encoding UTF8 "$Project/Packages/manifest.json"
foreach ($name in 'ProbeSkin*','Frame0','Frame1') {
    Copy-Item "$PSScriptRoot/Assets/Fixtures/$name.asset*" "$Project/Assets"
}
Copy-Item "$PSScriptRoot/VRC/*" "$Project/Assets" -Recurse
Copy-Item "$PSScriptRoot/Assets/FieldProbe.shader*" "$Project/Assets"
Copy-Item "$PSScriptRoot/Assets/Fixtures/Frame?.json" "$Project/Assets"
