import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import test from 'node:test';

import { attachSignaling } from '../demo/signaling.mjs';

function connectClient(port, role, code) {
  const socket = new WebSocket(`ws://127.0.0.1:${port}/signal?role=${role}&code=${code}`);
  const queue = [];
  const waiters = [];

  socket.addEventListener('message', (event) => {
    const message = JSON.parse(event.data);
    const waiter = waiters.shift();
    if (waiter) {
      clearTimeout(waiter.timer);
      waiter.resolve(message);
    } else {
      queue.push(message);
    }
  });

  socket.addEventListener('error', () => {
    while (waiters.length > 0) {
      const waiter = waiters.shift();
      clearTimeout(waiter.timer);
      waiter.reject(new Error(`${role} WebSocket falhou`));
    }
  });

  const next = () => {
    if (queue.length > 0) return Promise.resolve(queue.shift());
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => reject(new Error(`timeout aguardando mensagem de ${role}`)), 2000);
      waiters.push({ resolve, reject, timer });
    });
  };

  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error(`timeout conectando ${role}`)), 2000);
    socket.addEventListener('open', () => {
      clearTimeout(timer);
      resolve({ socket, next });
    }, { once: true });
    socket.addEventListener('error', () => {
      clearTimeout(timer);
      reject(new Error(`${role} WebSocket não abriu`));
    }, { once: true });
  });
}

test('pareia PC e telefone e encaminha sinalização/controle', async () => {
  assert.equal(typeof WebSocket, 'function', 'Node precisa oferecer WebSocket global');

  const server = createServer();
  attachSignaling(server, { pairingCode: '123456' });
  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const port = server.address().port;
  let pc;
  let phone;

  try {
    pc = await connectClient(port, 'pc', '123456');
    phone = await connectClient(port, 'phone', '123456');

    assert.equal((await pc.next()).type, 'ready');
    assert.equal((await phone.next()).type, 'ready');
    assert.equal((await pc.next()).type, 'peer-available');
    assert.equal((await phone.next()).type, 'peer-available');

    pc.socket.send(JSON.stringify({ type: 'signal', kind: 'offer', payload: { sdp: 'offer' } }));
    assert.deepEqual(await phone.next(), {
      type: 'signal',
      from: 'pc',
      kind: 'offer',
      payload: { sdp: 'offer' },
    });

    phone.socket.send(JSON.stringify({ type: 'control', action: 'recording-start', at: 42 }));
    assert.deepEqual(await pc.next(), {
      type: 'control',
      from: 'phone',
      action: 'recording-start',
      at: 42,
    });
  } finally {
    pc?.socket.close();
    phone?.socket.close();
    await new Promise((resolve) => server.close(resolve));
  }
});
