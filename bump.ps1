<#
.SYNOPSIS
    Sets a new PolicyVice version.

.DESCRIPTION
    Writes the version to PolicyVice.wxs with a new product code (the upgrade code stays the same),
    src/AssemblyInfo.cs and the build date in src/Program.cs, updates the version badge, the uninstall command
    and the detection product code in README.md, and in CHANGELOG.md adds an empty dated section and,
    when the file has an At a glance table, a row in it.
    It refuses a version that is not higher than the one in PolicyVice.wxs.

.PARAMETER Version
    The new version, as major.minor.patch.

.EXAMPLE
    .\bump.ps1 -Version 1.2.0
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

$utf8 = New-Object System.Text.UTF8Encoding -ArgumentList $false

function Update-TextFile {
    param(
        [string]$Path,
        [string[]]$Pattern,
        [string[]]$Replacement
    )
    $full = Join-Path -Path $PSScriptRoot -ChildPath $Path
    $text = [System.IO.File]::ReadAllText($full)
    for ($i = 0; $i -lt $Pattern.Count; $i++) {
        $regex = New-Object System.Text.RegularExpressions.Regex -ArgumentList $Pattern[$i], 'Multiline'
        if (-not $regex.IsMatch($text)) {
            throw "$Path has no match for $($Pattern[$i]). Check it by hand."
        }
        $text = $regex.Replace($text, $Replacement[$i], 1)
    }
    [System.IO.File]::WriteAllText($full, $text, $script:utf8)
}

$wxsText = [System.IO.File]::ReadAllText((Join-Path -Path $PSScriptRoot -ChildPath 'PolicyVice.wxs'))
if ($wxsText -notmatch '(?m)^[ \t]*Version="([^"]+)"') {
    throw 'No Version was found in PolicyVice.wxs.'
}
$current = $Matches[1]
if ([version]$Version -le [version]$current) {
    throw "$Version is not higher than the current version $current."
}
$changelog = [System.IO.File]::ReadAllText((Join-Path -Path $PSScriptRoot -ChildPath 'CHANGELOG.md'))
if ($changelog -match ('(?m)^## PolicyVice ' + [regex]::Escape($Version) + '\s*$')) {
    throw "CHANGELOG.md already has a section for $Version."
}

if ($wxsText -notmatch '<Product Id="([^"]+)"') {
    throw 'No product code was found in PolicyVice.wxs.'
}
$oldGuid = $Matches[1]
$guid = [guid]::NewGuid().ToString().ToUpperInvariant()
$date = (Get-Date).ToString('d MMMM yyyy', [System.Globalization.CultureInfo]::InvariantCulture)

if ($PSCmdlet.ShouldProcess('PolicyVice.wxs, src/AssemblyInfo.cs, src/Program.cs, README.md, CHANGELOG.md', "Set version $Version")) {
    Update-TextFile -Path 'PolicyVice.wxs' `
        -Pattern '<Product Id="[^"]*"', '^([ \t]*)Version="[^"]*"', 'DefaultVersion="[^"]*"' `
        -Replacement "<Product Id=`"$guid`"", "`${1}Version=`"$Version`"", "DefaultVersion=`"$Version.0`""
    Update-TextFile -Path 'src/AssemblyInfo.cs' `
        -Pattern 'AssemblyVersion\("[^"]*"\)', 'AssemblyFileVersion\("[^"]*"\)', 'AssemblyInformationalVersion\("[^"]*"\)' `
        -Replacement "AssemblyVersion(`"$Version.0`")", "AssemblyFileVersion(`"$Version.0`")", "AssemblyInformationalVersion(`"$Version`")"

    Update-TextFile -Path 'src/Program.cs' `
        -Pattern 'BuildDate = "[^"]*"' `
        -Replacement "BuildDate = `"$date`""

    $oldEsc = [regex]::Escape($oldGuid)
    Update-TextFile -Path 'README.md' `
        -Pattern 'alt="Version [^"]*"', 'badge/version-[0-9.]*-', ('msiexec /x \{' + $oldEsc + '\} /qn'), ('MSI product code `\{' + $oldEsc + '\}` \(version [0-9.]*\)') `
        -Replacement "alt=`"Version $Version`"", "badge/version-$Version-", "msiexec /x {$guid} /qn", ('MSI product code `{' + $guid + '}` (version ' + $Version + ')').Replace('$', '$$')

    $newline = "`n"
    if ($changelog.Contains("`r`n")) {
        $newline = "`r`n"
    }
    $section = "## PolicyVice $Version$newline$newline$date.$newline$newline"
    $glance = New-Object System.Text.RegularExpressions.Regex -ArgumentList '^\| \*\*[0-9.]+\*\* \(latest\) \|(?<h>[^|\r\n]*)\|(?<u>[^\r\n]*)$', 'Multiline'
    $text = [System.IO.File]::ReadAllText((Join-Path -Path $PSScriptRoot -ChildPath 'CHANGELOG.md'))
    $m = $glance.Match($text)
    if ($m.Success) {
        $row = "| **$Version** (latest) | |" + $m.Groups['u'].Value + $newline + "| $current |" + $m.Groups['h'].Value + "| |"
        $text = $text.Remove($m.Index, $m.Length).Insert($m.Index, $row)
        [System.IO.File]::WriteAllText((Join-Path -Path $PSScriptRoot -ChildPath 'CHANGELOG.md'), $text, $utf8)
    }
    Update-TextFile -Path 'CHANGELOG.md' -Pattern '^## ' -Replacement ($section.Replace('$', '$$') + '## ')

    Write-Output "PolicyVice $current -> $Version, product code {$guid}"
    Write-Output 'Changed PolicyVice.wxs, src/AssemblyInfo.cs, src/Program.cs, README.md and CHANGELOG.md.'
    Write-Output 'Write the changes in CHANGELOG.md, then build, test and commit.'
}
