param([Parameter(Mandatory)][string]$Exe,[Parameter(Mandatory)][string]$FixtureRoot,[string]$PreviousExe,[switch]$KeepFixtures)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $FixtureRoot).Path
$run=Join-Path $root ('installer-test-'+[Guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $run
$dir=(New-Item -ItemType Directory -Path (Join-Path $run 'conflict')).FullName
$app=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
if($app.GetManifestResourceNames() -contains 'unity.zip'){throw 'Public build contains the Unity runtime archive'}
$managed=(Resolve-Path -LiteralPath "$PSScriptRoot\..\obj\inputs\unity-2022.3.62.zip").Path
$method=$app.GetType('SiNiSistar2Trainer.StatusInstaller').GetMethod('InstallChecked',[Reflection.BindingFlags]'Static,NonPublic')
$gameRunning=[Func[bool]]{ $false }
function New-TestPlayer([string]$version) {
    $path=Join-Path $run "Unity-$version"
    [IO.File]::WriteAllText("$path.cs",('[assembly:System.Reflection.AssemblyFileVersion("'+$version+'")] public class Player {}'))
    & "$PSScriptRoot\..\obj\inputs\roslyn\tasks\net472\csc.exe" /nologo /target:library "/out:$path.dll" "$path.cs"
    if($LASTEXITCODE){throw 'Failed to create Unity version fixture'}
    return "$path.dll"
}
$player=New-TestPlayer '2022.3.62.0'
$other=New-TestPlayer '2022.3.51.0'
$generator='MelonLoader\Dependencies\Il2CppAssemblyGenerator'
$config='UserData\Loader.cfg'
function Confirm-Offline([string]$path){
    $files=@{
        'Cpp2IL\Cpp2IL.exe'='663FB432433B4371FD1EE0EBC321A8FFF2A9AAC5AC4230C843F9E03DDEE4E04C'
        'Cpp2IL\Plugins\Cpp2IL.Plugin.StrippedCodeRegSupport.dll'='2CC4F8C66541F18B4DAED5410149EE7859C3190454D30BDA5CCD0895D2989EE6'
        'UnityDependencies_2022.3.62.zip'='E56A9F20544D4B79560DA04BF7745377EC52A3406A62F744B3B41E256E34CAA6'
    }
    foreach($file in $files.Keys) {
        if(!(Test-Path -LiteralPath "$path\$generator\$file" -PathType Leaf) -or (Get-FileHash -LiteralPath "$path\$generator\$file").Hash -ne $files[$file]){throw "Missing or altered offline component: $file"}
    }
    if(!(Test-Path -LiteralPath "$path\SanctumTrainer\licenses\Cpp2IL-MIT.txt")){throw 'No Cpp2IL license'}
    if([IO.File]::ReadAllText("$path\$config") -notmatch '(?m)^force_offline_generation\s*=\s*true\b'){throw 'Offline generation is not enabled'}
}
function Verify-Refusal($why){
    try{$null=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))}catch{
        $m=$_.Exception.GetBaseException().Message
        if($m.Contains($why)){return}
        throw "Unexpected refusal: $m"
    }
    throw "Expected refusal: $why"
}
Verify-Refusal 'SiNiSistar2.exe'
New-Item -ItemType Directory -Force "$dir\SiNiSistar2_Data" | Out-Null
foreach($name in 'SiNiSistar2.exe','GameAssembly.dll','build_info.txt'){[IO.File]::WriteAllText("$dir\$name",'fixture')}
Copy-Item -LiteralPath $player -Destination "$dir\UnityPlayer.dll"
$gameRunning=[Func[bool]]{ $true }
Verify-Refusal '游戏仍在运行'
$gameRunning=[Func[bool]]{ $false }
[IO.File]::WriteAllText("$dir\version.dll",'existing foreign file')
Verify-Refusal '版本冲突'
if([IO.File]::ReadAllText("$dir\version.dll") -ne 'existing foreign file' -or (Test-Path "$dir\SanctumTrainer") -or (Test-Path "$dir\dotnet") -or (Test-Path "$dir\$config")){throw 'Conflict wrote files'}
$dir=Join-Path $run 'partial'
New-Item -ItemType Directory -Force "$dir\SiNiSistar2_Data","$dir\dotnet" | Out-Null
foreach($name in 'SiNiSistar2.exe','GameAssembly.dll','build_info.txt'){[IO.File]::WriteAllText("$dir\$name",'fixture')}
Copy-Item -LiteralPath $player -Destination "$dir\UnityPlayer.dll"
Add-Type -AssemblyName System.IO.Compression
$damaged=[IO.File]::ReadAllBytes($managed)
$damaged[0]=$damaged[0] -bxor 1
[IO.File]::WriteAllBytes("$dir\Managed.zip",$damaged)
Verify-Refusal 'SHA-256'
if((Test-Path "$dir\SanctumTrainer") -or (Test-Path "$dir\version.dll") -or (Test-Path "$dir\MelonLoader") -or (Test-Path "$dir\$config")){throw 'Bad archive caused a partial install'}
Copy-Item -LiteralPath $managed -Destination "$dir\Managed.zip"
Write-Host 'PASS public build excludes Unity archive and rejects same-size damaged sidecar before writing'
$z=New-Object IO.Compression.ZipArchive($app.GetManifestResourceStream('runtime.zip'),[IO.Compression.ZipArchiveMode]::Read)
$s=$z.GetEntry('LICENSE.txt').Open();$out=[IO.File]::Create("$dir\dotnet\LICENSE.txt")
try{$s.CopyTo($out)}finally{$out.Dispose();$s.Dispose();$z.Dispose()}
$a=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))
[IO.File]::WriteAllBytes("$dir\Managed.zip",$damaged)
$b=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))
Confirm-Offline $dir
if($a -notmatch '新增 399 .+复用 1 ' -or $b -notmatch '新增 0 .+复用 400 '){throw "Unexpected retry: $a / $b"}
if ($PreviousExe) {
    # Run the previous installer itself so none of the new dependencies are
    # present when the upgrade begins.
    $old=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $PreviousExe).Path))
    $dir=Join-Path $run 'upgrade'
    $null=New-Item -ItemType Directory -Path "$dir\SiNiSistar2_Data","$dir\UserData"
    foreach($name in 'SiNiSistar2.exe','GameAssembly.dll','build_info.txt'){[IO.File]::WriteAllText("$dir\$name",'fixture')}
    Copy-Item -LiteralPath $player -Destination "$dir\UnityPlayer.dll"
    $oldInstall=$old.GetType('SiNiSistar2Trainer.StatusInstaller').GetMethod('InstallChecked',[Reflection.BindingFlags]'Static,NonPublic')
    $null=$oldInstall.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))
    $cfg="[loader]`r`ndebug_mode = true`r`n[unityengine]`r`nforce_offline_generation = false # keep`r`nforce_generator_regex = `"`"`r`n"
    [IO.File]::WriteAllText("$dir\$config",$cfg)
    $receipt=Join-Path $dir 'SanctumTrainer/install-v2.1.tsv'
    $lines=[IO.File]::ReadAllLines($receipt)
    if($lines.Length -ne 396){throw 'Unexpected old payload count'}
    Copy-Item -LiteralPath $managed -Destination "$dir\Managed.zip"
    $upgrade=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))
    if($upgrade -notmatch '新增 4 .+复用 394 个' -or $upgrade -notmatch '已更新 2 个组件'){throw "Upgrade failed: $upgrade"}
    Confirm-Offline $dir
    if([IO.File]::ReadAllText("$dir\$config") -cne $cfg.Replace('false','true')){throw 'Changed other loader settings'}
    $newLines=[IO.File]::ReadAllLines($receipt)
    if($newLines.Length -ne 400){throw 'Incomplete upgrade receipt'}
    for($i=0;$i -lt 396;$i++){
        $before=$lines[$i].Split([char]9)
        $after=$newLines[$i].Split([char]9)
        if($before[0] -cne $after[0] -or $before[2] -cne $after[2] -or ($after[2] -notin 'Mods/Sanctum.Status.dll','SanctumTrainer/components.txt' -and $before[1] -ne $after[1])){throw "Unexpected change to original component $i"}
    }
    $repeat=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))
    if($repeat -notmatch '复用 400 个'){throw "Upgrade readback failed: $repeat"}
    Write-Host "PASS isolated previous-release upgrade: $upgrade"
}
[IO.File]::AppendAllText("$dir\dotnet\LICENSE.txt",'conflict fixture')
Verify-Refusal '版本冲突'
Write-Host 'PASS invalid root, conflicting foreign file, compatible partial installation, idempotent retry, modified component'
foreach($case in 'unsupported','custom','malformed','foreign','clean') {
    $dir=Join-Path $run $case
    $null=New-Item -ItemType Directory -Path "$dir\SiNiSistar2_Data","$dir\UserData"
    foreach($name in 'SiNiSistar2.exe','GameAssembly.dll'){[IO.File]::WriteAllText("$dir\$name",'fixture')}
    if($case -eq 'unsupported'){Copy-Item $other "$dir\UnityPlayer.dll"; Verify-Refusal '2022.3.51'}
    else {
        Copy-Item $player "$dir\UnityPlayer.dll"
        if($case -eq 'clean'){
            Copy-Item -LiteralPath $managed -Destination "$dir\Managed.zip"
            $null=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))
            if((Get-FileHash -LiteralPath "$dir\Managed.zip").Hash -ne 'E56A9F20544D4B79560DA04BF7745377EC52A3406A62F744B3B41E256E34CAA6'){throw 'Modified the user archive'}
            Confirm-Offline $dir
            if(Test-Path "$dir\build_info.txt"){throw 'Created an artificial game version'}
            continue
        }
        if($case -eq 'foreign'){
            $null=New-Item -ItemType Directory -Path "$dir\$generator\Cpp2IL"
            [IO.File]::WriteAllText("$dir\$generator\Cpp2IL\Cpp2IL.exe",'foreign')
            Verify-Refusal 'Cpp2IL.exe'
            if([IO.File]::ReadAllText("$dir\$generator\Cpp2IL\Cpp2IL.exe") -ne 'foreign'){throw 'Overwrote foreign tool'}
        }else{
            $orig=if($case -eq 'custom'){'force_il2cpp_dumper_version = "2022.1.0-pre-release.20"'}else{'force_offline_generation = maybe'}
            [IO.File]::WriteAllText("$dir\$config","[unityengine]`n$orig")
            Verify-Refusal 'Loader.cfg'
            if([IO.File]::ReadAllText("$dir\$config") -cne "[unityengine]`n$orig"){throw 'Overwrote custom settings'}
        }
    }
    if((Test-Path "$dir\version.dll") -or (Test-Path "$dir\SanctumTrainer")){throw "Partial deployment after preflight: $case"}
}
Write-Host 'PASS offline dependencies, unsupported engine, custom settings, foreign tool, complete installation without version files'

