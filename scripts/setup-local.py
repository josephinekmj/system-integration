#!/usr/bin/env python3
"""Local classroom setup. Requires Docker Compose, Python 3 and the .NET 10 SDK."""
import json
import os
from pathlib import Path
import secrets
import subprocess
import time
import urllib.error
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
os.chdir(ROOT)
os.umask(0o077)
local = ROOT / '.local'
local.mkdir(mode=0o700, exist_ok=True)
local.chmod(0o700)
env_path = ROOT / '.env'
values = {}
if env_path.exists():
    values = dict(line.split('=', 1) for line in env_path.read_text().splitlines()
                  if line and not line.startswith('#') and '=' in line)
for name, value in {
    'RABBITMQ_USER': 'channelmanagement',
    'RABBITMQ_PASSWORD': secrets.token_urlsafe(32),
    'AUTHENTICATION_PROVIDER_KEY': secrets.token_urlsafe(48),
    'SQL_PASSWORD': 'Aa1!' + secrets.token_urlsafe(32),
    'VAULT_TOKEN': 'bootstrap-pending',
}.items():
    if not values.get(name) or values[name] == 'change-me':
        values[name] = value

def save_env():
    env_path.write_text(''.join(f'{key}={value}\n' for key, value in values.items()))
    env_path.chmod(0o600)
    if os.environ.get('GITHUB_ACTIONS') == 'true':
        for value in values.values():
            if value:
                print('::add-mask::' + value, flush=True)

save_env()
subprocess.run(['docker', 'compose', 'up', '-d', 'vault'], check=True)

def call(method, path, payload=None, token=None):
    headers = {'Content-Type': 'application/json'}
    if token:
        headers['X-Vault-Token'] = token
    data = None if payload is None else json.dumps(payload).encode()
    req = urllib.request.Request('http://127.0.0.1:8200/v1/' + path,
                                 data=data, headers=headers, method=method)
    with urllib.request.urlopen(req, timeout=5) as response:
        body = response.read()
        return json.loads(body) if body else {}

for attempt in range(60):
    try:
        initialized = call('GET', 'sys/init')['initialized']
        break
    except (urllib.error.URLError, TimeoutError, ConnectionError):
        time.sleep(1)
else:
    raise SystemExit('Vault did not start within 60 seconds.')

keys_path = local / 'vault-init.json'
if not initialized:
    keys = call('PUT', 'sys/init', {'secret_shares': 3, 'secret_threshold': 2})
    keys_path.write_text(json.dumps(keys))
    keys_path.chmod(0o600)
elif keys_path.exists():
    keys = json.loads(keys_path.read_text())
else:
    raise SystemExit('Vault already exists, but local initialization material is missing. Use your saved keys; do not reinitialize or delete the volume.')

if call('GET', 'sys/seal-status')['sealed']:
    for key in keys['keys'][:2]:
        call('PUT', 'sys/unseal', {'key': key})
root_token = keys['root_token']
mounts = call('GET', 'sys/mounts', token=root_token)
if 'secret/' not in mounts:
    call('POST', 'sys/mounts/secret', {'type': 'kv', 'options': {'version': '2'}}, root_token)
elif mounts['secret/'].get('options', {}).get('version') != '2':
    raise SystemExit('Existing secret mount must be KV v2.')
connection = ('Server=sqlserver,1433;Database=ChannelManagementDB;User Id=sa;Password='
              + values['SQL_PASSWORD'] + ';TrustServerCertificate=True;Connect Timeout=5')
call('POST', 'secret/data/channelmanagement', {'data': {'DefaultConnection': connection}}, root_token)
policy = (ROOT / 'vault/channelmanagement-read.hcl').read_text()
call('PUT', 'sys/policies/acl/channelmanagement-read', {'policy': policy}, root_token)
# Remove a previous app token before replacing it, if still valid.
try:
    call('POST', 'auth/token/revoke-self', {}, values['VAULT_TOKEN'])
except urllib.error.HTTPError:
    pass
values['VAULT_TOKEN'] = call('POST', 'auth/token/create', {
    'policies': ['channelmanagement-read'], 'no_default_policy': True, 'ttl': '1h'
}, root_token)['auth']['client_token']
save_env()

# Verify the actual application's policy before starting it; no values are printed.
call('GET', 'secret/data/channelmanagement', token=values['VAULT_TOKEN'])
for method, path, payload in [('GET', 'secret/data/other', None),
                              ('POST', 'secret/data/channelmanagement', {'data': {}})]:
    try:
        call(method, path, payload, values['VAULT_TOKEN'])
    except urllib.error.HTTPError as error:
        if error.code == 403:
            continue
        raise
    raise SystemExit('Vault policy unexpectedly allowed a forbidden operation.')
print('Vault read succeeded; other-path read and write returned 403. No secret values displayed.')
subprocess.run(['docker', 'compose', 'up', '--build', '-d', '--wait', '--wait-timeout', '180'], check=True)
subprocess.run(['dotnet', 'tool', 'restore'], check=True)
migration_env = dict(os.environ, ConnectionStrings__DefaultConnection=connection.replace('sqlserver,1433', 'localhost,1433'))
subprocess.run(['dotnet', 'ef', 'database', 'update', '--project',
                'apps/channel-management-microservice/src/ChannelManagement.Api'],
               env=migration_env, check=True)
print('Ready: gateway http://localhost:8080, API http://localhost:18080, Vault http://localhost:8200')
print('Application token expires after one hour. Re-run this script to refresh and restart.')
