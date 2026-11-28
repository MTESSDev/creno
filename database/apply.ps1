<#
  Applique le schéma et le seed de Créno sur SQL Server (LocalDB par défaut).

  .\database\apply.ps1                 # crée la base Creno si absente, applique schéma + seed
  .\database\apply.ps1 -Reset          # supprime et recrée la base (perte de données)
  .\database\apply.ps1 -Server "." -Database CrenoDev
#>
param(
    [string] $Server = '(localdb)\MSSQLLocalDB',
    [string] $Database = 'Creno',
    [switch] $Reset,
    [switch] $SansSeed
)
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot

function Invoke-Sql([string] $db, [string] $file, [string] $query) {
    $args = @('-S', $Server, '-d', $db, '-E', '-C', '-b', '-I', '-f', '65001')
    if ($file) { $args += @('-i', $file) } else { $args += @('-Q', $query) }
    & sqlcmd @args
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd a échoué (code $LASTEXITCODE)" }
}

if ($Server -like '(localdb)*') { & sqllocaldb start MSSQLLocalDB | Out-Null }

if ($Reset) {
    Invoke-Sql 'master' $null "IF DB_ID(N'$Database') IS NOT NULL BEGIN ALTER DATABASE [$Database] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$Database]; END"
}
Invoke-Sql 'master' $null "IF DB_ID(N'$Database') IS NULL CREATE DATABASE [$Database]"
Invoke-Sql $Database (Join-Path $dir '001_schema.sql') $null
if (-not $SansSeed) { Invoke-Sql $Database (Join-Path $dir '002_seed.sql') $null }
Write-Host "Base $Database prête sur $Server."
