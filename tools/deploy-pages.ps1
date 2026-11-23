# Publie dist/ sur Cloudflare Pages (projet "plimpmods", https://plimpmods.pages.dev).
# Le launcher et le mod Quality Of Life y lisent manifest.json pour les mises a jour.
# Prerequis : Node.js, et une connexion Cloudflare (npx wrangler login, une seule fois).
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root "dist"
if (-not (Test-Path (Join-Path $dist "manifest.json"))) { throw "dist/manifest.json missing: run tools/make-release.ps1 first." }
npx --yes wrangler@4 pages deploy $dist --project-name plimpmods --branch main --commit-dirty=true
if ($LASTEXITCODE -ne 0) { throw "deploy failed" }
Write-Host "Published: https://plimpmods.pages.dev/manifest.json"
