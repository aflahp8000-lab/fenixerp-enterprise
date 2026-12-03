#!/usr/bin/env bash
set -euo pipefail
key=$(openssl rand -hex 32)
docker run -d --name fenix-ci -p 127.0.0.1:8080:8080 -e DATABASE_PROVIDER=SQLite -e ADMIN_KEY="$key" fenixerp:ci
base=http://127.0.0.1:8080
for i in {1..60}; do if curl -fsS "$base/health"; then break; fi; sleep 2; done
curl -fsS "$base/health"
curl -fsS "$base/" | grep -q FenixERP
api="$base/api/tenants"
request(){ curl -fsS -H "X-Admin-Key: $key" -H 'Content-Type: application/json' "$@"; }
body='{"name":"Demo","code":"DEMO","isActive":true}'
id=$(request -X POST -d "$body" "$api/" | jq -er .id)
request "$api/$id" | jq -e '.name=="Demo"'
request "$api/" | jq -e 'length==1'
request -X PUT -d '{"name":"Updated","code":"DEMO","isActive":false}' "$api/$id" | jq -e '.name=="Updated" and .isActive==false'
test "$(curl -s -o /dev/null -w '%{http_code}' -H "X-Admin-Key: $key" -H 'Content-Type: application/json' -d "$body" "$api/")" = 409
test "$(curl -s -o /dev/null -w '%{http_code}' "$api/")" = 401
request -X DELETE "$api/$id"
test "$(curl -s -o /dev/null -w '%{http_code}' -H "X-Admin-Key: $key" "$api/$id")" = 404
