<#
.SYNOPSIS
  Installe Créno (démo, données en mémoire, sans SQL Server) sur un serveur IIS Windows.

.DESCRIPTION
  À exécuter SUR le serveur IIS (chloe), en administrateur, après `scripts\publier-chloe.ps1` qui dépose les fichiers dans le
  dossier du site. Le script est idempotent : on peut le relancer pour mettre à jour (les secrets existants sont conservés).

  Disposition (tout est dans C:\inetpub\prvl) :
    C:\inetpub\prvl                 site statique « prvl » (portail de démo + widget), lié à prvl.infologique.net
    C:\inetpub\prvl\portal-bff      application IIS /portal-bff : le BFF du portail (Creno.DemoPortalBff)
    C:\inetpub\prvl\_api            site « creno-api » lié à 127.0.0.1:5006 UNIQUEMENT : Creno.Api. Le site public ne sert JAMAIS ce
                                     dossier : le web.config de la racine cache les segments _api et _deploy (404).
    C:\inetpub\prvl\_deploy         ce script

  Sécurité : l'API n'est appelée que par le BFF (clé API aléatoire générée ici, jamais dans le dépôt) ; l'administration de
  l'API est désactivée (Auth:Mode=ApiKey) ; Microsoft Graph est simulé ; les données vivent en mémoire (perdues à chaque recyclage).

.PARAMETER CertThumbprint
  Empreinte d'un certificat du magasin LocalMachine\My pour la liaison HTTPS. Sans lui, seule la liaison HTTP est créée
  (par exemple si le TLS est terminé par le nginx frontal).

.PARAMETER InstallHostingBundle
  Télécharge et installe le « .NET 10 Hosting Bundle » officiel (aka.ms) s'il manque. Nécessite Internet et un redémarrage d'IIS.

.PARAMETER RegenererCle
  Génère une nouvelle clé API (BFF et API) même si elle existe déjà.

.PARAMETER DryRun
  Affiche ce qui serait fait sans rien modifier.
#>
#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [string] $SiteName = 'prvl',
    [string] $HostName = 'prvl.infologique.net',
    [string] $SitePath = 'C:\inetpub\prvl',
    [string] $ApiSiteName = 'creno-api',
    [string] $ApiPath = '',
    [int]    $ApiPort = 5006,
    [string] $CertThumbprint = '',
    [switch] $InstallHostingBundle,
    [switch] $RegenererCle,
    [switch] $DryRun
)

$ErrorActionPreference = 'Stop'
$BffPath = Join-Path $SitePath 'portal-bff'
if (-not $ApiPath) { $ApiPath = Join-Path $SitePath '_api' }

function Info($m)  { Write-Host "  $m" }
function Etape($m) { Write-Host "`n== $m" -ForegroundColor Cyan }
function Faire([string] $description, [scriptblock] $action) {
    if ($DryRun) { Write-Host "  [simulation] $description" -ForegroundColor DarkYellow } else { Info $description; & $action }
}

# ───────────────────────── 1. Prérequis ─────────────────────────
Etape 'Vérification des prérequis'
if (-not (Get-Service W3SVC -ErrorAction SilentlyContinue)) { throw "IIS (service W3SVC) n'est pas installé sur ce serveur." }
Import-Module WebAdministration -ErrorAction Stop
if (-not (Test-Path $SitePath)) { throw "Le dossier du site est introuvable : $SitePath" }
foreach ($d in @(@($BffPath, 'Creno.DemoPortalBff.dll'), @($ApiPath, 'Creno.Api.dll'))) {
    if (-not (Test-Path (Join-Path $d[0] $d[1]))) { throw "Fichiers introuvables : $(Join-Path $d[0] $d[1]). Lancez d'abord scripts\publier-chloe.ps1 depuis le poste de développement." }
}
if (-not (Test-Path (Join-Path $SitePath 'web.config'))) {
    throw "web.config absent de $SitePath : il cache les dossiers _api et _deploy. Lancez d'abord scripts\publier-chloe.ps1."
}
Info 'Fichiers déployés et web.config de la racine : présents.'

