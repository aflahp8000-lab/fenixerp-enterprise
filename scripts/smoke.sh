#!/usr/bin/env bash
set -euo pipefail
key=$(openssl rand -hex 32)
docker run -d --name fenix-ci -p 127.0.0.1:8080:8080 -e DATABASE_PROVIDER=SQLite -e JWT_KEY="$key" fenixerp:ci
base=http://127.0.0.1:8080
for i in {1..60}; do
  if curl -fsS "$base/health" >/dev/null 2>&1; then break; fi
  sleep 2
done
curl -fsS "$base/health" | jq -e '.status=="healthy"'
curl -fsS "$base/" | grep -q FenixERP

register() {
  curl -fsS -H 'Content-Type: application/json' -d "$1" "$base/api/auth/register"
}
authed() {
  local token="$1"; shift
  curl -fsS -H "Authorization: Bearer $token" -H 'Content-Type: application/json' "$@"
}
status() {
  curl -s -o /dev/null -w '%{http_code}' "$@"
}

user1=$(register '{"fullName":"Test One","email":"one@example.com","password":"TestingPass123!"}')
token1=$(echo "$user1" | jq -er '.token')
test -n "$token1"
login=$(curl -fsS -H 'Content-Type: application/json' -d '{"email":"one@example.com","password":"TestingPass123!"}' "$base/api/auth/login")
test -n "$(echo "$login" | jq -er '.token')"
test "$(status -H 'Content-Type: application/json' -d '{"email":"one@example.com","password":"WRONGPASSWORD"}' "$base/api/auth/login")" = 401
test "$(status -H 'Content-Type: application/json' -d '{"fullName":"Again","email":"one@example.com","password":"TestingPass123!"}' "$base/api/auth/register")" = 409

user2=$(register '{"fullName":"Test Two","email":"two@example.com","password":"TestingPass123!"}')
token2=$(echo "$user2" | jq -er '.token')
test "$(status "$base/api/tenants/")" = 401

body='{"name":"Demo","code":"DEMO","isActive":true}'
id=$(authed "$token1" -X POST -d "$body" "$base/api/tenants/" | jq -er '.id')
authed "$token1" "$base/api/tenants/$id" | jq -e '.name=="Demo"'
authed "$token1" "$base/api/tenants/" | jq -e 'length==1'
authed "$token1" -X PUT -d '{"name":"Updated","code":"DEMO","isActive":false}' "$base/api/tenants/$id" | jq -e '.name=="Updated" and .isActive==false'
test "$(status -H "Authorization: Bearer $token1" -H 'Content-Type: application/json' -d "$body" "$base/api/tenants/")" = 409
test "$(status -H "Authorization: Bearer $token2" "$base/api/tenants/$id")" = 404
test "$(status -X DELETE -H "Authorization: Bearer $token2" "$base/api/tenants/$id")" = 404
authed "$token2" "$base/api/tenants/" | jq -e 'length==0'
authed "$token2" -X POST -d "$body" "$base/api/tenants/" | jq -e '.code=="DEMO"'
authed "$token1" -X DELETE "$base/api/tenants/$id"
test "$(status -H "Authorization: Bearer $token1" "$base/api/tenants/$id")" = 404
