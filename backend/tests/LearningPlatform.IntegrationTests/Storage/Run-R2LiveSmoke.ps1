<#
.SYNOPSIS
    OB-61 part 4: LIVE smoke test of the R2 file store against a dedicated, NON-PRODUCTION Cloudflare R2 bucket.

.DESCRIPTION
    Order of work (credentials exist only in the last step):
      1. Checks the account id, the bucket name and the environment. Refuses if any LP_R2_TEST_* variable is already
         set, or if an AWS endpoint, profile or config-file override is set.
      2. Builds the test project WITHOUT credentials (build servers disabled, no node reuse).
      3. Asks for the access key id and the secret access key (input hidden; never echoed, printed or written).
      4. Runs only the R2Live tests with "dotnet test --no-build --disable-build-servers" and MSBuild node reuse off,
         so no MSBuild node or compiler server receives the credentials.
      5. In "finally", on every path: removes the credential variables from this session and drops the values.

    Each test deletes only the object keys it generated itself (nothing is listed) and prints the exact keys if any
    cleanup step fails. Close this PowerShell window when you are done.

.PARAMETER AccountId
    The Cloudflare account id (32 lowercase hex digits). Not a secret.

.PARAMETER Bucket
    The dedicated test bucket: a separate "test" name part (for example lp-ob61-test), nothing like "prod" or "live".

.EXAMPLE
    .\Run-R2LiveSmoke.ps1 -AccountId 0123456789abcdef0123456789abcdef -Bucket lp-ob61-test
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)] [string] $AccountId,
    [Parameter(Mandatory = $true)] [string] $Bucket
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$credentialNames = @('LP_R2_TEST_ACCOUNT_ID', 'LP_R2_TEST_BUCKET', 'LP_R2_TEST_ACCESS_KEY_ID', 'LP_R2_TEST_SECRET_ACCESS_KEY')
$exitCode = 2
$accessKeySecure = $null
$secretKeySecure = $null
$previousNodeReuse = $env:MSBUILDDISABLENODEREUSE

function Stop-Smoke([string] $Reason) {
    Write-Host "REFUSED: $Reason" -ForegroundColor Red
    throw 'R2 live smoke test refused.'
}

function Test-CredentialShape([string] $Value) {
    # Same rule as R2FileStorageOptions: 16-256 printable ASCII characters, no whitespace.
    return ($null -ne $Value) -and ($Value.Length -ge 16) -and ($Value.Length -le 256) -and ($Value -cmatch '^[\x21-\x7E]+$')
}

try {
    # ---- 1. checks (no network, no credentials)
    foreach ($name in $credentialNames + @('LP_R2_LIVE')) {
        if (-not [string]::IsNullOrEmpty([Environment]::GetEnvironmentVariable($name))) {
            Stop-Smoke "$name is already set in this session. Open a new PowerShell window: this script asks for the credentials itself, after the build."
        }
    }

    foreach ($name in @('AWS_ENDPOINT_URL', 'AWS_ENDPOINT_URL_S3', 'AWS_PROFILE', 'AWS_CONFIG_FILE', 'AWS_SHARED_CREDENTIALS_FILE')) {
        if (-not [string]::IsNullOrEmpty([Environment]::GetEnvironmentVariable($name))) {
            Stop-Smoke "$name is set in this session; clear it so nothing can redirect or replace the test target."
        }
    }

    if ($AccountId -cnotmatch '^[0-9a-f]{32}$') {
        Stop-Smoke 'AccountId is not a Cloudflare account id (32 lowercase hex digits).'
    }

    if ($Bucket -cnotmatch '^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$' -or $Bucket -cnotmatch '(^|-)test(-|$)' -or $Bucket -match 'prod|live') {
        Stop-Smoke "Bucket '$Bucket' is not a dedicated test bucket: it needs a separate 'test' name part (for example lp-ob61-test) and nothing like 'prod' or 'live'."
    }

    $endpoint = [Uri]"https://$AccountId.r2.cloudflarestorage.com"
    if ($endpoint.Scheme -ne 'https' -or $endpoint.Host -cne "$AccountId.r2.cloudflarestorage.com" -or $endpoint.AbsolutePath -ne '/') {
        Stop-Smoke 'The derived endpoint is not the expected R2 account endpoint.'
    }

    $project = Join-Path $PSScriptRoot '..\LearningPlatform.IntegrationTests.csproj'
    if (-not (Test-Path $project)) {
        Stop-Smoke "Test project not found next to this script: $project"
    }

    # ---- 2. build, with no credentials anywhere in the environment
    $env:MSBUILDDISABLENODEREUSE = '1'
    Write-Host 'Building the test project (no credentials are set yet)...'
    & dotnet build $project --disable-build-servers --nologo -v:minimal
    if ($LASTEXITCODE -ne 0) {
        Stop-Smoke "The build failed (exit code $LASTEXITCODE); nothing was sent to R2."
    }

    # ---- 3. credentials, entered hidden, checked without printing
    Write-Host "Target: bucket '$Bucket' at the account's R2 endpoint (*.r2.cloudflarestorage.com)."
    $accessKeySecure = Read-Host 'R2 access key ID (input hidden)' -AsSecureString
    $secretKeySecure = Read-Host 'R2 secret access key (input hidden)' -AsSecureString
    $accessKey = [System.Net.NetworkCredential]::new('', $accessKeySecure).Password
    $secretKey = [System.Net.NetworkCredential]::new('', $secretKeySecure).Password
    if (-not (Test-CredentialShape $accessKey) -or -not (Test-CredentialShape $secretKey)) {
        Stop-Smoke 'A credential is empty or malformed (16-256 printable characters, no spaces). Nothing was sent.'
    }

    # ---- 4. the live tests only, no build, no build servers
    $env:LP_R2_TEST_ACCOUNT_ID = $AccountId
    $env:LP_R2_TEST_BUCKET = $Bucket
    $env:LP_R2_TEST_ACCESS_KEY_ID = $accessKey
    $env:LP_R2_TEST_SECRET_ACCESS_KEY = $secretKey
    $accessKey = $null
    $secretKey = $null
    $env:LP_R2_LIVE = '1'

    & dotnet test $project --no-build --disable-build-servers --nologo --filter 'Category=R2Live' --logger 'console;verbosity=detailed'
    $exitCode = $LASTEXITCODE
    if ($exitCode -eq 0) {
        Write-Host 'R2 live smoke test PASSED. Each test confirmed its generated keys were deleted.' -ForegroundColor Green
    }
    else {
        Write-Host "R2 live smoke test FAILED (exit code $exitCode). See the output above; any leftover keys are printed under CLEANUP PROBLEMS." -ForegroundColor Red
    }
}
finally {
    # ---- 5. every path: no credential stays in this session's environment
    foreach ($name in $credentialNames + @('LP_R2_LIVE')) {
        Remove-Item "Env:$name" -ErrorAction SilentlyContinue
    }

    if ($null -eq $previousNodeReuse) {
        Remove-Item Env:MSBUILDDISABLENODEREUSE -ErrorAction SilentlyContinue
    }
    else {
        $env:MSBUILDDISABLENODEREUSE = $previousNodeReuse
    }

    $accessKey = $null
    $secretKey = $null
    if ($null -ne $accessKeySecure) { $accessKeySecure.Dispose() }
    if ($null -ne $secretKeySecure) { $secretKeySecure.Dispose() }
    Write-Host 'The R2 test variables were removed from this PowerShell session. Close this window when you are done.'
}

exit $exitCode
