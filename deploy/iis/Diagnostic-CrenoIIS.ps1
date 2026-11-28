<#
.SYNOPSIS
  Diagnostic d'un déploiement Créno sur IIS (erreurs 500). Lecture seule, sauf le démarrage d'essai des applications sur des ports temporaires.

.DESCRIPTION
  À exécuter SUR chloe, en administrateur :  C:\inetpub\prvl\_deploy\Diagnostic-CrenoIIS.ps1
  Copier-coller toute la sortie. Les clés API sont masquées.
#>
[CmdletBinding()]
param(
    [string] $SiteName = 'prvl',
    [string] $ApiSiteName = 'creno-api',
    [string] $SitePath = 'C:\inetpub\prvl'
)
$ErrorActionPreference = 'Continue'
function Titre($t) { Write-Host "`n=== $t" -ForegroundColor Cyan }
function Masquer($s) { ($s -replace '[A-Za-z0-9+/=_-]{24,}', '***') }
Import-Module WebAdministration -ErrorAction SilentlyContinue

Titre 'Machine'
"$([Environment]::OSVersion.VersionString)  64 bits: $([Environment]::Is64BitOperatingSystem)  PowerShell $($PSVersionTable.PSVersion)"

Titre 'Runtimes .NET installés (il faut Microsoft.AspNetCore.App 10.x ET Microsoft.NETCore.App 10.x)'
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { Write-Host 'dotnet est INTROUVABLE dans le PATH : le Hosting Bundle .NET 10 n''est pas installé.' -ForegroundColor Red } else { "dotnet : $dotnet"; & dotnet --list-runtimes }

Titre 'Module ASP.NET Core (ANCM V2)'
$ancm = Get-WebGlobalModule -Name 'AspNetCoreModuleV2' -ErrorAction SilentlyContinue
if ($ancm) { "présent : $($ancm.Image)" } else { Write-Host 'AspNetCoreModuleV2 ABSENT : installer le Hosting Bundle .NET 10 (puis iisreset).' -ForegroundColor Red }
Get-ChildItem 'C:\Program Files\IIS\Asp.Net Core Module\V2' -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Name

Titre 'Pools d''applications'
foreach ($p in 'creno-api', 'creno-bff', $SiteName) {
    $ap = Get-Item "IIS:\AppPools\$p" -ErrorAction SilentlyContinue
    if ($ap) { "{0,-10} état={1} identité={2} clr='{3}' 32bits={4} démarrage={5}" -f $p, $ap.State, $ap.processModel.identityType, $ap.managedRuntimeVersion, $ap.enable32BitAppOnWin64, $ap.startMode }
    else { Write-Host "$p : INTROUVABLE" -ForegroundColor Yellow }
}

Titre 'Sites, liaisons et applications'
Get-Website | Select-Object Name, ID, State, PhysicalPath, @{n = 'Liaisons'; e = { ($_.Bindings.Collection | ForEach-Object { "$($_.protocol) $($_.bindingInformation)" }) -join ' ; ' } } | Format-List | Out-String -Width 200
Get-WebApplication -Site $SiteName | Select-Object path, applicationPool, PhysicalPath | Format-Table -AutoSize | Out-String -Width 200

Titre 'Fichiers déployés'
foreach ($d in "$SitePath\portal-bff", "$SitePath\_api") {
    "{0} : dll={1} web.config={2} appsettings.Production.json={3}" -f $d, (Test-Path "$d\Creno*.dll"), (Test-Path "$d\web.config"), (Test-Path "$d\appsettings.Production.json")
}
Get-Content "$SitePath\portal-bff\appsettings.Production.json" -ErrorAction SilentlyContinue | ForEach-Object { Masquer $_ }

Titre 'Droits (ACL) sur les dossiers'
foreach ($d in "$SitePath\portal-bff", "$SitePath\_api") { "-- $d"; (Get-Acl $d).Access | Select-Object IdentityReference, FileSystemRights | Format-Table -AutoSize | Out-String -Width 200 }

