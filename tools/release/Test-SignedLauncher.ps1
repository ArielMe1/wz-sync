# Throws unless the exe has a valid, timestamped Authenticode signature by SignPath Foundation (docs/signing.md).
# The release workflow runs it on every signed launcher; it also checks a downloaded release by hand.
# Works in Windows PowerShell 5.1 and PowerShell 7.
param(
    [Parameter(Mandatory)]
    [string] $Path
)

$ErrorActionPreference = 'Stop'
$signature = Get-AuthenticodeSignature -LiteralPath $Path
if ($signature.Status -ne 'Valid') { throw "Signature status $($signature.Status): $($signature.StatusMessage)" }
$signer = $signature.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false)
if ($signer -cne 'SignPath Foundation') { throw "Unexpected signer: $($signature.SignerCertificate.Subject)" }
if (-not $signature.TimeStamperCertificate) { throw 'The signature has no timestamp.' }
Write-Host "Valid timestamped signature by $($signature.SignerCertificate.Subject)"
