param([Parameter(Mandatory)][string]$Exe,[Parameter(Mandatory)][string]$FixtureRoot,[string]$PreviousExe)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $FixtureRoot).Path
$run=Join-Path $root ('installer-test-'+[Guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $run
$dir=(New-Item -ItemType Directory -Path (Join-Path $run 'conflict')).FullName
$app=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$method=$app.GetType('SiNiSistar2Trainer.StatusInstaller').GetMethod('InstallChecked',[Reflection.BindingFlags]'Static,NonPublic')
$gameRunning=[Func[bool]]{ $false }
function Verify-Refusal($why){
    try{$null=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))}catch{
        $m=$_.Exception.GetBaseException().Message
        if($m.Contains($why)){return}
        throw "Unexpected refusal: $m"
    }
    throw "Expected refusal: $why"
}
Verify-Refusal '请选择'
New-Item -ItemType Directory -Force "$dir\SiNiSistar2_Data" | Out-Null
foreach($name in 'SiNiSistar2.exe','GameAssembly.dll','build_info.txt'){[IO.File]::WriteAllText("$dir\$name",'fixture')}
$gameRunning=[Func[bool]]{ $true }
Verify-Refusal '游戏仍在运行'
$gameRunning=[Func[bool]]{ $false }
[IO.File]::WriteAllText("$dir\version.dll",'existing foreign file')
Verify-Refusal '版本冲突'
if([IO.File]::ReadAllText("$dir\version.dll") -ne 'existing foreign file' -or (Test-Path "$dir\SanctumTrainer") -or (Test-Path "$dir\dotnet")){throw 'Conflict wrote files'}
$dir=Join-Path $run 'partial'
New-Item -ItemType Directory -Force "$dir\SiNiSistar2_Data","$dir\dotnet" | Out-Null
foreach($name in 'SiNiSistar2.exe','GameAssembly.dll','build_info.txt'){[IO.File]::WriteAllText("$dir\$name",'fixture')}
Add-Type -AssemblyName System.IO.Compression
$z=New-Object IO.Compression.ZipArchive($app.GetManifestResourceStream('runtime.zip'),[IO.Compression.ZipArchiveMode]::Read)
$s=$z.GetEntry('LICENSE.txt').Open();$out=[IO.File]::Create("$dir\dotnet\LICENSE.txt")
try{$s.CopyTo($out)}finally{$out.Dispose();$s.Dispose();$z.Dispose()}
$a=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject));$b=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))
if($a -notmatch '新增 395 .+复用 1 ' -or $b -notmatch '新增 0 .+复用 396 '){throw "Unexpected retry: $a / $b"}
if ($PreviousExe) {
    # The other 394 components are identical. Reconstitute the two old files
    # and their receipt entries inside this invocation's disposable installation.
    $old=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $PreviousExe).Path))
    $receipt=Join-Path $dir 'SanctumTrainer/install-v2.1.tsv'
    $lines=[IO.File]::ReadAllLines($receipt)
    $resources=@{'Mods/Sanctum.Status.dll'='plugin.dll';'SanctumTrainer/components.txt'='versions.txt'}
    $oldManifest=[IO.StreamReader]::new($old.GetManifestResourceStream('payload.tsv'))
    try {
        foreach($line in $lines) {
            $oldLine=$oldManifest.ReadLine()
            if($null -eq $oldLine){throw 'Previous manifest is shorter'}
            $before=$oldLine.Split([char]9)
            $after=$line.Split([char]9)
            if($before[2] -cne $after[2] -or (!$resources.ContainsKey($after[2]) -and $before[3] -ne $after[1])) {
                throw "Unexpected component change during upgrade: $($after[2])"
            }
        }
        if($null -ne $oldManifest.ReadLine()){throw 'Previous manifest is longer'}
    } finally {$oldManifest.Dispose()}
    foreach($rel in $resources.Keys) {
        $target=Join-Path $dir $rel
        $inputStream=$old.GetManifestResourceStream($resources[$rel])
        if(!$inputStream){throw "Missing old component $rel"}
        $outStream=[IO.File]::Create($target)
        try {$inputStream.CopyTo($outStream)} finally {$outStream.Dispose();$inputStream.Dispose()}
        $hash=(Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
        for($i=0;$i -lt $lines.Length;$i++) {
            $parts=$lines[$i].Split([char]9)
            if($parts[2] -eq $rel) {$lines[$i]=$parts[0],$hash,$rel -join [char]9}
        }
    }
    [IO.File]::WriteAllLines($receipt,$lines)
    $upgrade=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))
    if($upgrade -notmatch '复用 394 个' -or $upgrade -notmatch '已更新 2 个组件'){throw "Upgrade failed: $upgrade"}
    $repeat=$method.Invoke($null,@($dir.PSObject.BaseObject,$gameRunning.PSObject.BaseObject))
    if($repeat -notmatch '复用 396 个'){throw "Upgrade readback failed: $repeat"}
    Write-Host "PASS isolated previous-release upgrade: $upgrade"
}
[IO.File]::AppendAllText("$dir\dotnet\LICENSE.txt",'conflict fixture')
Verify-Refusal '版本冲突'
Write-Host 'PASS invalid root, conflicting foreign file, compatible partial installation, idempotent retry, modified component'

# Only remove the unique directory made by this successful invocation.
$resolved=(Resolve-Path -LiteralPath $run).Path
if ((Split-Path -Parent $resolved) -ne $root -or (Split-Path -Leaf $resolved) -notmatch '^installer-test-[a-f0-9]{32}$') {
    throw "Unexpected test directory: $resolved"
}
Remove-Item -LiteralPath $resolved -Recurse -Force
