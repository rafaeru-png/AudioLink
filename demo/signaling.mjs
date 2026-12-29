import { createHash } from 'node:crypto';
import {
  ALLOWED_CONTROL_ACTIONS,
  ALLOWED_SIGNAL_KINDS,
  createPairingGuard,
  isSameOriginRequest,
  matchesPairingCode,
} from './security.mjs';

const WEBSOCKET_GUID = '258EAFA5-E914-47DA-95CA-C5AB0DC85B11';
const MAX_MESSAGE_BYTES = 256 * 1024;

function remoteAddress(request) {
  return request.socket.remoteAddress || 'unknown';
}

function rejectUpgrade(socket, status, reason) {
  socket.end(`HTTP/1.1 ${status} ${reason}\r\nConnection: close\r\n\r\n`);
}

function isPayloadObject(payload) {
  return payload === null || (typeof payload === 'object' && !Array.isArray(payload));
}

export function attachSignaling(server, { pairingCode }) {
  const clients = new Map();
  const pairingGuard = createPairingGuard();

  server.on('upgrade', (request, socket) => {
    const url = new URL(request.url || '/', 'http://audiolink.local');
    if (url.pathname !== '/signal') {
      return;
    }

    const role = url.searchParams.get('role');
    const code = url.searchParams.get('code');
    const address = remoteAddress(request);
    if (pairingGuard.isBlocked(address)) {
      rejectUpgrade(socket, 429, 'Too Many Requests');
      return;
    }

    if (!['pc', 'phone'].includes(role)
      || !isSameOriginRequest(request)
      || !matchesPairingCode(code, pairingCode)) {
      pairingGuard.registerFailure(address);
      rejectUpgrade(socket, 401, 'Unauthorized');
      return;
    }
    pairingGuard.clear(address);

    const existing = clients.get(role);
    existing?.close(4001, 'Outra sessão substituiu esta conexão');

    const peer = acceptJsonWebSocket(request, socket);
    if (!peer) return;

    clients.set(role, peer);
    peer.sendJson({ type: 'ready', role });

    if (clients.size === 2) {
      for (const [connectedRole, connectedPeer] of clients) {
        connectedPeer.sendJson({
          type: 'peer-available',
          role: connectedRole === 'pc' ? 'phone' : 'pc',
        });
      }
    }

    peer.onMessage((messageText) => {
      if (Buffer.byteLength(messageText, 'utf8') > MAX_MESSAGE_BYTES) {
        peer.close(1009, 'Mensagem excede o limite');
        return;
      }

      let message;
      try {
        message = JSON.parse(messageText);
      } catch {
        peer.close(1007, 'JSON inválido');
        return;
      }

      const other = clients.get(role === 'pc' ? 'phone' : 'pc');
      if (!other) return;

      if (message?.type === 'signal'
        && ALLOWED_SIGNAL_KINDS.has(message.kind)
        && isPayloadObject(message.payload)) {
        other.sendJson({
          type: 'signal',
          from: role,
          kind: message.kind,
          payload: message.payload ?? null,
        });
        return;
      }

      if (message?.type === 'control'
        && ALLOWED_CONTROL_ACTIONS.has(message.action)) {
        other.sendJson({
          type: 'control',
          from: role,
          action: message.action,
          at: Number.isFinite(message.at) ? message.at : null,
        });
      }
    });

    peer.onClose(() => {
      if (clients.get(role) !== peer) return;
      clients.delete(role);
      clients.get(role === 'pc' ? 'phone' : 'pc')?.sendJson({
        type: 'peer-left',
        role,
      });
    });
  });

  return {
    connectedRoles() {
      return [...clients.keys()];
    },
  };
}

export function acceptJsonWebSocket(request, socket) {
  const key = request.headers['sec-websocket-key'];
  if (typeof key !== 'string' || !key) {
    socket.end('HTTP/1.1 400 Bad Request\r\n\r\n');
    return null;
  }

  const accept = createHash('sha1')
    .update(key + WEBSOCKET_GUID)
    .digest('base64');

  socket.write(
    'HTTP/1.1 101 Switching Protocols\r\n' +
    'Upgrade: websocket\r\n' +
    'Connection: Upgrade\r\n' +
    'Sec-WebSocket-Accept: ' + accept + '\r\n\r\n',
  );

  return new JsonWebSocketPeer(socket);
}

class JsonWebSocketPeer {
  constructor(socket) {
    this.socket = socket;
    this.buffer = Buffer.alloc(0);
    this.closed = false;
    this.closeNotified = false;
    this.messageHandler = () => {};
    this.binaryHandler = () => {};
    this.closeHandler = () => {};

    socket.on('data', (chunk) => this.handleData(chunk));
    socket.on('end', () => this.finalizeClose());
    socket.on('error', () => this.finalizeClose());
    socket.on('close', () => this.finalizeClose());
  }

