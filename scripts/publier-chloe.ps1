<#
.SYNOPSIS
  Construit Créno et dépose la démonstration dans le dossier du site IIS (partage \\chloe\inetpub\prvl).

.DESCRIPTION
  1. Compile le widget et le portail de démonstration (UTD 5.0.0 depuis jsDelivr : la 5.1.0b n'y est pas publiée).
  2. Publie Creno.Api et Creno.DemoPortalBff (framework-dependent, .NET 10).
  3. Dépose dans \\chloe\inetpub\prvl :
       .                 le site statique (portail + widget) ; rien d'autre n'est supprimé
       web.config        seulement s'il n'existe pas : il CACHE les dossiers techniques _api et _deploy
       portal-bff\       le BFF (application IIS /portal-bff)
       _api\             l'API (site IIS lié à 127.0.0.1 seulement, jamais servie par le site public)
       _deploy\          le script d'installation
  Les fichiers appsettings.Production.json (clé API) du serveur ne sont jamais écrasés ni supprimés. Pour une mise à jour d'une
  application déjà démarrée, app_offline.htm la décharge le temps de la copie (IIS verrouille les DLL).

  Ensuite, sur chloe et en administrateur :  C:\inetpub\prvl\_deploy\Install-CrenoIIS.ps1
#>
[CmdletBinding()]
param(
    [string] $Partage = '\\chloe\inetpub',
    [string] $SiteDossier = 'prvl',
    [string] $UtdBase = 'https://cdn.jsdelivr.net/gh/MTESSDev/utd-webcomponents@5.0.0/dist'
)
$ErrorActionPreference = 'Stop'
# Les commandes natives (npm, vite, dotnet) écrivent des avertissements sur la sortie d'erreur : seul leur code de sortie fait échouer le script.
function Executer([scriptblock] $commande, [string] $echec) {
    $avant = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try { & $commande 2>&1 | ForEach-Object { "$_" } | Out-Host } finally { $ErrorActionPreference = $avant }
    if ($LASTEXITCODE -ne 0) { throw $echec }
}
function Deposer([string] $source, [string] $cible, [string[]] $conserver = @()) {
    # Miroir d'un sous-dossier. Une application déjà installée est déchargée (app_offline.htm) le temps de la copie.
    $offline = Join-Path $cible 'app_offline.htm'
    $dejaInstallee = Test-Path (Join-Path $cible 'web.config')
    if ($dejaInstallee) { Set-Content $offline '<html><body>Mise à jour en cours…</body></html>' -Encoding UTF8; Start-Sleep -Seconds 4 }
    try {
        $args = @($source, $cible, '/MIR', '/NFL', '/NDL', '/NJH', '/NJS', '/NP', '/XF', 'appsettings.Production.json', 'app_offline.htm') + $conserver
        & robocopy @args | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "robocopy échoué ($LASTEXITCODE) vers $cible" }
    } finally { if ($dejaInstallee) { Remove-Item $offline -Force -ErrorAction SilentlyContinue } }
}

$racine = Split-Path $PSScriptRoot -Parent
$sortie = Join-Path $racine 'artifacts\chloe'
$site = Join-Path $Partage $SiteDossier
if (-not (Test-Path $site)) { throw "Introuvable : $site" }
try { $t = Join-Path $site '.creno-test'; Set-Content $t 'x' -ErrorAction Stop; Remove-Item $t -Force } catch { throw "Écriture refusée sur $site : $($_.Exception.Message)" }

Write-Host '== Front (widget + portail de démonstration)'
Push-Location (Join-Path $racine 'frontend')
$env:VITE_UTD_BASE = $UtdBase
try {
    Executer { npm run build -w '@creno/widget' } 'build du widget échoué'
    Executer { npm run build -w '@creno/demo-portal' } 'build du portail échoué'
} finally { Pop-Location; Remove-Item Env:\VITE_UTD_BASE -ErrorAction SilentlyContinue }

Write-Host '== Publication .NET (API et BFF)'
Remove-Item $sortie -Recurse -Force -ErrorAction SilentlyContinue
Executer { dotnet publish (Join-Path $racine 'src\Creno.Api') -c Release -o (Join-Path $sortie 'api') --nologo } 'publish API échoué'
Executer { dotnet publish (Join-Path $racine 'src\Creno.DemoPortalBff') -c Release -o (Join-Path $sortie 'bff') --nologo } 'publish BFF échoué'
# Aucun fichier de configuration de développement sur le serveur.
foreach ($d in 'api', 'bff') { Remove-Item (Join-Path $sortie "$d\appsettings.Development.json") -Force -ErrorAction SilentlyContinue }

Write-Host "== Site statique -> $site"
& robocopy (Join-Path $racine 'frontend\apps\demo-portal\dist') $site /E /NFL /NDL /NJH /NJS /NP | Out-Null   # PAS de /MIR : on ne supprime rien d'autre
if ($LASTEXITCODE -ge 8) { throw "robocopy du site échoué ($LASTEXITCODE)" }

$webConfig = Join-Path $site 'web.config'
if (-not (Test-Path $webConfig)) {
    Copy-Item (Join-Path $racine 'deploy\iis\web.config.racine') $webConfig
    Write-Host '   web.config créé (cache _api et _deploy).'
} else { Write-Host '   web.config existant conservé.' }

Write-Host '== BFF -> portal-bff\'
Deposer (Join-Path $sortie 'bff') (Join-Path $site 'portal-bff')
Write-Host '== API -> _api\'
Deposer (Join-Path $sortie 'api') (Join-Path $site '_api')
Write-Host '== Script d''installation -> _deploy\'
New-Item -ItemType Directory -Force (Join-Path $site '_deploy') | Out-Null
Copy-Item (Join-Path $racine 'deploy\iis\*.ps1') (Join-Path $site '_deploy') -Force

Write-Host "`nPrêt. Sur chloe, en administrateur :`n  C:\inetpub\prvl\_deploy\Install-CrenoIIS.ps1                      (HTTP derrière le nginx frontal)`n  C:\inetpub\prvl\_deploy\Install-CrenoIIS.ps1 -CertThumbprint <empreinte>   (HTTPS directement sur IIS)" -ForegroundColor Cyan
