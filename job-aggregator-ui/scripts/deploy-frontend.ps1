<#
.SYNOPSIS
  Build the Angular SPA and publish it to the S3 + CloudFront stack hosting.

.DESCRIPTION
  Reads the CloudFormation outputs of the SAM stack, regenerates
  src/environments/environment.production.ts from them, runs a production build,
  uploads dist to the frontend bucket with cache headers, and invalidates CloudFront.

  Prerequisite: the stack was deployed with CreateFrontendHosting=true
  (outputs FrontendBucketName, FrontendDistributionId, FrontendUrl exist).

.EXAMPLE
  ./scripts/deploy-frontend.ps1
  ./scripts/deploy-frontend.ps1 -StackName job-aggregator-dev -Region ap-southeast-1 -SkipBuild
#>
[CmdletBinding()]
param(
  [string]$StackName = 'job-aggregator-prod',
  [string]$Region = 'ap-southeast-1',
  [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$uiRoot = Split-Path -Parent $PSScriptRoot

function Invoke-Aws {
  & aws @args
  if ($LASTEXITCODE -ne 0) { throw "aws $($args -join ' ') failed with exit code $LASTEXITCODE" }
}

# 1. Stack outputs
$json = & aws cloudformation describe-stacks --stack-name $StackName --region $Region --query 'Stacks[0].Outputs' --output json
if ($LASTEXITCODE -ne 0) { throw "Cannot read stack '$StackName' in $Region." }
$out = @{}
foreach ($o in ($json | ConvertFrom-Json)) { $out[$o.OutputKey] = $o.OutputValue }

foreach ($key in 'FrontendBucketName', 'FrontendDistributionId', 'FrontendUrl', 'CognitoUserPoolId', 'CognitoAppClientId', 'CognitoLoginBaseUrl') {
  if (-not $out.ContainsKey($key)) {
    throw "Stack output '$key' is missing. Deploy the stack with CreateFrontendHosting=true first."
  }
}

$frontendUrl = $out['FrontendUrl'].TrimEnd('/')
$cognitoDomain = $out['CognitoLoginBaseUrl'] -replace '^https://', ''

# 2. Production environment (public values only)
$envFile = Join-Path $uiRoot 'src/environments/environment.production.ts'
$envContent = @"
// Production build configuration, swapped in for environment.ts by angular.json (fileReplacements).
// Regenerated from CloudFormation outputs by scripts/deploy-frontend.ps1. Public values only; never put secrets here.
export const environment = {
  apiBaseUrl: '/api/', // same origin: CloudFront forwards /api/* to API Gateway
  cognito: {
    userPoolId: '$($out['CognitoUserPoolId'])',
    userPoolClientId: '$($out['CognitoAppClientId'])',
    domain: '$cognitoDomain',
    redirectSignIn: '$frontendUrl/auth/callback',
    redirectSignOut: '$frontendUrl/',
  },
} as const;
"@
Set-Content -Path $envFile -Value $envContent -Encoding utf8
Write-Host "Wrote $envFile"

# 3. Build
if (-not $SkipBuild) {
  Push-Location $uiRoot
  try {
    npm ci
    if ($LASTEXITCODE -ne 0) { throw 'npm ci failed' }
    npm run build -- --configuration production
    if ($LASTEXITCODE -ne 0) { throw 'ng build failed' }
  } finally { Pop-Location }
}

$dist = Join-Path $uiRoot 'dist/job-aggregator-ui/browser'
if (-not (Test-Path (Join-Path $dist 'index.html'))) { throw "Build output not found at $dist" }

$bucket = "s3://$($out['FrontendBucketName'])"

# 4. Upload: hashed JS/CSS are immutable, other files cache for 1 hour, index.html is never cached.
Invoke-Aws s3 sync $dist $bucket --region $Region --exclude '*' --include '*.js' --include '*.css' --cache-control 'public,max-age=31536000,immutable'
Invoke-Aws s3 sync $dist $bucket --region $Region --exclude 'index.html' --exclude '*.js' --exclude '*.css' --cache-control 'public,max-age=3600'
Invoke-Aws s3 cp (Join-Path $dist 'index.html') "$bucket/index.html" --region $Region --cache-control 'no-cache, no-store, must-revalidate' --content-type 'text/html; charset=utf-8'

# 5. Invalidate the entry document
Invoke-Aws cloudfront create-invalidation --distribution-id $out['FrontendDistributionId'] --paths '/index.html' '/' | Out-Null

Write-Host ""
Write-Host "Deployed to $frontendUrl"
Write-Host "If this is the first deploy, redeploy the SAM stack with FrontendOrigin=$frontendUrl, AuthCallbackUrl=$frontendUrl/auth/callback, AuthLogoutUrl=$frontendUrl/."