$ancm = Join-Path $env:ProgramFiles 'IIS\Asp.Net Core Module\V2\aspnetcorev2.dll'
$aspnet10 = & { try { (& dotnet --list-runtimes 2>$null) -match 'Microsoft\.AspNetCore\.App 10\.' } catch { $false } }
if (-not (Test-Path $ancm) -or -not $aspnet10) {
    if ($InstallHostingBundle) {
        Faire "Téléchargement et installation du .NET 10 Hosting Bundle (aka.ms/dotnet/10.0/dotnet-hosting-win.exe)" {
            $exe = Join-Path $env:TEMP 'dotnet-hosting-10-win.exe'
            Invoke-WebRequest -UseBasicParsing 'https://aka.ms/dotnet/10.0/dotnet-hosting-win.exe' -OutFile $exe
            $p = Start-Process $exe -ArgumentList '/install', '/quiet', '/norestart' -Wait -PassThru
            if ($p.ExitCode -notin 0, 3010) { throw "L'installation du Hosting Bundle a échoué (code $($p.ExitCode))." }
            Info 'Redémarrage d''IIS pour charger le module ASP.NET Core.'
            & iisreset | Out-Null
        }
    } else {
        throw @"
Le module ASP.NET Core (IIS) pour .NET 10 est absent (module V2 : $(Test-Path $ancm) ; runtime ASP.NET Core 10 : $aspnet10).
Installez le « .NET 10 Hosting Bundle » (https://dotnet.microsoft.com/download/dotnet/10.0, rubrique « Hosting Bundle »)
ou relancez ce script avec -InstallHostingBundle (Internet requis).
"@
    }
}
Info 'Module ASP.NET Core (V2) et runtime .NET 10 : présents.'

# ───────────────────────── 2. Secrets (hors dépôt) ─────────────────────────
Etape 'Configuration et clé API'
$apiConf = Join-Path $ApiPath 'appsettings.Production.json'
$bffConf = Join-Path $BffPath 'appsettings.Production.json'

function Nouvelle-Cle { $b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); ([Convert]::ToBase64String($b)).TrimEnd('=').Replace('+', '-').Replace('/', '_') }

if ($RegenererCle -or -not (Test-Path $apiConf) -or -not (Test-Path $bffConf)) {
    $cle = Nouvelle-Cle
    $api = [ordered]@{
        Database = @{ Provider = 'Memory' }
        Auth     = @{ Mode = 'ApiKey'; ApiKeys = @(@{ Name = 'bff-portail-demo'; Key = $cle }) }
        Graph    = @{ UseFake = $true }
    }
    $bff = [ordered]@{
        Creno  = @{
            BaseUrl  = "http://127.0.0.1:$ApiPort"
            ApiKey   = $cle
            Autorises = @(@{ EquipeCode = 'EQUIPE_A'; ProfilCodes = @('OE', 'SUIVI_30', 'ORIENTATION'); BureauCodes = @('001', '342', '215') })
        }
        Demo   = @{
            Enabled = $true
            Clients = @(
                @{ Id = 'CLI-1001'; Nom = 'Marie Tremblay'; Courriel = 'marie.tremblay@exemple.test' },
                @{ Id = 'CLI-1002'; Nom = 'Jean Gagnon';    Courriel = 'jean.gagnon@exemple.test' },
                @{ Id = 'CLI-1003'; Nom = 'Sophie Roy';     Courriel = 'sophie.roy@exemple.test' })
        }
        Portal = @{ FaireConfianceAuxEnTetesProxy = $true }  # le TLS peut être terminé par le nginx frontal
    }
    Faire "écriture de $apiConf et $bffConf (clé API aléatoire de 256 bits, non affichée)" {
        $api | ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 $apiConf
        $bff | ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 $bffConf
    }
} else {
    Info 'Configuration existante conservée (utilisez -RegenererCle pour la renouveler).'
}

# ───────────────────────── 3. Pools d'applications ─────────────────────────
Etape "Pools d'applications"
foreach ($pool in 'creno-api', 'creno-bff') {
    Faire "pool « $pool » (sans code managé, toujours démarré, sans recyclage périodique : les données vivent en mémoire)" {
        if (-not (Test-Path "IIS:\AppPools\$pool")) { New-WebAppPool -Name $pool | Out-Null }
        Set-ItemProperty "IIS:\AppPools\$pool" managedRuntimeVersion ''
        Set-ItemProperty "IIS:\AppPools\$pool" startMode 'AlwaysRunning'
        Set-ItemProperty "IIS:\AppPools\$pool" processModel.idleTimeout ([TimeSpan]::Zero)
        Set-ItemProperty "IIS:\AppPools\$pool" recycling.periodicRestart.time ([TimeSpan]::Zero)
    }
}

# ───────────────────────── 4. Sites et application ─────────────────────────
Etape 'Sites IIS'
Faire "site « $ApiSiteName » : $ApiPath sur 127.0.0.1:$ApiPort (boucle locale seulement)" {
    if (-not (Test-Path "IIS:\Sites\$ApiSiteName")) {
        New-Website -Name $ApiSiteName -PhysicalPath $ApiPath -ApplicationPool 'creno-api' -IPAddress '127.0.0.1' -Port $ApiPort | Out-Null
    } else {
        Set-ItemProperty "IIS:\Sites\$ApiSiteName" physicalPath $ApiPath
        Set-ItemProperty "IIS:\Sites\$ApiSiteName" applicationPool 'creno-api'
    }
    Set-ItemProperty "IIS:\Sites\$ApiSiteName" -Name applicationDefaults.preloadEnabled -Value $true
}

