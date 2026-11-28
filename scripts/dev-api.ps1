<#
  Lance Creno.Api en développement (Auth:Mode=Dev, Graph simulé) sur http://localhost:5006.

  Sur un Windows ARM64, le processus .NET (ARM64) ne peut pas charger LocalDB (x64) : on se connecte donc par le
  canal nommé de l'instance. Ce nom change à chaque démarrage de LocalDB, d'où ce script.
  Sur une machine x64, `dotnet run --project src/Creno.Api` suffit (chaîne de connexion de appsettings.Development.json).
#>
param(
    [string] $Instance = 'MSSQLLocalDB',
    [string] $Database = 'Creno',
    [string] $Urls = 'http://localhost:5006'
)
$ErrorActionPreference = 'Stop'

& sqllocaldb start $Instance | Out-Null
$pipe = (& sqllocaldb info $Instance | Select-String -Pattern 'np:\\\\.*$').Matches.Value
if (-not $pipe) { throw "Canal nommé introuvable pour l'instance LocalDB $Instance." }

# LocalDB s'arrête après quelques minutes d'inactivité et change alors de canal nommé : un ping régulier l'en empêche
# pendant que ce script tourne (le job s'arrête avec lui).
$keepAlive = Start-Job -ScriptBlock {
    param($instance)
    while ($true) { & sqlcmd -S "(localdb)\$instance" -E -C -Q 'SELECT 1' | Out-Null; Start-Sleep -Seconds 60 }
} -ArgumentList $Instance

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__Creno = "Server=$pipe;Database=$Database;Trusted_Connection=True;TrustServerCertificate=True"
Write-Host "LocalDB : $pipe"

try {
    dotnet run --project (Join-Path $PSScriptRoot '..\src\Creno.Api') --no-launch-profile --urls $Urls
}
finally {
    Stop-Job $keepAlive -ErrorAction SilentlyContinue
    Remove-Job $keepAlive -Force -ErrorAction SilentlyContinue
}
