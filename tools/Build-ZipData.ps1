<#
.SYNOPSIS
    Regenerates Assets/Data/zcta.csv from the US Census ZCTA Gazetteer.
.DESCRIPTION
    Downloads the national ZCTA Gazetteer file, keeps only ZIP code tabulation
    areas inside the regions the app has radar for, and writes a compact
    "zip,lat,lon" CSV that the app bundles for offline ZIP lookups.
#>
param(
    [string]$Year = '2025',
    [string]$OutFile = (Join-Path $PSScriptRoot '..\Assets\Data\zcta.csv')
)

$ErrorActionPreference = 'Stop'
$url = "https://www2.census.gov/geo/docs/maps-data/data/gazetteer/${Year}_Gazetteer/${Year}_Gaz_zcta_national.zip"
$work = Join-Path ([IO.Path]::GetTempPath()) "trayradar-zcta"
New-Item -ItemType Directory -Force $work | Out-Null
$zip = Join-Path $work 'zcta.zip'

Write-Host "Downloading $url"
Invoke-WebRequest -Uri $url -OutFile $zip
Expand-Archive -Path $zip -DestinationPath $work -Force
$txt = Get-ChildItem $work -Filter '*.txt' | Select-Object -First 1

$inv = [Globalization.CultureInfo]::InvariantCulture
# West, south, east, north. Must match the Coverage boxes in Services/RadarRegion.cs.
$regions = @(
    @(-125.0, 24.4, -66.9, 49.5),  # Lower 48
    @(-176.0, 51.0, -129.9, 72.0), # Alaska
    @(-161.0, 18.5, -154.5, 22.5), # Hawaii
    @(-68.2, 17.5, -64.4, 18.8),   # Puerto Rico and the U.S. Virgin Islands
    @(144.4, 13.0, 146.1, 15.5)    # Guam and the Northern Mariana Islands
)
$lines = [Collections.Generic.List[string]]::new()
$lines.Add('zip,lat,lon')

$reader = [IO.StreamReader]::new($txt.FullName)
try {
    $first = $reader.ReadLine()
    # Older Gazetteer files are tab-delimited; 2025+ are pipe-delimited.
    $sep = if ($first.Contains("|")) { [char]"|" } else { [char]"`t" }
    $header = $first.Split($sep) | ForEach-Object { $_.Trim() }
    $iZip = [Array]::IndexOf($header, 'GEOID')
    $iLat = [Array]::IndexOf($header, 'INTPTLAT')
    $iLon = [Array]::IndexOf($header, 'INTPTLONG')
    while ($null -ne ($line = $reader.ReadLine())) {
        $cols = $line.Split($sep)
        $lat = [double]::Parse($cols[$iLat].Trim(), $inv)
        $lon = [double]::Parse($cols[$iLon].Trim(), $inv)
        $covered = $false
        foreach ($r in $regions) {
            if ($lon -ge $r[0] -and $lat -ge $r[1] -and $lon -le $r[2] -and $lat -le $r[3]) { $covered = $true; break }
        }
        if (-not $covered) { continue }
        $lines.Add(('{0},{1},{2}' -f $cols[$iZip].Trim(), $lat.ToString('0.####', $inv), $lon.ToString('0.####', $inv)))
    }
}
finally { $reader.Dispose() }

[IO.File]::WriteAllLines([IO.Path]::GetFullPath($OutFile), $lines)
Write-Host "Wrote $($lines.Count - 1) ZIP codes to $OutFile"
