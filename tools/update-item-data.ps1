<#
Rebuilds src\EqlLoadouts.Core\Data\items.tsv from EQL Wiki (https://eqlwiki.com).
Run it from the repository root when the wiki's item pages change. The app itself never calls the wiki.

The output is an adaptation of EQL Wiki content. See ITEM_DATA_LICENSE.md. Never put it behind a paywall.
Requests run one at a time with a pause between them, to stay light on the wiki.
#>
[CmdletBinding()]
param(
    [string]$Category = 'Category:Items',
    [string]$Output = (Join-Path $PSScriptRoot '..\src\EqlLoadouts.Core\Data\items.tsv'),
    [int]$PauseMilliseconds = 300
)

$ErrorActionPreference = 'Stop'
$api = 'https://eqlwiki.com/api.php'
$codes = 'WAR', 'CLR', 'PAL', 'RNG', 'SHD', 'DRU', 'MNK', 'BRD', 'ROG', 'SHM', 'NEC', 'WIZ', 'MAG', 'ENC', 'BST', 'BER'
$slotNames = @{ FINGERS = 'FINGER'; SHOULDER = 'SHOULDERS'; WRISTS = 'WRIST'; EARS = 'EAR'; HAND = 'HANDS'; ARM = 'ARMS'; LEG = 'LEGS' }
$knownSlots = 'CHARM', 'EAR', 'HEAD', 'FACE', 'NECK', 'SHOULDERS', 'ARMS', 'BACK', 'WRIST', 'RANGE', 'HANDS', 'PRIMARY', 'SECONDARY', 'FINGER', 'CHEST', 'LEGS', 'FEET', 'WAIST', 'AMMO'

function ConvertTo-Text([string]$text) {
    $text = $text -replace '<[^>]*>', ' ' -replace "'{2,}", '' -replace '\[\[(?:[^\]|]*\|)?([^\]]*)\]\]', '$1' -replace '\{\{[^}]*\}\}', ' ' -replace '_', ' '
    return ([System.Net.WebUtility]::HtmlDecode($text) -replace '\s+', ' ').Trim()
}

function Read-Item([string]$title, [string]$content) {
    # Labels are matched at the start of a line or after a break, so prose that mentions a class or slot isn't read as one.
    $flat = $content -replace '<br\s*/?>', "`n"
    $slotLine = [regex]::Match($flat, '(?im)^\s*Slot:\s*([A-Za-z ,/]+)').Groups[1].Value.ToUpperInvariant()
    $slots = @($slotLine -split '[ ,/]+' | Where-Object { $_ } | ForEach-Object { if ($slotNames[$_]) { $slotNames[$_] } else { $_ } } |
        Where-Object { $_ -in $knownSlots } | Select-Object -Unique)
    $classLine = [regex]::Match($flat, '(?im)^\s*Class:\s*([^\n]+)').Groups[1].Value.ToUpperInvariant()
    $tokens = @([regex]::Matches($classLine, '[A-Z]+').Value)
    if ($tokens -contains 'ALL') {
        # "ALL except NEC WIZ" lists the classes that are left out.
        $left = @($tokens | Where-Object { $_ -in $codes })
        $classes = if ($left.Count) { @($codes | Where-Object { $_ -notin $left }) } else { @('ALL') }
    }
    else {
        $classes = @($codes | Where-Object { $_ -in $tokens })
    }

    $effects = [System.Collections.Generic.List[string]]::new()
    $focus = ConvertTo-Text ([regex]::Match($content, '(?m)^\s*\|\s*focus_effect\s*=[ \t]*([^\n]*)').Groups[1].Value -replace '\}\}.*$', '')
    if ($focus) { $effects.Add("Focus:$focus") }
    foreach ($match in [regex]::Matches($flat, '(?im)^[^\n]*?Effect:\s*\[\[([^\]|]+)(?:\|[^\]]*)?\]\]([^\n]*)')) {
        $name = ConvertTo-Text $match.Groups[1].Value
        $rest = $match.Groups[2].Value
        if (-not $name -or $name.Contains('#')) { continue }
        $kind = if ($name -match '^(Affliction|Burning|Enhancement|Extended|Improved|Mana Preservation|Reagent|Reanimation|Spell Haste|Summoning)\b.* (I|II|III|IV|V)$') { 'Focus' }
            elseif ($rest -match '\((Worn)') { 'Worn' }
            elseif ($rest -match 'Combat') { 'Proc' }
            else { 'Click' }
        $entry = "${kind}:$name"
        if (-not $effects.Contains($entry)) { $effects.Add($entry) }
    }

    if ($slots.Count -eq 0) { return $null }
    return @((ConvertTo-Text $title), ($slots -join ' '), ($classes -join ' '), ($effects -join '; ')) -join "`t"
}

$rows = [System.Collections.Generic.SortedDictionary[string, string]]::new([StringComparer]::Ordinal)
$continue = @{}
$pages = 0
do {
    $body = @{
        action = 'query'; format = 'json'; formatversion = '2'; maxlag = '5'
        generator = 'categorymembers'; gcmtitle = $Category; gcmtype = 'page'; gcmlimit = '50'
        prop = 'revisions'; rvprop = 'content'; rvslots = 'main'
    }
    foreach ($key in $continue.Keys) { $body[$key] = $continue[$key] }
    for ($try = 1; ; $try++) {
        try {
            $reply = Invoke-RestMethod $api -Method Post -Body $body -UserAgent 'item-lookup/1.0' -TimeoutSec 60
            if (-not $reply.error) { break }
            $problem = $reply.error.info
        }
        catch { $problem = $_.Exception.Message }
        if ($try -ge 5) { throw "The wiki didn't answer: $problem" }
        Start-Sleep -Seconds (5 * $try)
    }

    foreach ($page in $reply.query.pages) {
        if (-not $page.revisions) { continue }
        $pages++
        $row = Read-Item $page.title $page.revisions[0].slots.main.content
        if ($row) { $rows[$page.title] = $row }
    }

    $continue = @{}
    if ($reply.continue) { foreach ($entry in $reply.continue.PSObject.Properties) { $continue[$entry.Name] = [string]$entry.Value } }
    if ($pages % 1000 -lt 50) { Write-Host "$pages pages read, $($rows.Count) items" }
    Start-Sleep -Milliseconds $PauseMilliseconds
} while ($continue.Count)

$header = @(
    '# Item slots, classes and effects, adapted from item pages by EverQuest Legends Wiki contributors (https://eqlwiki.com).'
    '# CC BY-NC-SA 4.0 (https://creativecommons.org/licenses/by-nc-sa/4.0/). Changed: reduced to these columns. See ITEM_DATA_LICENSE.md.'
    "# Name`tSlots`tClasses`tEffects"
)
$text = (($header + @($rows.Values)) -join "`n") + "`n"
[System.IO.File]::WriteAllText([System.IO.Path]::GetFullPath($Output), $text, [System.Text.UTF8Encoding]::new($false))
Write-Host "Wrote $($rows.Count) items from $pages pages."