Faire "site « $SiteName » : $SitePath, liaison HTTP pour $HostName" {
    if (-not (Test-Path "IIS:\Sites\$SiteName")) {
        New-Website -Name $SiteName -PhysicalPath $SitePath -HostHeader $HostName -Port 80 | Out-Null
    } elseif (-not (Get-WebBinding -Name $SiteName -Protocol http -HostHeader $HostName -ErrorAction SilentlyContinue)) {
        New-WebBinding -Name $SiteName -Protocol http -Port 80 -HostHeader $HostName | Out-Null
    }
}
if ($CertThumbprint) {
    Faire "liaison HTTPS pour $HostName (certificat $CertThumbprint)" {
        if (-not (Test-Path "Cert:\LocalMachine\My\$CertThumbprint")) { throw "Certificat introuvable dans LocalMachine\My : $CertThumbprint" }
        if (-not (Get-WebBinding -Name $SiteName -Protocol https -HostHeader $HostName -ErrorAction SilentlyContinue)) {
            New-WebBinding -Name $SiteName -Protocol https -Port 443 -HostHeader $HostName -SslFlags 1 | Out-Null  # SNI
        }
        (Get-WebBinding -Name $SiteName -Protocol https -HostHeader $HostName).AddSslCertificate($CertThumbprint, 'my')
    }
} else {
    Info 'Pas de certificat fourni : liaison HTTPS non créée (normal si le TLS est terminé par le nginx frontal).'
}

Faire "application « /portal-bff » (BFF) dans le site $SiteName" {
    if (-not (Get-WebApplication -Site $SiteName -Name 'portal-bff' -ErrorAction SilentlyContinue)) {
        New-WebApplication -Site $SiteName -Name 'portal-bff' -PhysicalPath $BffPath -ApplicationPool 'creno-bff' | Out-Null
    } else {
        Set-ItemProperty "IIS:\Sites\$SiteName\portal-bff" physicalPath $BffPath
        Set-ItemProperty "IIS:\Sites\$SiteName\portal-bff" applicationPool 'creno-bff'
    }
}

# ───────────────────────── 5. Droits ─────────────────────────
Etape 'Droits sur les dossiers'
foreach ($pair in @(@('creno-api', $ApiPath), @('creno-bff', $BffPath))) {
    Faire "lecture/exécution pour IIS AppPool\$($pair[0]) sur $($pair[1])" {
        & icacls $pair[1] /grant "IIS AppPool\$($pair[0]):(OI)(CI)RX" /T /C | Out-Null
    }
}

# ───────────────────────── 6. Démarrage et vérifications ─────────────────────────
Etape 'Démarrage et vérifications'
Faire 'recyclage des pools et démarrage des sites' {
    foreach ($pool in 'creno-api', 'creno-bff') { Restart-WebAppPool $pool }
    foreach ($s in $ApiSiteName, $SiteName) {
        # Start-Website échoue (0x800700B7) si le site tourne déjà : on ne le démarre que s'il est arrêté.
        if ((Get-WebsiteState -Name $s).Value -ne 'Started') {
            try { Start-Website -Name $s -ErrorAction Stop }
            catch { Write-Host "  AVERTISSEMENT : le site « $s » ne démarre pas : $($_.Exception.Message) (conflit de liaison / port ?)" -ForegroundColor Yellow }
        }
    }
    Start-Sleep -Seconds 5
}
if (-not $DryRun) {
    function Tester($libelle, $url, $entetes = @{}) {
        try { $r = Invoke-WebRequest -UseBasicParsing $url -Headers $entetes -TimeoutSec 20; Write-Host ("  OK   {0,-34} HTTP {1}  {2}" -f $libelle, $r.StatusCode, $r.Content.Substring(0, [Math]::Min(60, $r.Content.Length)).Replace("`n", ' ')) -ForegroundColor Green }
        catch { Write-Host ("  ECHEC {0,-33} {1}" -f $libelle, $_.Exception.Message) -ForegroundColor Red }
    }
    Tester 'API (boucle locale) /health' "http://127.0.0.1:$ApiPort/health"
    Tester 'BFF  /portal-bff/health' 'http://127.0.0.1/portal-bff/health' @{ Host = $HostName }
    Tester 'BFF  /portal-bff/session' 'http://127.0.0.1/portal-bff/session' @{ Host = $HostName }
    Tester 'Portail /' 'http://127.0.0.1/' @{ Host = $HostName }
    foreach ($chemin in '/_api/Creno.Api.dll', '/_api/appsettings.Production.json', '/_deploy/Install-CrenoIIS.ps1', '/portal-bff/appsettings.Production.json') {
        try { $r = Invoke-WebRequest -UseBasicParsing "http://127.0.0.1$chemin" -Headers @{ Host = $HostName } -TimeoutSec 20; Write-Host ("  ECHEC {0,-45} servi publiquement (HTTP {1}) !" -f $chemin, $r.StatusCode) -ForegroundColor Red }
        catch { $code = [int]$_.Exception.Response.StatusCode; Write-Host ("  OK   {0,-45} refusé (HTTP {1})" -f $chemin, $code) -ForegroundColor Green }
    }
}

Write-Host "`nTerminé. Les fichiers de configuration (avec la clé API) sont dans :`n  $apiConf`n  $bffConf`nIls ne sont pas dans le dépôt et ne sont pas écrasés par les mises à jour." -ForegroundColor Cyan
