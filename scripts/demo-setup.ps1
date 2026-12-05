<#
.SYNOPSIS
Sets up local API user-secrets for the InternHub demo.

.DESCRIPTION
Run from the repository root with Windows PowerShell or PowerShell 7:
    .\scripts\demo-setup.ps1

Enter three demo-only passwords at the masked prompts and keep them in a
password manager. Use at least six characters with upper and lower case,
a digit, and a symbol. Existing nonempty password settings are reused.

    Student    student01@demo.test through student12@demo.test
    Recruiter  recruiter01@demo.test and recruiter02@demo.test
    Admin      admin@demo.test

The script configures AIHistory:Fingerprint:CurrentKeyVersion and the
corresponding AIHistory:Fingerprint:Keys:<version> in user-secrets.
It generates a random 32-byte Base64 key when needed and preserves an existing
valid key. AIHistory:Retention:Days and AIHistory:Evaluation:ConsentVersion
get demo defaults when unset. Ai:Provider is set to Baseline and
Ai:Fallback:Enabled to true. For Ollama, set Ai__Provider, Ai__Ollama__Endpoint
and Ai__Ollama__Model in the shell that starts the API.

In a dedicated shell, choose a fresh local SQLite path and opt in to S0.7:
    $demoDb = Join-Path ([IO.Path]::GetTempPath()) "internhub-demo-$([guid]::NewGuid().ToString('N')).db"
    $env:ConnectionStrings__InternHub = "Data Source=$demoDb"
    $env:DOTNET_ENVIRONMENT = 'Development'
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:Seed__DemoData = 'true'
    dotnet run --project src/InternHub.Api/InternHub.Api.csproj --no-launch-profile -- --urls http://127.0.0.1:5187

Restart with the same shell and database path to reuse the existing rows.
Seed:DemoData defaults to false. Close the demo shell when finished.
The first offer has one seat and two submitted candidacies. Student 01 has a
shortlisted candidacy, and student 12 has no candidacies. Use AccountId from
DemoSeedIds for support impersonation.
#>

[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\InternHub.Api\InternHub.Api.csproj'

$secretLines = & dotnet user-secrets list --json --project $project 2>$null
if ($LASTEXITCODE -ne 0) {
    throw 'Could not read the API user-secrets.'
}

$secretBlock = [regex]::Match(($secretLines -join "`n"), '(?s)//BEGIN\s*(\{.*\})\s*//END')
if (!$secretBlock.Success) {
    throw 'Could not read the API user-secrets JSON.'
}

try {
    $existing = ConvertFrom-Json -InputObject $secretBlock.Groups[1].Value
} catch {
    throw 'Could not parse the API user-secrets JSON.'
}

function Read-ExistingSecret([string] $name) {
    $property = $existing.PSObject.Properties[$name]
    if ($null -ne $property) {
        return [string] $property.Value
    }
}

$settings = @{
    'Ai:Provider' = 'Baseline'
    'Ai:Fallback:Enabled' = 'true'
}

foreach ($role in @('Student', 'Recruiter', 'Admin')) {
    $passwordKey = "Seed:DemoPasswords:$role"
    if ([string]::IsNullOrWhiteSpace((Read-ExistingSecret $passwordKey))) {
        $securePassword = Read-Host "Demo password for $role" -AsSecureString
        try {
            $password = [Net.NetworkCredential]::new('', $securePassword).Password
            if ($password.Length -lt 6 -or $password -cnotmatch '[a-z]' -or $password -cnotmatch '[A-Z]' -or
                $password -notmatch '[0-9]' -or $password -notmatch '[^a-zA-Z0-9]') {
                throw "The demo password for $role does not satisfy the Identity password rules."
            }

            $settings[$passwordKey] = $password
        } finally {
            $securePassword.Dispose()
            $password = $null
        }
    }
}

$versionSetting = 'AIHistory:Fingerprint:CurrentKeyVersion'
$currentVersion = Read-ExistingSecret $versionSetting
if ([string]::IsNullOrWhiteSpace($currentVersion)) {
    $currentVersion = '1'
    $settings[$versionSetting] = $currentVersion
}

$versionNumber = 0
if (![int]::TryParse($currentVersion, [ref] $versionNumber) -or $versionNumber -le 0) {
    throw 'AIHistory:Fingerprint:CurrentKeyVersion must be a positive integer.'
}

$keySetting = "AIHistory:Fingerprint:Keys:$versionNumber"
$currentKey = Read-ExistingSecret $keySetting
if ([string]::IsNullOrWhiteSpace($currentKey)) {
    $keyBytes = New-Object byte[] 32
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $random.GetBytes($keyBytes)
        $settings[$keySetting] = [Convert]::ToBase64String($keyBytes)
    } finally {
        $random.Dispose()
        [Array]::Clear($keyBytes, 0, $keyBytes.Length)
    }
} else {
    try {
        $keyBytes = [Convert]::FromBase64String($currentKey)
    } catch [FormatException] {
        throw 'The configured fingerprint key must be Base64.'
    }

    try {
        if ($keyBytes.Length -lt 32 -or @($keyBytes | Where-Object { $_ -ne 0 }).Count -eq 0) {
            throw 'Configure a randomly generated fingerprint key of at least 32 bytes.'
        }
    } finally {
        [Array]::Clear($keyBytes, 0, $keyBytes.Length)
    }
}

$retention = Read-ExistingSecret 'AIHistory:Retention:Days'
if ([string]::IsNullOrWhiteSpace($retention)) {
    $settings['AIHistory:Retention:Days'] = '30'
} else {
    $retentionDays = 0
    if (![int]::TryParse($retention, [ref] $retentionDays) -or $retentionDays -le 0) {
        throw 'AIHistory:Retention:Days must be a positive integer.'
    }
}

if ([string]::IsNullOrWhiteSpace((Read-ExistingSecret 'AIHistory:Evaluation:ConsentVersion'))) {
    $settings['AIHistory:Evaluation:ConsentVersion'] = 'demo-consent-v1'
}

$settings | ConvertTo-Json -Compress | & dotnet user-secrets set --project $project *> $null
if ($LASTEXITCODE -ne 0) {
    throw 'Could not save the demo user-secrets.'
}

Write-Output 'Demo user-secrets configured. See Get-Help .\scripts\demo-setup.ps1 -Full for isolated startup.'