Titre 'Dernières requêtes du site (journal IIS : sc-status / sous-statut / code Win32)'
$id = (Get-Website $SiteName -ErrorAction SilentlyContinue).Id
$dossierLog = "C:\inetpub\logs\LogFiles\W3SVC$id"
$fichier = Get-ChildItem $dossierLog -Filter '*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($fichier) {
    $champs = ((Get-Content $fichier.FullName -TotalCount 10) | Where-Object { $_ -like '#Fields:*' } | Select-Object -First 1) -replace '#Fields: ', ''
    $champs
    Get-Content $fichier.FullName -Tail 40 | Where-Object { $_ -match 'portal-bff' } | Select-Object -Last 8
} else { "aucun journal dans $dossierLog" }

Titre 'Événements Windows récents liés à IIS / ASP.NET Core / .NET (3 dernières heures)'
$depuis = (Get-Date).AddHours(-3)
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $depuis } -ErrorAction SilentlyContinue |
    Where-Object { $_.ProviderName -match 'AspNetCore|\.NET Runtime|Application Error|IIS|ASP\.NET' } | Select-Object -First 8 |
    ForEach-Object { "[{0}] {1} (id {2})`n{3}`n" -f $_.TimeCreated, $_.ProviderName, $_.Id, (Masquer ($_.Message.Substring(0, [Math]::Min(900, $_.Message.Length)))) }
Get-WinEvent -FilterHashtable @{ LogName = 'System'; ProviderName = 'Microsoft-Windows-WAS'; StartTime = $depuis } -ErrorAction SilentlyContinue | Select-Object -First 5 |
    ForEach-Object { "[{0}] WAS (id {1}) {2}" -f $_.TimeCreated, $_.Id, (Masquer $_.Message) }

Titre 'Démarrage direct de chaque application (hors IIS) : montre l''erreur réelle de démarrage'
function Essayer($nom, $dossier, $dll, $port, $urlTest) {
    if (-not $dotnet) { Write-Host "$nom : sauté (dotnet introuvable)"; return }
    $sortie = Join-Path $env:TEMP "creno-diag-$nom.out"; $erreur = Join-Path $env:TEMP "creno-diag-$nom.err"
    $env:ASPNETCORE_URLS = "http://127.0.0.1:$port"; $env:ASPNETCORE_ENVIRONMENT = 'Production'
    $p = Start-Process $dotnet -ArgumentList $dll -WorkingDirectory $dossier -PassThru -WindowStyle Hidden -RedirectStandardOutput $sortie -RedirectStandardError $erreur
    Start-Sleep -Seconds 9
    if ($p.HasExited) { Write-Host "$nom : le processus s'est ARRÊTÉ (code $($p.ExitCode))" -ForegroundColor Red }
    else {
        try { $r = Invoke-WebRequest -UseBasicParsing "http://127.0.0.1:$port$urlTest" -TimeoutSec 15; Write-Host "$nom : OK HTTP $($r.StatusCode) $($r.Content)" -ForegroundColor Green }
        catch { Write-Host "$nom : démarré mais $urlTest échoue : $($_.Exception.Message)" -ForegroundColor Red }
        Stop-Process $p -Force -ErrorAction SilentlyContinue
    }
    Get-Content $sortie, $erreur -Tail 25 -ErrorAction SilentlyContinue | ForEach-Object { Masquer $_ }
    Remove-Item Env:\ASPNETCORE_URLS, Env:\ASPNETCORE_ENVIRONMENT -ErrorAction SilentlyContinue
}
Essayer 'api' "$SitePath\_api" 'Creno.Api.dll' 5077 '/health'
Essayer 'bff' "$SitePath\portal-bff" 'Creno.DemoPortalBff.dll' 5078 '/portal-bff/health'

Write-Host "`nFin du diagnostic. Copiez toute la sortie ci-dessus." -ForegroundColor Cyan
