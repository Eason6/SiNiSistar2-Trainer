$ErrorActionPreference='Stop'
$fixture=New-Item -ItemType Directory -Path ("obj/cache-test-"+[Guid]::NewGuid().ToString("N"))
$source=New-Item -ItemType Directory -Path (Join-Path $fixture.FullName 'source')
[IO.File]::WriteAllText((Join-Path $source.FullName 'sample.txt'),'original')
$zip=Join-Path $fixture.FullName 'sample.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($source.FullName,$zip)
$cache=Join-Path $fixture.FullName 'cache'
Expand-VerifiedArchive $zip $cache
Expand-VerifiedArchive $zip $cache
function ExpectCacheError($prefix) {
    try { Expand-VerifiedArchive $zip $cache }
    catch { if ($_.Exception.Message.StartsWith($prefix)) { return }; throw }
    throw "Expected cache rejection: $prefix"
}
$file=Join-Path $cache 'sample.txt'
[IO.File]::WriteAllText($file,'modified')
ExpectCacheError 'Cached file checksum mismatch'
[IO.File]::WriteAllText($file,'original')
[IO.File]::WriteAllText((Join-Path $cache 'extra.txt'),'extra')
ExpectCacheError 'Unexpected cached file'
$cache=(New-Item -ItemType Directory -Path (Join-Path $fixture.FullName 'incomplete')).FullName
ExpectCacheError 'Missing cached file'
Write-Host 'PASS extracted cache: clean reuse, changed bytes, extra files and missing files'
