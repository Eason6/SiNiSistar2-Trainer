param([string]$PreviousExe,[switch]$KeepFixtures)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
. .\build.ps1
Add-Type -Path (Resolve-Path 'obj/inputs/loader/MelonLoader/net472/Mono.Cecil.dll')
$gameTypes = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path 'obj/inputs/interop/Il2CppSiNiSistar2.dll').Path)
try {
    $enemyIds = @($gameTypes.MainModule.GetType('Il2Cpp.EnemyID').Fields | Where-Object HasConstant | ForEach-Object Name)
    $sceneIds = @($gameTypes.MainModule.GetType('Il2Cpp.SceneID').Fields | Where-Object HasConstant | ForEach-Object Name)
    $species = @(Import-Csv 'shared/arena-species.tsv' -Encoding UTF8 -Delimiter ([char]9) -Header Key,ActorId,Scene,ObjectName,ActorType,Label)
    if (@($species.Key | Sort-Object -Unique).Count -ne $species.Count) { throw 'Duplicate arena catalog key' }
    foreach ($entry in $species) {
        if ($entry.ActorId -cnotin $enemyIds -or $entry.Scene -cnotin $sceneIds -or !$entry.ObjectName -or !$entry.ActorType -or !$entry.Label) { throw "Invalid arena catalog source for $($entry.Key)" }
    }
    $keys = @($species.Key)
    foreach ($enemyId in $enemyIds) {
        if ($enemyId -ne 'None' -and $enemyId.Substring(6) -cnotin $keys) { throw "Missing arena species $enemyId" }
    }
    Write-Host "PASS arena catalog: $($species.Count) unique choices, $($enemyIds.Count-1) enemy IDs, source scene mappings"
} finally { $gameTypes.Dispose() }
& "$PSScriptRoot\CacheChecks.ps1"
$d=(Resolve-Path obj\inputs).Path
$roslyn="$d\roslyn\tasks\net472\csc.exe"
$refs=Get-ChildItem "$d\net6ref\ref\net6.0\*.dll"|ForEach-Object {'/r:'+$_.FullName}
& $roslyn /utf8output /nologo /noconfig /nostdlib /target:exe /out:obj\RulesSimulation.dll /resource:shared\statuses.tsv,statuses.tsv $refs shared\StatusProtocol.cs plugin\StatusMod.cs plugin\PlayerTravel.cs plugin\MagicArrowLead.cs plugin\OverlaySession.cs plugin\OverlayPause.cs plugin\Arena.Combat.cs tests\RulesSimulation.cs
if($LASTEXITCODE){throw 'Could not compile rules simulation'}
& $roslyn /utf8output /nologo /target:exe /out:obj\ClientSmoke.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll tests\ClientSmoke.cs
if($LASTEXITCODE){throw 'Could not compile UI test'}
& $roslyn /utf8output /nologo /target:exe /platform:x64 /out:obj\NativeChecks.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll tests\NativeChecks.cs
if($LASTEXITCODE){throw 'Could not compile isolated native checks'}
& .\obj\NativeChecks.exe (Resolve-Path release\SiNiSistar2_Trainer.exe).Path
if($LASTEXITCODE){throw 'Isolated native controls failed'}
$dot='obj\test-runtime\dotnet.exe'
Expand-VerifiedArchive (Join-Path $d 'runtime.zip') (Join-Path (Resolve-Path obj).Path 'test-runtime')
Copy-Item "$d\loader\MelonLoader\net6\MelonLoader.runtimeconfig.json" obj\RulesSimulation.runtimeconfig.json
$simulation=(Resolve-Path obj\RulesSimulation.dll).Path
& $dot $simulation
if($LASTEXITCODE){throw 'Rules simulation failed'}
$fixture=New-Item -ItemType Directory -Force ('obj\ui-fixture-'+[Guid]::NewGuid().ToString('N'))
& "$PSScriptRoot\DirectoryChecks.ps1" -Exe (Resolve-Path release\SiNiSistar2_Trainer.exe).Path -FixtureRoot (Resolve-Path obj).Path
[IO.File]::WriteAllText((Join-Path $fixture.FullName 'readme.txt'),'SiNiSistar2 v1.3.1')
Start-Process $dot -WindowStyle Hidden -ArgumentList ('"'+$simulation+'" --serve "'+$fixture.FullName+'"')
& .\obj\ClientSmoke.exe (Resolve-Path release\SiNiSistar2_Trainer.exe).Path $fixture.FullName
if($LASTEXITCODE){throw 'WinForms/pipe simulation failed'}
& "$PSScriptRoot\InstallerChecks.ps1" -Exe (Resolve-Path release\SiNiSistar2_Trainer.exe).Path -FixtureRoot (Resolve-Path obj).Path -PreviousExe $PreviousExe -KeepFixtures:$KeepFixtures
& $roslyn /utf8output /nologo /target:exe /out:obj\OverlayFocus.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll tests\OverlayFocus.cs
if($LASTEXITCODE){throw 'Could not compile overlay focus test'}
& .\obj\OverlayFocus.exe (Resolve-Path release\SiNiSistar2_Trainer.exe).Path
if($LASTEXITCODE){throw 'Overlay focus test failed'}
