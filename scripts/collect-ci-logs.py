#!/usr/bin/env python3
"""Save diagnostics, excluding generated credentials and Vault initialization material."""
import json
from pathlib import Path
import subprocess

out = Path('test-results')
out.mkdir(exist_ok=True)
hidden = []
if Path('.env').exists():
    hidden += [line.split('=', 1)[1] for line in Path('.env').read_text().splitlines()
               if '=' in line and not line.startswith('#')]
if Path('.local/vault-init.json').exists():
    keys = json.loads(Path('.local/vault-init.json').read_text())
    hidden += keys.get('keys', []) + keys.get('keys_base64', []) + [keys.get('root_token', '')]
for args, name in [(['ps', '-a'], 'containers.txt'), (['logs', '--no-color'], 'containers.log')]:
    result = subprocess.run(['docker', 'compose', *args], text=True, capture_output=True)
    text = result.stdout + result.stderr
    for secret in sorted(set(hidden), key=len, reverse=True):
        if secret:
            text = text.replace(secret, '[REDACTED]')
    (out / name).write_text(text)
summary = Path('.local/integration-summary.md')
if summary.exists():
    (out / summary.name).write_text(summary.read_text())
