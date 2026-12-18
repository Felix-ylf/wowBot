# Offline conversion only. Does not execute Lua or contact an API.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SavedVariablesPath,
    [Parameter(Mandatory)][string]$OutputPath
)
$ErrorActionPreference = 'Stop'
$content = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $SavedVariablesPath).Path)
$match = [regex]::Match($content, '(?m)^\s*AuctionatorDT_Export\s*=\s*"([0-9a-f]+)"\s*$')
if (-not $match.Success -or $match.Groups[1].Value.Length % 2 -ne 0) {
    throw 'No complete AuctionatorDT export found. Finish a scan and /reload first.'
}
$hex = $match.Groups[1].Value
$bytes = [byte[]]::new($hex.Length / 2)
for ($i = 0; $i -lt $bytes.Length; $i++) {
    $bytes[$i] = [Convert]::ToByte($hex.Substring($i * 2, 2), 16)
}
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$json = $utf8.GetString($bytes)
$data = $json | ConvertFrom-Json
if ($data.schemaVersion -ne 1 -or -not $data.listings -or -not $data.scanId) {
    throw 'Unsupported or incomplete export payload.'
}
$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
# Do not silently overwrite an earlier snapshot.
$stream = [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
Write-Output "Exported $($data.listings.Count) listings to $target"
