#!/usr/bin/env bash
# Applies pending database migrations of one app stack through its migration function (inside the VPC).
# Takes an RDS snapshot first when there is something to apply. Used by .github/workflows/deploy.yml; also runs by hand:
#   AWS_REGION=ap-southeast-1 scripts/migrate-database.sh job-aggregator-prod
set -euo pipefail
stack="${1:?usage: migrate-database.sh <stack-name>}"
region="${AWS_REGION:-ap-southeast-1}"

output() { # stack, output key
  aws cloudformation describe-stacks --region "$region" --stack-name "$1" \
    --query "Stacks[0].Outputs[?OutputKey=='$2'].OutputValue" --output text
}

invoke() { # payload, result file
  aws lambda invoke --region "$region" --function-name "$function" --cli-binary-format raw-in-base64-out \
    --cli-read-timeout 320 --payload "$1" "$2" > invoke-meta.json
  if grep -q '"FunctionError"' invoke-meta.json; then
    echo "::error::Migration function failed:"; cat "$2"; exit 1
  fi
}

function="$(output "$stack" MigrationFunctionName)"
if [ -z "$function" ] || [ "$function" = "None" ]; then
  echo "$stack has no database stack (DatabaseStackName is empty): nothing to migrate."
  exit 0
fi

invoke '{"CheckOnly":true}' pending.json
pending="$(python3 -c 'import json; print(len(json.loads(json.load(open("pending.json")))["Pending"]))')"
if [ "$pending" = "0" ]; then
  echo "No pending migrations."
  exit 0
fi

instance="$(output "$(output "$stack" DatabaseStack)" InstanceId)"
snapshot="${stack}-pre-migration-$(date -u +%Y%m%d-%H%M%S)"
echo "$pending pending migration(s): snapshot $snapshot of $instance first."
aws rds create-db-snapshot --region "$region" --db-instance-identifier "$instance" --db-snapshot-identifier "$snapshot" > /dev/null
aws rds wait db-snapshot-available --region "$region" --db-snapshot-identifier "$snapshot"

invoke '{"CheckOnly":false}' applied.json
cat applied.json; echo
