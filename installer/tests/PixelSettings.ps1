# Run with Windows PowerShell after installer\src\build.cmd. No UI, files or game installation.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Web.Extensions
$json = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot '..\bin\Flato3DInstaller.exe')))
$setup = $assembly.GetType('Flato3D.Setup', $true)
$apply = $setup.GetMethod('ApplyPixels', [Reflection.BindingFlags]'Static,NonPublic')
$options = [Activator]::CreateInstance($assembly.GetType('Flato3D.Options', $true))
$template = "[Flat]`r`ncache_ss = 1`r`npixel_filter = 0`r`n[Display]`r`nupscale = 0`r`n"

function Get-PixelProfile([string]$flat) {
    $json.DeserializeObject($flat)
}
function Get-ProfileSuggestion($flat) {
    $game = [Activator]::CreateInstance($assembly.GetType('Flato3D.Game', $true))
    $game.Profile = $json.DeserializeObject('{"ini":{"Stereo":{"ortho_depth":-5}}}')
    $game.Profile['ini']['Flat'] = $flat
    $assembly.GetType('Flato3D.Recommend').GetMethod('For').Invoke($null, @($game, $null))
}
function Get-PixelIni($flat, [string]$text, [bool]$keep, $before = $flat) {
    $apply.Invoke($null, @($text, $options, $keep, $flat, $before))
}
$checks = 0
function Assert-Value($value, $expected, [string]$name) {
    if ($value -cne $expected) { throw "$name expected <$expected>, got <$value>" }
    $script:checks++
}

$ordinary = Get-PixelProfile '{"enable":1,"rule":"order"}'
$ortho = Get-PixelProfile '{"enable":0,"pixel_art":1}'
$scene = Get-PixelProfile '{"enable":1,"pixel_art":1,"rule":"order","scene_width":480,"scene_height":270,"cache_ss":2}'
$legacy = Get-PixelProfile '{"cache_scale":0.406,"cache_ss":4,"pixel_filter":2}'
$incomplete = Get-PixelProfile '{"pixel_art":1,"scene_width":480,"cache_ss":4}'
Assert-Value (Get-ProfileSuggestion $ordinary).Pixels.Enabled $false 'Unmarked profile'
Assert-Value (Get-PixelIni $ordinary $template $false) $template 'Unmarked settings'
$rec = Get-ProfileSuggestion $ortho
Assert-Value $rec.Ortho $true 'Z layers'
Assert-Value $rec.Pixels.Enabled $true 'Ortho smoothing'
Assert-Value $rec.Pixels.CanScale $false 'Ortho scaling unavailable'
Assert-Value $rec.Pixels.Filter 2 'Medium default'
Assert-Value (Get-ProfileSuggestion $incomplete).Pixels.CanScale $false 'Missing height'
Assert-Value (Get-ProfileSuggestion $legacy).Pixels.Scale 4 'Promoted cache'
$legacy['pixel_art'] = 0
Assert-Value (Get-ProfileSuggestion $legacy).Pixels.Scale 4 'Packed shader profile'
Assert-Value (Get-ProfileSuggestion $scene).Pixels.Scale 2 'Scene scale'
foreach ($bounds in @(@(128,96,$true), @(1280,720,$true), @(127,96,$false), @(128,95,$false),
                      @(1281,720,$false), @(1280,721,$false))) {
    $size = Get-PixelProfile '{"pixel_art":1,"rule":"order"}'
    $size['scene_width'] = $bounds[0]
    $size['scene_height'] = $bounds[1]
    Assert-Value (Get-ProfileSuggestion $size).Pixels.CanScale $bounds[2] "Scene $($bounds[0])x$($bounds[1])"
}

