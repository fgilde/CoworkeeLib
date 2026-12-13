# Publishes the Visual Studio extension to the Visual Studio Marketplace (publisher fgilde) without a personal access token:
# the Azure CLI's Microsoft Entra token for Azure DevOps (resource 499b84ac-1321-427f-aa17-267ca6975798) is accepted by VsixPublisher.
# The sign-in lives in its own folder (default ~/.coworkee/azure-marketplace), so the machine's other Azure CLI sign-in stays as it is:
#   $env:AZURE_CONFIG_DIR = "$HOME/.coworkee/azure-marketplace"; az login   (the account that owns the publisher)
# Without -VsixPath the .vsix of the newest ide-v* GitHub release is published.
param(
	[string]$VsixPath,
	[string]$AzureConfigDir = (Join-Path $HOME '.coworkee/azure-marketplace')
)
$ErrorActionPreference = 'Stop'
$env:AZURE_CONFIG_DIR = $AzureConfigDir
$account = az account show --query user.name -o tsv 2>$null
if (-not $account) { throw "No Azure CLI sign-in in $AzureConfigDir. Run: `$env:AZURE_CONFIG_DIR = '$AzureConfigDir'; az login --allow-no-subscriptions" }
Write-Host "Publishing as $account"

if (-not $VsixPath) {
	$release = gh release list -R fgilde/CoworkeeLib --exclude-pre-releases --exclude-drafts --limit 50 --json tagName --jq '[.[] | select(.tagName | startswith("ide-v"))][0].tagName'
	if (-not $release) { throw 'No ide-v* release found' }
	$folder = Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName())
	gh release download $release -R fgilde/CoworkeeLib --pattern '*.vsix' --dir $folder
	if ($LASTEXITCODE -ne 0) { throw "Download of $release failed" }
	$VsixPath = (Get-ChildItem $folder -Filter *.vsix | Select-Object -First 1).FullName
}

$token = az account get-access-token --resource 499b84ac-1321-427f-aa17-267ca6975798 --query accessToken -o tsv
if (-not $token) { throw 'No Azure DevOps token' }
$installation = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -property installationPath
$publisher = Join-Path $installation 'VSSDK\VisualStudioIntegration\Tools\Bin\VsixPublisher.exe'
& $publisher publish -payload $VsixPath -publishManifest (Join-Path $PSScriptRoot 'publishManifest.json') -personalAccessToken $token -ignoreWarnings 'VSIXValidatorWarning01,VSIXValidatorWarning02'
if ($LASTEXITCODE -ne 0) { throw "VsixPublisher failed with $LASTEXITCODE" }
Write-Host "Published $VsixPath to the Visual Studio Marketplace."
