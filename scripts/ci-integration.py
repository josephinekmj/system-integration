#!/usr/bin/env python3
"""Exercise the real Compose stack. Uses only Python's standard library."""
import json
import os
from pathlib import Path
import subprocess
import time
import urllib.error
import urllib.request
import uuid

ROOT = Path(__file__).resolve().parents[1]
os.chdir(ROOT)
values = dict(line.split('=', 1) for line in (ROOT / '.env').read_text().splitlines()
              if line and not line.startswith('#') and '=' in line)
local = ROOT / '.local'
summary = []
consumer = None
consumer_log = None

def check(condition, message):
    if not condition:
        raise AssertionError(message)

def passed(message):
    summary.append(message)
    print('PASS: ' + message, flush=True)

def request(method, url, data=None, token=None):
    headers = {'Content-Type': 'application/json'}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    req = urllib.request.Request(url, data=None if data is None else json.dumps(data).encode(),
                                 headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=10) as response:
            status, body = response.status, response.read()
    except urllib.error.HTTPError as error:
        status, body = error.code, error.read()
    try:
        body = json.loads(body)
    except (ValueError, UnicodeDecodeError):
        body = body.decode(errors='replace')
    return status, body

def wait_for(predicate, description, seconds=100):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        try:
            if predicate():
                return
        except (urllib.error.URLError, TimeoutError, ConnectionError):
            pass
        time.sleep(2)
    raise AssertionError('Timed out: ' + description)

def compose(*args):
    subprocess.run(['docker', 'compose', *args], check=True)

def issue_token(role):
    status, body = request('POST', 'http://localhost:8080/faucet',
                           {'claims': {'sub': 'ci-user', 'role': role,
                                       'scope': 'channel.read channel.write'}})
    check(status == 200 and body.get('value'), 'Gateway faucet failed')
    token = body['value']
    if os.environ.get('GITHUB_ACTIONS') == 'true':
        print('::add-mask::' + token, flush=True)
    return token

def vault(method, path, token, data=None):
    req = urllib.request.Request('http://localhost:8200/v1/' + path,
                                 data=None if data is None else json.dumps(data).encode(),
                                 headers={'X-Vault-Token': token, 'Content-Type': 'application/json'},
                                 method=method)
    try:
        with urllib.request.urlopen(req, timeout=5) as response:
            body = response.read()
            return response.status, json.loads(body) if body else {}
    except urllib.error.HTTPError as error:
        return error.code, {}

def stop_consumer():
    global consumer, consumer_log
    if consumer is not None:
        consumer.terminate()
        try:
            consumer.wait(timeout=10)
        except subprocess.TimeoutExpired:
            consumer.kill()
            consumer.wait(timeout=5)
        consumer = None
    if consumer_log:
        consumer_log.close()
        consumer_log = None

def start_consumer(reject=False):
    global consumer, consumer_log
    stop_consumer()
    path = local / ('files-failure.log' if reject else 'files-success.log')
    consumer_log = path.open('w')
    env = dict(os.environ, ConnectionStrings__RabbitMq=
               'host=localhost;username=' + values['RABBITMQ_USER'] + ';password=' + values['RABBITMQ_PASSWORD'])
    command = ['dotnet', 'tests/WorkspaceFiles.Demo/bin/Release/net10.0/WorkspaceFiles.Demo.dll']
    if reject:
        command.append('--reject')
    consumer = subprocess.Popen(command, env=env, stdout=consumer_log, stderr=subprocess.STDOUT)
    wait_for(lambda: 'DEMO SUBSCRIBED' in path.read_text(), 'File Sharing demo subscription', 40)
    check(consumer.poll() is None, 'File Sharing demo exited')

