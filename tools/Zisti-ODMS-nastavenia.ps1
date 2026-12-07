<#
 Via.Verba: len na citanie. Vypise, kde ODMS (Olympus / OM System) drzi nastavenia, aby sa dali prebrat do Via.Verba.
 Nic nemeni, hesla a tokeny preskoci, meno pouzivatela v cestach nahradi <USER>.
 Pouzitie: powershell -ExecutionPolicy Bypass -File .\Zisti-ODMS-nastavenia.ps1 > odms-diagnostika.txt
#>
$secret = 'pass|pwd|secret|token|credential|license|serial|key$'
$user = $env:USERNAME
function Mask([string]$s) { if ($user) { $s -replace [regex]::Escape($user), '<USER>' } else { $s } }

Write-Output "Via.Verba diagnostika ODMS, $(Get-Date -Format 'yyyy-MM-dd HH:mm')"
Write-Output "== Subory =="
$names = 'Olympus','OM Digital Solutions','OM SYSTEM','ODMS'
$roots = foreach ($b in $env:APPDATA, $env:LOCALAPPDATA, $env:ProgramData) { foreach ($n in $names) { Join-Path $b $n } }
$roots += Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'ODMS'
foreach ($r in $roots | Where-Object { Test-Path $_ }) {
  Get-ChildItem $r -Recurse -File -Depth 4 -ErrorAction SilentlyContinue |
    Where-Object { $_.Extension -in '.ini','.xml','.config','.json','.txt','.cfg' -and $_.Length -lt 2MB } | Select-Object -First 300 |
    ForEach-Object {
      Write-Output ("-- " + (Mask $_.FullName))
      Get-Content $_.FullName -ErrorAction SilentlyContinue | ForEach-Object {
        if ($_ -match '^\s*([^=;#\[\]<>]+?)\s*=\s*(.*?)\s*$') {
          $k = $Matches[1]; $v = $Matches[2]
          if ($k -notmatch $secret -and $v -match '^(?:[A-Za-z]:\\|\\\\)') { Write-Output ("   " + $k + " = " + (Mask $v)) }
          elseif ($k -match 'ftp|smtp|mail|author|user') { Write-Output ("   " + $k + " = (skryte)") }
        }
      }
    }
}
Write-Output "== Register =="
$regRoots = 'HKCU:\Software\Olympus','HKCU:\Software\OM Digital Solutions','HKCU:\Software\OM SYSTEM','HKLM:\Software\Olympus','HKLM:\Software\OM Digital Solutions','HKLM:\Software\WOW6432Node\Olympus'
foreach ($rk in $regRoots | Where-Object { Test-Path $_ }) {
  Get-ChildItem $rk -Recurse -ErrorAction SilentlyContinue | ForEach-Object {
    $key = $_
    foreach ($n in $key.GetValueNames()) {
      if ($n -match $secret) { continue }
      $v = $key.GetValue($n)
      if ($v -is [string] -and $v -match '^(?:[A-Za-z]:\\|\\\\)') { Write-Output ("   " + (Mask $key.Name) + " : " + $n + " = " + (Mask $v)) }
    }
  }
}
