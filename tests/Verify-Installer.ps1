param(
    [Parameter(Mandatory)][string]$Path,
    [Parameter(Mandatory)][string]$Publisher,
    [Parameter(Mandatory)][string]$Version
)
$ErrorActionPreference = 'Stop'
$file = Get-Item -LiteralPath $Path
$signature = Get-AuthenticodeSignature -LiteralPath $file.FullName
if ($signature.Status -ne 'Valid' -or $signature.SignatureType -ne 'Authenticode') {
    throw "Windows did not validate an embedded Authenticode signature ($($signature.Status))."
}
if (!$signature.TimeStamperCertificate) { throw 'Missing trusted timestamp.' }
if ($signature.SignerCertificate.Subject -ne $Publisher) { throw 'Unexpected signing certificate subject.' }
if ($file.VersionInfo.ProductName.Trim() -ne 'StageBraid' -or
    $file.VersionInfo.ProductVersion.Trim() -ne $Version) {
    throw 'Unexpected product or version.'
}
Write-Output "Verified StageBraid $Version signed by $Publisher"
Get-FileHash -Algorithm SHA256 -LiteralPath $file.FullName