$new = Get-PixelIni $scene $template $false
Assert-Value ($setup::IniGet($new, 'Flat', 'pixel_filter')) '2' 'Fresh default'
Assert-Value ($setup::IniGet($new, 'Flat', 'cache_ss')) '2' 'Fresh scale'
Assert-Value ($setup::IniGet((Get-PixelIni $scene "[Flat]`n" $true), 'Flat', 'pixel_filter')) '2' 'Missing old keys'
$options.PixelFilter = 0
$options.CacheSS = 1
$off = Get-PixelIni $scene $new $true
Assert-Value $off $template 'Both disabled'
$options.PixelFilter = 3
$options.CacheSS = 4
$high = Get-PixelIni $scene $off $true
Assert-Value ($setup::IniGet($high, 'Flat', 'pixel_filter')) '3' 'High filter'
Assert-Value ($setup::IniGet($high, 'Flat', 'cache_ss')) '4' 'Manual scale'
Assert-Value ($setup::IniGet((Get-PixelIni $ortho $template $false), 'Flat', 'cache_ss')) '1' 'Unsupported scale ignored'
$options.PixelFilter = $null
$options.CacheSS = $null
Assert-Value (Get-PixelIni $scene $off $true) $off 'Keep disabled values'
Assert-Value (Get-PixelIni $scene $high $true) $high 'Keep custom values'
$rec = Get-ProfileSuggestion $scene
$rec.Pixels.ReadInstalled($high, $scene)
Assert-Value $rec.Pixels.Scale 4 'Installed scale in UI'
Assert-Value $rec.Pixels.Filter 3 'Installed filter in UI'
Assert-Value (Get-PixelIni $scene $off $true $ordinary) $new 'Adopt profile on first upgrade'
Assert-Value (Get-PixelIni $scene $high $true $ordinary) $high 'Keep non-default prior settings'
Assert-Value (Get-PixelIni $scene $off $true $scene) $off 'Keep saved Original and Off'
$manual = $setup::IniSet($off, 'Flat', 'pixel_art', '1')
Assert-Value (Get-PixelIni $scene $manual $true $null) $manual 'Keep manual opt-in with no manifest'
Assert-Value (Get-PixelIni $legacy $off $true $legacy) $off 'Keep legacy cache settings'

# Regression checks against actual profiles. Exercises the installer logic in memory only.
$profiles = $json.DeserializeObject([IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\..\data\game_profiles.json')))['games']
$targets = @('huntdown','blade-assault','the-messenger','broforce','axiom-verge','axiom-verge-2',
             'blasphemous-2','dead-cells','door-kickers-action-squad','astral-ascent','am2r',
             'intravenous-2','intravenous-2-mercenarism','technobabylon','resonance')
$tested = 0
foreach ($p in $profiles) {
    $id = $p['id']
    if ($id -notin $targets) { continue }
    $game = [Activator]::CreateInstance($assembly.GetType('Flato3D.Game', $true))
    $game.Profile = $p
    $rec = $assembly.GetType('Flato3D.Recommend').GetMethod('For').Invoke($null, @($game, $null))
    $flat = $p['ini']['Flat']
    $packed = $id -eq 'door-kickers-action-squad'
    $expectedScale = if ($packed) { 4 } elseif ($id -in @('axiom-verge','axiom-verge-2')) { 2 } else { 1 }
    Assert-Value $rec.Pixels.Enabled $true "$id smoothing"
    Assert-Value $rec.Pixels.CanScale ($expectedScale -gt 1) "$id scale control"
    Assert-Value $rec.Ortho ($id -in @('broforce','dead-cells')) "$id depth"
    $fresh = Get-PixelIni $flat $template $false
    Assert-Value ($setup::IniGet($fresh, 'Flat', 'cache_ss')) ([string]$expectedScale) "$id scale"
    Assert-Value ($setup::IniGet($fresh, 'Flat', 'pixel_filter')) '2' "$id filter"
    $before = if ($packed) { $flat } else { $ordinary }
    $previous = if ($packed) { $fresh } else { $template }
    $rec.Pixels.ReadInstalled($previous, $before)
    Assert-Value $rec.Pixels.Scale $expectedScale "$id UI upgrade scale"
    Assert-Value $rec.Pixels.Filter 2 "$id UI upgrade filter"
    Assert-Value (Get-PixelIni $flat $previous $true $before) $fresh "$id upgrade"
    Assert-Value (Get-PixelIni $flat $off $true $flat) $off "$id retain user choices"
    Write-Output "$id  $($rec.Pixels.Scale)x  filter $($rec.Pixels.Filter)  ortho $($rec.Ortho)"
    $tested++
}
Assert-Value $tested $targets.Count 'Expected profiles'
Write-Output "Pixel settings tests passed ($checks checks)."
