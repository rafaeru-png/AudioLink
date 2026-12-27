import assert from 'node:assert/strict';
import test from 'node:test';

import {
  createPairingGuard,
  isPrivateLanIPv4,
  isLoopbackAddress,
  isSameOriginRequest,
  matchesPairingCode,
  sortLanAddresses,
} from '../demo/security.mjs';

test('compara o código de pareamento sem aceitar tamanho diferente', () => {
  assert.equal(matchesPairingCode('123456', '123456'), true);
  assert.equal(matchesPairingCode('123456', '123457'), false);
  assert.equal(matchesPairingCode('12345', '123456'), false);
});

test('reconhece somente endereços de loopback permitidos', () => {
  assert.equal(isLoopbackAddress('127.0.0.1'), true);
  assert.equal(isLoopbackAddress('::1'), true);
  assert.equal(isLoopbackAddress('192.168.1.20'), false);
});

test('valida a origem do WebSocket contra o host da requisição', () => {
  const request = {
    headers: { origin: 'https://192.168.1.20:4179', host: '192.168.1.20:4179' },
    socket: { encrypted: true },
  };
  assert.equal(isSameOriginRequest(request), true);
  assert.equal(isSameOriginRequest({
    ...request,
    headers: { ...request.headers, origin: 'https://example.com' },
  }), false);
});

test('bloqueia tentativas repetidas de código inválido por janela curta', () => {
  const guard = createPairingGuard({ windowMs: 60_000, maxFailures: 2 });
  guard.registerFailure('192.168.1.20');
  assert.equal(guard.isBlocked('192.168.1.20'), false);
  guard.registerFailure('192.168.1.20');
  assert.equal(guard.isBlocked('192.168.1.20'), true);
  guard.clear('192.168.1.20');
  assert.equal(guard.isBlocked('192.168.1.20'), false);
});

test('publica somente enderecos IPv4 privados e prioriza a rede Wi-Fi comum', () => {
  assert.equal(isPrivateLanIPv4('192.168.18.210'), true);
  assert.equal(isPrivateLanIPv4('10.0.0.4'), true);
  assert.equal(isPrivateLanIPv4('172.16.0.8'), true);
  assert.equal(isPrivateLanIPv4('25.0.255.13'), false);
  assert.equal(isPrivateLanIPv4('169.254.17.196'), false);
  assert.deepEqual(
    sortLanAddresses(['10.0.0.4', '192.168.18.210', '25.0.255.13', '192.168.1.2']),
    ['192.168.1.2', '192.168.18.210', '10.0.0.4'],
  );
});
