<#
Rebuilds src\EqlLoadouts.Core\Data\items.tsv from EQL Wiki's daily dataset (https://eqlwiki.com/API_Documentation).
publish-win-x64.ps1 runs this before every build. The app itself never calls the wiki.

The dataset needs a personal API key from https://eqlwiki.com/Special:ApiKeys. The script asks for it each time it contacts
the wiki, uses it for that run only, and never saves it.

The wiki builds the dataset once a day and asks for at most one check an hour, so a repeat run within the hour does nothing.
Pass -DatasetFile to read a copy that is already downloaded. That needs no key.

The output is an adaptation of EQL Wiki content. See ITEM_DATA_LICENSE.md. Never put it behind a paywall.
#>
[CmdletBinding()]
param(
    [string]$Output,
    [string]$DatasetFile
)

$ErrorActionPreference = 'Stop'
# The key is only ever sent to this address.
$site = 'https://eqlwiki.com/Special:Dataset'
$stateFile = Join-Path $PSScriptRoot '..\artifacts\item-data.json'
if (-not $Output) { $Output = Join-Path $PSScriptRoot '..\src\EqlLoadouts.Core\Data\items.tsv' }
$Output = [System.IO.Path]::GetFullPath($Output)
$codes = 'WAR', 'CLR', 'PAL', 'RNG', 'SHD', 'DRU', 'MNK', 'BRD', 'ROG', 'SHM', 'NEC', 'WIZ', 'MAG', 'ENC', 'BST', 'BER'
$slotNames = @{ FINGERS = 'FINGER'; SHOULDER = 'SHOULDERS'; WRISTS = 'WRIST'; EARS = 'EAR'; HAND = 'HANDS'; ARM = 'ARMS'; LEG = 'LEGS' }
$knownSlots = 'CHARM', 'EAR', 'HEAD', 'FACE', 'NECK', 'SHOULDERS', 'ARMS', 'BACK', 'WRIST', 'RANGE', 'HANDS', 'PRIMARY', 'SECONDARY', 'FINGER', 'CHEST', 'LEGS', 'FEET', 'WAIST', 'AMMO'
$focusNames = '^(Affliction|Burning|Enhancement|Extended|Improved|Mana Preservation|Reagent|Reanimation|Spell Haste|Summoning)\b.* (I|II|III|IV|V)$'

function Get-TextHash([string]$path) {
    if (Test-Path -LiteralPath $path) { (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash } else { '' }
}

function Read-Key {
    Write-Host 'The item data comes from EQL Wiki, which needs an API key. Create one at https://eqlwiki.com/Special:ApiKeys.'
    Write-Host 'Paste the key here. It is not shown, and it is not saved.'
    try { $secure = Read-Host 'EQL Wiki API key' -AsSecureString }
    catch { throw 'An EQL Wiki API key is needed, and this session cannot ask for one. Publish from a PowerShell window, or pass -SkipItemRefresh.' }
    if ($secure.Length -eq 0) { throw 'No key was entered. The item data was not changed.' }
    return $secure
}

function Send-Request([System.Net.Http.HttpClient]$client, [string]$path, [securestring]$key) {
    $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Get, "$site/$path")
    $plain = [System.Net.NetworkCredential]::new('', $key).Password.Trim()
    if (-not $request.Headers.TryAddWithoutValidation('X-EQL-App-Key', $plain)) { throw 'The key has characters that cannot be sent.' }
    return $client.SendAsync($request).GetAwaiter().GetResult()
}

