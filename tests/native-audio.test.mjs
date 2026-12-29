import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import test from 'node:test';
import { attachNativeAudio } from '../demo/native-audio.mjs';

function waitForMessage(socket, predicate, timeoutMs = 1500) {
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => {
      socket.removeEventListener('message', onMessage);
      reject(new Error('Tempo esgotado esperando mensagem WebSocket'));
    }, timeoutMs);

    const onMessage = async (event) => {
      let value = event.data;
      if (value instanceof Blob) {
        value = await value.arrayBuffer();
      }
      if (!predicate(value)) return;
      clearTimeout(timer);
      socket.removeEventListener('message', onMessage);
      resolve(value);
    };
    socket.addEventListener('message', onMessage);
  });
}

function openSocket(url) {
  return new Promise((resolve, reject) => {
    const socket = new WebSocket(url);
    socket.addEventListener('open', () => resolve(socket), { once: true });
    socket.addEventListener('error', () => reject(new Error('WebSocket não abriu')), { once: true });
  });
}

test('ponte nativa repassa handshake e PCM float32 ao navegador e ao celular', async () => {
  const server = createServer();
  attachNativeAudio(server, { pairingCode: '123456' });
  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const port = server.address().port;
  const base = `ws://127.0.0.1:${port}/native-audio`;
  const browser = await openSocket(`${base}?role=browser&code=123456`);
  const waiting = await waitForMessage(browser, (value) => typeof value === 'string' && value.includes('waiting-for-native'));
  assert.match(waiting, /waiting-for-native/);
  const phone = await openSocket(`${base}?role=phone&code=123456`);
  const phoneWaiting = await waitForMessage(phone, (value) => typeof value === 'string' && value.includes('waiting-for-native'));
  assert.match(phoneWaiting, /waiting-for-native/);

  const native = await openSocket(`${base}?role=native`);
  browser.send(JSON.stringify({ type: 'capture-mode', mode: 'computer-mic' }));
  const nativeMode = await waitForMessage(native, (value) => typeof value === 'string' && value.includes('computer-mic'));
  assert.match(nativeMode, /computer-mic/);

  native.send(JSON.stringify({
    type: 'hello',
    sourceId: 'system-loopback',
    sampleRate: 48000,
    channels: 2,
    encoding: 'float32le',
  }));

  const formatPromise = waitForMessage(browser, (value) => typeof value === 'string' && value.includes('"type":"format"'));
  const phoneFormatPromise = waitForMessage(phone, (value) => typeof value === 'string' && value.includes('"type":"format"'));
  const [format, phoneFormat] = await Promise.all([formatPromise, phoneFormatPromise]);
  assert.match(format, /48000/);
  assert.match(phoneFormat, /48000/);

  const payload = new Float32Array([0.25, -0.25, 0.5, -0.5]);
  const browserPayloadPromise = waitForMessage(browser, (value) => value instanceof ArrayBuffer);
  const phonePayloadPromise = waitForMessage(phone, (value) => value instanceof ArrayBuffer);
  native.send(payload);
  const [received, phoneReceived] = await Promise.all([browserPayloadPromise, phonePayloadPromise]);
  assert.deepEqual(new Uint8Array(received), new Uint8Array(payload.buffer));
  assert.deepEqual(new Uint8Array(phoneReceived), new Uint8Array(payload.buffer));

  browser.close();
  phone.close();
  native.close();
  await new Promise((resolve) => server.close(resolve));
});

test('ponte nativa transmite PCM simultaneamente para múltiplos celulares e avisa queda do PC', async () => {
  const server = createServer();
  const bridge = attachNativeAudio(server, { pairingCode: '654321' });
  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const port = server.address().port;
  const base = `ws://127.0.0.1:${port}/native-audio`;

  const phoneA = await openSocket(`${base}?role=phone&code=654321`);
  const phoneB = await openSocket(`${base}?role=phone&code=654321`);
  assert.equal(bridge.connected().phones, 2);

  const formatAPromise = waitForMessage(phoneA, (value) => typeof value === 'string' && value.includes('"type":"format"'));
  const formatBPromise = waitForMessage(phoneB, (value) => typeof value === 'string' && value.includes('"type":"format"'));
  const native = await openSocket(`${base}?role=native`);
  native.send(JSON.stringify({
    type: 'hello',
    sourceId: 'system-loopback',
    sampleRate: 48000,
    channels: 2,
    encoding: 'float32le',
  }));

  const [formatA, formatB] = await Promise.all([formatAPromise, formatBPromise]);
  assert.match(formatA, /48000/);
  assert.match(formatB, /48000/);

  const payload = new Float32Array([0.125, -0.125, 0.75, -0.75]);
  const [pcmA, pcmB] = await Promise.all([
    waitForMessage(phoneA, (value) => value instanceof ArrayBuffer),
    waitForMessage(phoneB, (value) => value instanceof ArrayBuffer),
    (async () => { native.send(payload); })(),
  ]);
  assert.deepEqual(new Uint8Array(pcmA), new Uint8Array(payload.buffer));
  assert.deepEqual(new Uint8Array(pcmB), new Uint8Array(payload.buffer));

  const endedA = waitForMessage(phoneA, (value) => typeof value === 'string' && value.includes('"type":"native-ended"'));
  const endedB = waitForMessage(phoneB, (value) => typeof value === 'string' && value.includes('"type":"native-ended"'));
  native.close();
  await Promise.all([endedA, endedB]);

  phoneA.close();
  phoneB.close();
  await new Promise((resolve) => server.close(resolve));
});