API = 'http://localhost:18080'
GATEWAY = 'http://localhost:8080'
try:
    wait_for(lambda: request('GET', API + '/health')[0] == 200, 'API health')
    wait_for(lambda: request('GET', GATEWAY + '/swagger/index.html')[0] == 200, 'gateway')
    member, admin, guest = issue_token('member'), issue_token('admin'), issue_token('guest')
    check(request('GET', GATEWAY + '/channels')[0] == 401, 'Gateway must reject anonymous requests')
    check(request('GET', API + '/api/channels')[0] == 401, 'API must reject anonymous requests')
    check(request('GET', GATEWAY + '/channels', token='invalid')[0] == 401, 'Invalid JWT must fail')
    check(request('GET', GATEWAY + '/channels', token=guest)[0] == 403, 'Gateway must reject guest role')
    check(request('POST', API + '/api/workspace-deletions',
                  {'sagaId': str(uuid.uuid4()), 'workspaceId': str(uuid.uuid4())}, member)[0] == 403,
          'Deletion requires admin')
    passed('JWT: anonymous/invalid 401, guest 403, deletion requires admin')

    env = dict(os.environ, BIZCORD_TEST_TOKEN=member)
    subprocess.run(['dotnet', 'test', 'tests/ChannelManagement.Api.IntegrationTests',
                    '-c', 'Release', '--logger', 'trx', '--results-directory', 'test-results/crud'],
                   env=env, check=True)
    passed('Live CRUD tests against SQL-backed, authenticated API')

    workspace = str(uuid.uuid4())
    status, channel = request('POST', GATEWAY + '/channels',
                              {'serverId': workspace, 'title': 'CI workspace', 'type': 'Text'}, member)
    check(status == 201, 'Gateway POST routing failed')
    channel_id = channel['id']
    check(request('GET', GATEWAY + '/channels/' + channel_id, token=member)[0] == 200,
          'Gateway GET routing failed')
    query = {'query': '{ channels { id title } }'}
    check(request('POST', API + '/graphql', query)[0] == 401, 'GraphQL must require JWT')
    status, body = request('POST', API + '/graphql', query, member)
    check(status == 200 and 'errors' not in body, 'GraphQL returned errors')
    check(any(c['id'].lower() == channel_id.lower() for c in body['data']['channels']),
          'GraphQL did not return SQL-backed channel')
    check(all(set(c) == {'id', 'title'} for c in body['data']['channels']), 'GraphQL projection failed')
    passed('Gateway routing and tailored GraphQL query use real channel data')

    def deletion_state(saga):
        status, body = request('GET', API + '/api/workspace-deletions/' + saga, token=admin)
        check(status == 200, 'Cannot read deletion status')
        return body

    def begin(workspace_id):
        saga = str(uuid.uuid4())
        payload = {'sagaId': saga, 'workspaceId': workspace_id}
        check(request('POST', API + '/api/workspace-deletions', payload, admin)[0] == 202, 'Saga start failed')
        check(request('POST', API + '/api/workspace-deletions', payload, admin)[0] == 202, 'Duplicate start failed')
        return saga

    start_consumer()
    saga = begin(workspace)
    wait_for(lambda: deletion_state(saga)['isCompleted'], 'successful deletion')
    check(request('GET', API + '/api/channels/' + channel_id, token=member)[0] == 404,
          'Deleted channel is still visible')
    check(request('POST', API + '/api/channels',
                  {'serverId': workspace, 'title': 'Cannot reopen', 'type': 'Text'}, member)[0] == 409,
          'Deleted workspace must reject new channels')
    passed('RabbitMQ saga: completed deletion, duplicate start safe, no reopening')

    start_consumer(reject=True)
    failed_workspace = str(uuid.uuid4())
    status, failed_channel = request('POST', API + '/api/channels',
                                    {'serverId': failed_workspace, 'title': 'Failure case', 'type': 'Text'}, member)
    check(status == 201, 'Cannot seed failure scenario')
    failed_saga = begin(failed_workspace)
    wait_for(lambda: deletion_state(failed_saga)['isFailed'], 'deletion failure status')
    check(request('GET', API + '/api/channels/' + failed_channel['id'], token=member)[0] == 404,
          'Failure must not restore channels')
    stop_consumer()
    compose('restart', 'channel-management-api')
    wait_for(lambda: request('GET', API + '/health')[0] == 200, 'API restart')
    check(deletion_state(failed_saga)['isFailed'], 'Failure state was not persisted')
    start_consumer()
    check(request('POST', API + '/api/workspace-deletions/' + failed_saga + '/retry', {}, admin)[0] == 202,
          'Admin retry failed')
    wait_for(lambda: deletion_state(failed_saga)['isCompleted'], 'forward recovery')
    check(request('GET', API + '/api/channels/' + failed_channel['id'], token=member)[0] == 404,
          'Retry must not restore channels')
    passed('Saga failure persists across API restart; explicit retry completes without undo')
    stop_consumer()

    app_token = values['VAULT_TOKEN']
    status, original_secret = vault('GET', 'secret/data/channelmanagement', app_token)
    check(status == 200, 'Vault scoped read failed')
    check(vault('GET', 'secret/data/channelmanagement', 'invalid-token')[0] == 403, 'Invalid Vault token accepted')
    check(vault('GET', 'secret/data/other', app_token)[0] == 403, 'Vault policy permits other paths')
    check(vault('POST', 'secret/data/channelmanagement', app_token, {'data': {}})[0] == 403,
          'Vault policy permits writes')
    compose('restart', 'vault')
    wait_for(lambda: vault('GET', 'sys/seal-status', '')[1].get('sealed') is True, 'Vault sealed after restart')
    check(vault('GET', 'secret/data/channelmanagement', app_token)[0] == 503, 'Sealed Vault must deny reads')
    compose('restart', 'channel-management-api')
    container_id = subprocess.check_output(['docker', 'compose', 'ps', '-aq', 'channel-management-api'], text=True).strip()
    wait_for(lambda: subprocess.check_output(
        ['docker', 'inspect', '--format', '{{.State.Status}}', container_id], text=True).strip() == 'exited',
        'API must fail startup while Vault is sealed', 40)
    keys = json.loads((local / 'vault-init.json').read_text())
    for key in keys['keys'][:2]:
        check(vault('PUT', 'sys/unseal', '', {'key': key})[0] == 200, 'Vault unseal failed')
    status, restored_secret = vault('GET', 'secret/data/channelmanagement', app_token)
    check(status == 200 and restored_secret['data']['data'] == original_secret['data']['data'],
          'Vault secret did not persist')
    compose('up', '-d', '--no-deps', 'channel-management-api')
    wait_for(lambda: request('GET', API + '/health')[0] == 200, 'API recovery after unseal')
    check(request('GET', API + '/api/channels', token=member)[0] == 200, 'Recovered API cannot read SQL')
    passed('Vault least privilege, invalid token, sealed startup failure and persisted secret after unseal')

    def fluentd_received():
        result = subprocess.check_output(['docker', 'compose', 'logs', '--no-color', 'fluentd'], text=True)
        expected = 'Kanal ' + channel_id + ' oprettet i workspace ' + workspace
        return 'bizcord.channel' in result and expected in result
    wait_for(fluentd_received, 'Fluentd receives API stdout', 40)
    passed('Fluentd received the exact C# create-channel log with matching channel and workspace IDs')
finally:
    stop_consumer()
    report = '# Integrationstest\n\n' + '\n'.join('- Bestået: ' + item for item in summary) + '\n'
    (local / 'integration-summary.md').write_text(report)
    if os.environ.get('GITHUB_STEP_SUMMARY'):
        with open(os.environ['GITHUB_STEP_SUMMARY'], 'a') as output:
            output.write(report)