function Get-Dataset([string]$target) {
    Add-Type -AssemblyName System.Net.Http
    [System.Net.ServicePointManager]::SecurityProtocol = [System.Net.ServicePointManager]::SecurityProtocol -bor [System.Net.SecurityProtocolType]::Tls12
    $handler = [System.Net.Http.HttpClientHandler]::new()
    # A redirect could carry the key to another site.
    $handler.AllowAutoRedirect = $false
    $client = [System.Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromMinutes(3)
    [void]$client.DefaultRequestHeaders.TryAddWithoutValidation('User-Agent', 'item-lookup/2.0')
    try {
        $key = Read-Key
        for ($try = 1; $try -le 3; $try++) {
            $reply = Send-Request $client 'manifest' $key
            $status = [int]$reply.StatusCode
            $body = $reply.Content.ReadAsStringAsync().GetAwaiter().GetResult()
            if ($status -in 401, 403) {
                if ($body -match 'eql-app-blocked') { throw 'The wiki has blocked this tool (eql-app-blocked). A new key will not help.' }
                throw "The wiki did not accept the key (HTTP $status). The item data was not changed."
            }
            if ($status -ne 200) { throw "The wiki's dataset is not available (HTTP $status). Try again later." }
            try { $manifest = $body | ConvertFrom-Json } catch { throw 'The wiki sent something other than its dataset manifest.' }
            if ("$($manifest.sha256)" -notmatch '^[0-9a-fA-F]{64}$' -or -not $manifest.version) { throw 'The dataset manifest has no version or SHA-256.' }

            if ((Get-State).version -eq $manifest.version) { return [pscustomobject]@{ Version = $manifest.version; Downloaded = $false } }

            Write-Host "Downloading item data $($manifest.version)..."
            $reply = Send-Request $client 'download' $key
            if ([int]$reply.StatusCode -eq 409) { continue }
            if ([int]$reply.StatusCode -ne 200) { throw "The dataset could not be downloaded (HTTP $([int]$reply.StatusCode))." }
            [System.IO.File]::WriteAllBytes($target, $reply.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult())
            if ((Get-Item -LiteralPath $target).Length -eq $manifest.bytes -and (Get-TextHash $target) -eq $manifest.sha256) {
                return [pscustomobject]@{ Version = $manifest.version; Downloaded = $true }
            }
            # The daily update may have landed between the two requests.
            Write-Host 'The download did not match the manifest. Trying again.'
        }
        throw 'The downloaded dataset never matched its manifest. The item data was not changed.'
    }
    finally { $client.Dispose() }
}

# What the last run read. It only counts while this script and its output are unchanged.
function Get-State {
    if (Test-Path -LiteralPath $stateFile) {
        try {
            $state = Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json
            if ($state.output -eq (Get-TextHash $Output) -and $state.script -eq (Get-TextHash $PSCommandPath)) { return $state }
        }
        catch { }
    }
    return [pscustomobject]@{ version = ''; checked = '' }
}

function Save-State([string]$version) {
    New-Item -ItemType Directory -Force (Split-Path -Parent $stateFile) | Out-Null
    @{ version = $version; checked = [DateTime]::UtcNow.ToString('o'); output = (Get-TextHash $Output); script = (Get-TextHash $PSCommandPath) } |
        ConvertTo-Json | Set-Content -LiteralPath $stateFile -Encoding ASCII
}

function ConvertTo-Row([System.Xml.Linq.XElement]$item) {
    $title = "$($item.Element('wikiTitle').Value)".Trim()
    $lines = @($item.Element('displayLines').Elements() | ForEach-Object { $_.Value })
    $slots = @($item.Element('slots').Elements() | ForEach-Object { $_.Value.ToUpperInvariant() } |
        ForEach-Object { if ($slotNames[$_]) { $slotNames[$_] } else { $_ } } | Where-Object { $_ -in $knownSlots } | Select-Object -Unique)
    if (-not $title -or $slots.Count -eq 0) { return $null }

    $listed = @($item.Element('classes').Elements() | ForEach-Object { $_.Value.ToUpperInvariant() })
    $classLine = "$($lines | Where-Object { $_ -match '^\s*Class:' } | Select-Object -First 1)".ToUpperInvariant()
    if ($classLine -match '\bALL\b.*\b(EXCEPT|BUT)\b') {
        $left = @([regex]::Matches($classLine, '[A-Z]+') | ForEach-Object { $_.Value })
        $classes = @($codes | Where-Object { $_ -notin $left })
    }
    elseif ($listed -contains 'ALL') { $classes = @('ALL') }
    else { $classes = @($codes | Where-Object { $_ -in $listed }) }

    $focus = [System.Collections.Generic.List[string]]::new()
    $other = [System.Collections.Generic.List[string]]::new()
    # Most effects are listed with a link. Some are only in the item's text.
    $found = [System.Collections.Generic.List[object]]::new()
    foreach ($detail in $item.Element('details').Elements()) {
        $link = $detail.Element('linkTitle')
        $found.Add(@($detail.Element('label').Value, $detail.Element('value').Value, "$(if ($link) { $link.Value })"))
    }
    foreach ($line in $lines) {
        if ($line -match '^\s*((?:\w+ )?Effect):\s*(.+)$') {
            $text = $Matches[2].Trim()
            if (-not ($found | Where-Object { $_[1].Trim() -eq $text })) { $found.Add(@($Matches[1], $text, '')) }
        }
    }
    foreach ($entry in $found) {
        $label, $value, $name = $entry
        if ($label -notmatch 'effect') { continue }
        if (-not $name) { $name = $value -replace '\s+\(.*$', '' }
        $name = ($name -replace '\s+', ' ').Trim()
        if (-not $name -or $name.Contains('#')) { continue }
        $kind = if ($label -match 'focus' -or $name -match $focusNames) { 'Focus' }
            elseif ($label -match 'worn' -or $value -match '\(Worn') { 'Worn' }
            elseif ($label -match 'combat' -or $value -match 'Combat') { 'Proc' }
            else { 'Click' }
        $into = $other
        if ($kind -eq 'Focus') { $into = $focus }
        if (-not $into.Contains("${kind}:$name")) { $into.Add("${kind}:$name") }
    }

    # Few shields are tagged as one. The others go in the off hand only, and have a shield's name or give AC without being a weapon.
    $shield = [bool]($lines -match '\bType:\s*Shield\b')
    if (-not $shield -and $slots -contains 'SECONDARY' -and $slots -notcontains 'PRIMARY') {
        $shield = $title -match '(shield|buckler|aegis)\b' -or ([bool]($lines -match '\bAC:') -and -not ($lines -match '\b(Skill|DMG):'))
    }
    $type = if ($shield) { 'Shield' } else { '' }
    return @($title, ($slots -join ' '), ($classes -join ' '), ((@($focus) + @($other)) -join '; '), $type) -join "`t"
}

function Convert-Dataset([string]$path) {
    Add-Type -AssemblyName System.Runtime.Serialization, System.Xml.Linq
    $rows = [System.Collections.Generic.SortedDictionary[string, string]]::new([StringComparer]::Ordinal)
    $file = [System.IO.File]::OpenRead($path)
    $unzipped = [System.IO.Compression.GZipStream]::new($file, [System.IO.Compression.CompressionMode]::Decompress)
    # The file is too large to read whole in Windows PowerShell, so only its items are read, one at a time.
    $reader = [System.Runtime.Serialization.Json.JsonReaderWriterFactory]::CreateJsonReader($unzipped, [System.Xml.XmlDictionaryReaderQuotas]::Max)
    try {
        [void]$reader.MoveToContent()
        [void]$reader.Read()
        while ($reader.NodeType -eq 'Element' -and $reader.LocalName -ne 'items') { $reader.Skip() }
        if ($reader.NodeType -ne 'Element') { throw 'The dataset has no items.' }
        [void]$reader.Read()
        while ($reader.NodeType -eq 'Element') {
            $item = [System.Xml.Linq.XElement][System.Xml.Linq.XNode]::ReadFrom($reader)
            $row = ConvertTo-Row $item
            if ($row) { $rows[$row.Split("`t")[0]] = $row }
        }
    }
    finally { $reader.Dispose(); $unzipped.Dispose(); $file.Dispose() }

    # A change in the wiki's format should stop the build, not empty the item list.
    $shields = @($rows.Values | Where-Object { $_.EndsWith("`tShield") }).Count
    $effects = @($rows.Values | Where-Object { $_.Split("`t")[3] }).Count
    if ($rows.Count -lt 6000 -or $shields -lt 50 -or $effects -lt 800) {
        throw "The dataset looks incomplete: $($rows.Count) items, $effects with effects, $shields shields. The item data was not changed."
    }

    $header = @(
        '# Item slots, classes, effects and type, adapted from item pages by EverQuest Legends Wiki contributors (https://eqlwiki.com).'
        '# CC BY-NC-SA 4.0 (https://creativecommons.org/licenses/by-nc-sa/4.0/). Changed: reduced to these columns. See ITEM_DATA_LICENSE.md.'
        "# Name`tSlots`tClasses`tEffects`tType"
    )
    $text = (($header + @($rows.Values)) -join "`n") + "`n"
    $before = if (Test-Path -LiteralPath $Output) { [System.IO.File]::ReadAllText($Output).Replace("`r`n", "`n") } else { '' }
    if ($text -ceq $before) {
        Write-Host "The item data has no changes ($($rows.Count) items)."
        return
    }

    $old = [System.Collections.Generic.HashSet[string]]::new([string[]]$before.Split("`n"))
    $changed = @($rows.Values | Where-Object { -not $old.Contains($_) }).Count
    [System.IO.File]::WriteAllText($Output, $text, [System.Text.UTF8Encoding]::new($false))
    Write-Host "Updated the item data: $($rows.Count) items, $changed new or changed, $shields shields."
}

if ($DatasetFile) {
    Convert-Dataset ([System.IO.Path]::GetFullPath($DatasetFile))
    return
}

$state = Get-State
if ($state.checked -and ([DateTime]::UtcNow - ([DateTime]$state.checked).ToUniversalTime()).TotalMinutes -lt 60) {
    Write-Host 'The item data was checked within the last hour.'
    return
}

$download = Join-Path ([System.IO.Path]::GetTempPath()) "eql-items-$([guid]::NewGuid().ToString('N')).json.gz"
try {
    $result = Get-Dataset $download
    if ($result.Downloaded) { Convert-Dataset $download } else { Write-Host "The item data is current ($($result.Version))." }
    Save-State $result.Version
}
finally { Remove-Item -LiteralPath $download -Force -ErrorAction SilentlyContinue }
