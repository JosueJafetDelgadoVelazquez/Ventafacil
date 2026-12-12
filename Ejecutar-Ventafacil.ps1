$ErrorActionPreference = "Stop"

$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
try {
    [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
}
catch {
}

$repoRoot = $PSScriptRoot
$project = Join-Path $repoRoot "src\Desktop\Ventafacil.Desktop\Ventafacil.Desktop.csproj"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host "No se encontro el SDK de .NET." -ForegroundColor Red
    Write-Host "Instala el SDK de .NET 10 desde: https://dotnet.microsoft.com/download/dotnet/10.0"
    exit 1
}

$sdk10 = dotnet --list-sdks | Where-Object { $_ -match "^10\." }
if (-not $sdk10) {
    Write-Host "No tienes instalado un SDK de .NET 10." -ForegroundColor Red
    Write-Host "Instala el SDK de .NET 10 desde: https://dotnet.microsoft.com/download/dotnet/10.0"
    exit 1
}

if (-not (Test-Path $project)) {
    Write-Host "No se encontro el proyecto: $project" -ForegroundColor Red
    exit 1
}

Set-Location $repoRoot
dotnet build $project --nologo
if ($LASTEXITCODE -ne 0) {
    Write-Host "La compilacion fallo. Corrige los errores anteriores y vuelve a ejecutar." -ForegroundColor Red
    exit $LASTEXITCODE
}

dotnet run --project $project --no-build
$exitCode = $LASTEXITCODE

# 0xE0434352 (-532462766) es el codigo que usa .NET cuando la app se cierra por una excepcion no controlada.
if ($exitCode -eq -532462766 -or $exitCode -eq 3762504530) {
    Write-Host ""
    Write-Host "VentaFacil se cerro por un error no controlado." -ForegroundColor Red
    $crash = Get-WinEvent -FilterHashtable @{ LogName = "Application"; ProviderName = ".NET Runtime"; Level = 2 } -MaxEvents 5 -ErrorAction SilentlyContinue |
        Where-Object { $_.Message -like "*Ventafacil*" } |
        Select-Object -First 1
    if ($crash) {
        Write-Host "Detalle ($($crash.TimeCreated)):" -ForegroundColor Yellow
        $crash.Message -split "`r?`n" | Select-Object -First 8 | ForEach-Object { Write-Host "  $_" }
    }
    else {
        Write-Host "Revisa el Visor de eventos > Registros de Windows > Aplicacion (origen: .NET Runtime)." -ForegroundColor Yellow
    }
}
elseif ($exitCode -ne 0) {
    Write-Host ""
    Write-Host "VentaFacil termino con el codigo $exitCode." -ForegroundColor Red
}

exit $exitCode
