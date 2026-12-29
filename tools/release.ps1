# Makes a new version. First raise Version in src\Info.cs, write what changed in release\notes.md, and commit.
#   release.ps1            builds and signs into the release folder
#   release.ps1 -Publish   also sends it to GitHub, where .github\workflows\release.yml puts it on the Releases page. Every copy then updates itself.
param([switch]$Publish, [string]$KeyFile = "$env:USERPROFILE\Declutr signing key\private-key.xml")
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
function Invoke-Git { $out = & git @args; if ($LASTEXITCODE) { throw "git $args failed" }; $out }

$version = [regex]::Match([IO.File]::ReadAllText("$PWD\src\Info.cs"), 'Version = "([\d.]+)"').Groups[1].Value
if (-not $version) { throw 'No version in src\Info.cs' }
if ($Publish) {
    if (Invoke-Git status --porcelain) { throw 'Commit your changes first.' }
    Invoke-Git fetch -q origin main
    if ((Invoke-Git rev-parse HEAD) -ne (Invoke-Git rev-parse origin/main)) { throw 'Push main first.' }
    if (Invoke-Git ls-remote origin "refs/tags/v$version") { throw "Version $version is already out. Raise it in src\Info.cs." }
}
New-Item -ItemType Directory -Force release | Out-Null
if (-not (Test-Path release\notes.md)) { throw 'Write what changed in release\notes.md first.' }

# Built in the release folder, so that a Declutr.exe in use here isn't touched.
cmd /c ".\build.bat quiet release\Declutr.exe"; if ($LASTEXITCODE) { throw 'The build failed.' }
$sha = (Get-FileHash release\Declutr.exe -Algorithm SHA256).Hash.ToLowerInvariant()
$rsa = New-Object System.Security.Cryptography.RSACryptoServiceProvider; $rsa.PersistKeyInCsp = $false
$rsa.FromXmlString([IO.File]::ReadAllText($KeyFile))
if (-not [IO.File]::ReadAllText("$PWD\src\Update.cs").Contains($rsa.ToXmlString($false))) { throw "This key doesn't belong to the public key in src\Update.cs." }
$bytes = [Text.Encoding]::UTF8.GetBytes("Declutr update`n$version`n$sha")
$sig = [Convert]::ToBase64String($rsa.SignData($bytes, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1))
[IO.File]::WriteAllText("$PWD\release\update.txt", "version=$version`nsha256=$sha`nsignature=$sig`n")
"Declutr $version is built and signed in the release folder."

if ($Publish) {
    # The tag's commit is main plus the three finished files, which never go into main itself.
    $env:GIT_INDEX_FILE = "$PWD\.git\release-index"
    try {
        Invoke-Git read-tree HEAD
        Invoke-Git add -f release/Declutr.exe release/update.txt release/notes.md
        # The Mac app is built on a Mac and put here by hand. It goes with every version, so that the link to the latest one keeps working.
        if (Test-Path release\Declutr-Mac.zip) { Invoke-Git add -f release/Declutr-Mac.zip } else { Write-Warning 'No release\Declutr-Mac.zip, so this version has no Mac download.' }
        $commit = Invoke-Git commit-tree (Invoke-Git write-tree) -p HEAD -m "Declutr $version"
    } finally { $env:GIT_INDEX_FILE = $null; Remove-Item .git\release-index -ErrorAction SilentlyContinue }
    Invoke-Git push -q origin "${commit}:refs/tags/v$version"
    "Sent. In a minute it is on https://github.com/jiims/Declutr/releases"
}
