import { acceptJsonWebSocket } from './signaling.mjs';
import {
  createPairingGuard,
  isLoopbackAddress,
  isSameOriginRequest,
  matchesPairingCode,
} from './security.mjs';

const MAX_NATIVE_AUDIO_BYTES = 256 * 1024;
const MAX_PHONE_CLIENTS = 4;

export function attachNativeAudio(server, { pairingCode } = {}) {
  let nativeClient = null;
  const browserClients = new Set();
  const phoneClients = new Set();
  let nativeFormat = null;
  let captureMode = 'computer';
  const pairingGuard = createPairingGuard();

  server.on('upgrade', (request, socket) => {
    const url = new URL(request.url || '/', 'http://audiolink.local');
    if (url.pathname !== '/native-audio') return;

    const role = url.searchParams.get('role');
    if (!['native', 'browser', 'phone'].includes(role)) {
      socket.end('HTTP/1.1 401 Unauthorized\r\n\r\n');
      return;
    }

    const address = request.socket.remoteAddress || 'unknown';
    if (role !== 'native' && pairingGuard.isBlocked(address)) {
      socket.end('HTTP/1.1 429 Too Many Requests\r\nRetry-After: 60\r\n\r\n');
      return;
    }

    if (role !== 'native'
      && (!isSameOriginRequest(request)
        || !matchesPairingCode(url.searchParams.get('code'), pairingCode))) {
      pairingGuard.registerFailure(address);
      socket.end('HTTP/1.1 401 Unauthorized\r\n\r\n');
      return;
    }

    if (role !== 'native') pairingGuard.clear(address);

    if (role === 'native' && (!isLoopbackAddress(request.socket.remoteAddress)
      || !isSameOriginRequest(request))) {
      socket.end('HTTP/1.1 403 Forbidden\r\n\r\n');
      return;
    }

    const peer = acceptJsonWebSocket(request, socket);
    if (!peer) return;

    if (role === 'native') {
      nativeClient?.close(4001, 'Outra captura nativa substituiu esta conexão');
      nativeClient = peer;
      peer.sendJson({ type: 'native-ready' });
      if (nativeFormat) {
        broadcastJson({ type: 'format', ...nativeFormat });
      }
      peer.sendJson({ type: 'capture-mode', mode: captureMode });
      peer.onMessage((messageText) => handleNativeMessage(messageText, peer));
      peer.onBinary((payload) => {
        if (payload.length > MAX_NATIVE_AUDIO_BYTES) {
          peer.close(1009, 'Bloco PCM excede o limite');
          return;
        }
        broadcastBinary(payload);
      });
      peer.onClose(() => {
        if (nativeClient === peer) {
          nativeClient = null;
          nativeFormat = null;
          broadcastJson({ type: 'native-ended' });
        }
      });
      return;
    }

    if (role === 'phone') {
      if (phoneClients.size >= MAX_PHONE_CLIENTS) {
        peer.close(4002, 'Limite de dispositivos conectados atingido');
        return;
      }
      phoneClients.add(peer);
      peer.sendJson(nativeFormat
        ? { type: 'format', ...nativeFormat }
        : { type: 'waiting-for-native' });
      peer.onClose(() => {
        phoneClients.delete(peer);
      });
      return;
    }

    browserClients.add(peer);
    peer.sendJson(nativeFormat
      ? { type: 'format', ...nativeFormat }
      : { type: 'waiting-for-native' });
    peer.sendJson({ type: 'capture-mode', mode: captureMode });
    peer.onMessage((messageText) => {
      let message;
      try {
        message = JSON.parse(messageText);
      } catch {
        peer.close(1007, 'JSON inválido');
        return;
      }

      if (message?.type !== 'capture-mode' || !isCaptureMode(message.mode)) {
        return;
      }

      captureMode = message.mode;
      nativeClient?.sendJson({ type: 'capture-mode', mode: captureMode });
      broadcastJson({ type: 'capture-mode', mode: captureMode });
    });
    peer.onClose(() => browserClients.delete(peer));
  });

  return {
    connected() {
      return {
        native: Boolean(nativeClient),
        browsers: browserClients.size,
        phones: phoneClients.size,
      };
    },
  };

  function handleNativeMessage(messageText, peer) {
    let message;
    try {
      message = JSON.parse(messageText);
    } catch {
      peer.close(1007, 'JSON inválido');
      return;
    }

    if (message?.type === 'capture-mode' && isCaptureMode(message.mode)) {
      captureMode = message.mode;
      broadcastJson({ type: 'capture-mode', mode: captureMode });
      return;
    }

    if (message?.type !== 'hello'
      || message.encoding !== 'float32le'
      || !Number.isInteger(message.sampleRate)
      || !Number.isInteger(message.channels)
      || message.sampleRate <= 0
      || message.channels <= 0
      || message.channels > 8
      || typeof message.sourceId !== 'string'
      || message.sourceId.length > 128) {
      peer.close(1003, 'Handshake PCM inválido');
      return;
    }

    nativeFormat = {
      sampleRate: message.sampleRate,
      channels: message.channels,
      encoding: message.encoding,
      sourceId: message.sourceId,
    };
    broadcastJson({ type: 'format', ...nativeFormat });
  }

  function isCaptureMode(mode) {
    return mode === 'computer' || mode === 'computer-mic';
  }

  function broadcastJson(message) {
    for (const browser of browserClients) {
      browser.sendJson(message);
    }
    for (const phone of phoneClients) {
      phone.sendJson(message);
    }
  }

  function broadcastBinary(payload) {
    for (const browser of browserClients) {
      browser.sendBinary(payload);
    }
    for (const phone of phoneClients) {
      phone.sendBinary(payload);
    }
  }
}