# MelonLoader consumes its archive. Recreate that cache without ever placing
# a zip at the destination, as on a machine that already launched the game.
$archive=Join-Path $dir "$generator\UnityDependencies_2022.3.62.zip"
$dir=Join-Path $run 'generated'
$null=New-Item -ItemType Directory -Path "$dir\SiNiSistar2_Data","$dir\UserData","$dir\$generator"
foreach($name in 'SiNiSistar2.exe','GameAssembly.dll'){[IO.File]::WriteAllText("$dir\$name",'fixture')}
Copy-Item $player "$dir\UnityPlayer.dll"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory($archive,"$dir\$generator\UnityDependencies")
[IO.File]::WriteAllBytes("$dir\Managed.zip",$damaged)
$cfg="[loader]`ndebug_mode = true`n[unityengine]`nversion_override = `"`"`n"
[IO.File]::WriteAllText("$dir\$config",$cfg,[Text.UTF8Encoding]::new($true))
Verify-Refusal '未确认版本'
[IO.File]::WriteAllText("$dir\$generator\Config.cfg","[Il2CppAssemblyGenerator]`nUnityVersion = `"2022.3.62`"`n")
$null=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))
if(Test-Path "$dir\$generator\UnityDependencies_2022.3.62.zip"){throw 'Recreated consumed archive'}
if([IO.File]::ReadAllText("$dir\$config") -cne $cfg.Replace('[unityengine]',"[unityengine]`nforce_offline_generation = true")){throw 'Did not preserve existing loader configuration'}
if([IO.File]::ReadAllBytes("$dir\$config")[0] -ne 239){throw 'Lost UTF-8 BOM'}
[IO.File]::AppendAllText("$dir\$generator\UnityDependencies\UnityEngine.dll",'changed')
Verify-Refusal 'Unity 依赖版本冲突'
Write-Host 'PASS generated cache reuse, missing version record, mismatched DLL, existing configuration with absent flag'
if($KeepFixtures){return}

# Only remove the unique directory made by this successful invocation.
$resolved=(Resolve-Path -LiteralPath $run).Path
if ((Split-Path -Parent $resolved) -ne $root -or (Split-Path -Leaf $resolved) -notmatch '^installer-test-[a-f0-9]{32}$') {
    throw "Unexpected test directory: $resolved"
}
Remove-Item -LiteralPath $resolved -Recurse -Force