  onMessage(handler) {
    this.messageHandler = handler;
  }

  onBinary(handler) {
    this.binaryHandler = handler;
  }

  onClose(handler) {
    this.closeHandler = handler;
  }

  sendJson(value) {
    if (this.closed) return;
    const payload = Buffer.from(JSON.stringify(value), 'utf8');
    if (payload.length > MAX_MESSAGE_BYTES) {
      this.close(1009, 'Mensagem excede o limite');
      return;
    }
    this.sendFrame(0x1, payload);
  }

  close(code = 1000, reason = '') {
    if (this.closed) return;
    this.closed = true;
    const reasonBytes = Buffer.from(reason, 'utf8').subarray(0, 120);
    const payload = Buffer.alloc(2 + reasonBytes.length);
    payload.writeUInt16BE(code, 0);
    reasonBytes.copy(payload, 2);
    try {
      this.sendFrame(0x8, payload);
    } finally {
      this.socket.end();
      this.finalizeClose();
    }
  }

  handleData(chunk) {
    if (this.closed) return;
    this.buffer = Buffer.concat([this.buffer, chunk]);

    while (this.buffer.length >= 2) {
      const first = this.buffer[0];
      const second = this.buffer[1];
      const opcode = first & 0x0f;
      const masked = (second & 0x80) !== 0;
      let payloadLength = second & 0x7f;
      let offset = 2;

      if ((first & 0x80) === 0 || (first & 0x70) !== 0 || !masked) {
        this.close(1002, 'Fragmentação não suportada nesta etapa');
        return;
      }

      if (payloadLength === 126) {
        if (this.buffer.length < offset + 2) return;
        payloadLength = this.buffer.readUInt16BE(offset);
        offset += 2;
      } else if (payloadLength === 127) {
        if (this.buffer.length < offset + 8) return;
        const extendedLength = this.buffer.readBigUInt64BE(offset);
        if (extendedLength > BigInt(MAX_MESSAGE_BYTES)) {
          this.close(1009, 'Mensagem excede o limite');
          return;
        }
        payloadLength = Number(extendedLength);
        offset += 8;
      }

      if (![0x1, 0x2, 0x8, 0x9, 0xA].includes(opcode)
        || (opcode >= 0x8 && payloadLength > 125)) {
        this.close(1002, 'Tipo de quadro WebSocket inválido');
        return;
      }

      const maskOffset = masked ? 4 : 0;
      const frameLength = offset + maskOffset + payloadLength;
      if (this.buffer.length < frameLength) return;
      if (payloadLength > MAX_MESSAGE_BYTES) {
        this.close(1009, 'Mensagem excede o limite');
        return;
      }

      let payload = this.buffer.subarray(offset + maskOffset, frameLength);
      if (masked) {
        const mask = this.buffer.subarray(offset, offset + 4);
        payload = Buffer.from(payload);
        for (let index = 0; index < payload.length; index += 1) {
          payload[index] ^= mask[index % 4];
        }
      }
      this.buffer = this.buffer.subarray(frameLength);

      if (opcode === 0x1) {
        this.messageHandler(payload.toString('utf8'));
      } else if (opcode === 0x2) {
        this.binaryHandler(payload);
      } else if (opcode === 0x8) {
        this.close(1000, 'Encerrado pelo cliente');
        return;
      } else if (opcode === 0x9) {
        this.sendFrame(0xA, payload);
      }
    }
  }

  sendFrame(opcode, payload) {
    if (this.socket.destroyed) return;
    const length = payload.length;
    let header;
    if (length < 126) {
      header = Buffer.from([0x80 | opcode, length]);
    } else if (length <= 0xffff) {
      header = Buffer.alloc(4);
      header[0] = 0x80 | opcode;
      header[1] = 126;
      header.writeUInt16BE(length, 2);
    } else {
      header = Buffer.alloc(10);
      header[0] = 0x80 | opcode;
      header[1] = 127;
      header.writeBigUInt64BE(BigInt(length), 2);
    }
    if (opcode === 0x2) {
      if (this.socket.writableLength > 512 * 1024) {
        this.close(1013, 'Conexão lenta');
        return false;
      }
      if (this.socket.writableLength > 128 * 1024) {
        return false;
      }
    }
    return this.socket.write(Buffer.concat([header, payload]));
  }

  sendBinary(payload) {
    if (this.closed) return;
    const buffer = Buffer.isBuffer(payload) ? payload : Buffer.from(payload);
    if (buffer.length > MAX_MESSAGE_BYTES) {
      this.close(1009, 'Mensagem excede o limite');
      return;
    }
    this.sendFrame(0x2, buffer);
  }

  finalizeClose() {
    if (this.closeNotified) return;
    this.closeNotified = true;
    this.closed = true;
    this.closeHandler();
  }
}
