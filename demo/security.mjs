import { timingSafeEqual } from 'node:crypto';

export const ALLOWED_SIGNAL_KINDS = new Set(['offer', 'answer', 'ice']);
export const ALLOWED_CONTROL_ACTIONS = new Set([
  'recording-start',
  'recording-stop',
  'recording-ack',
]);

export function isLoopbackAddress(address) {
  return address === '127.0.0.1'
    || address === '::1'
    || address === '::ffff:127.0.0.1';
}

export function matchesPairingCode(candidate, expected) {
  if (typeof candidate !== 'string' || typeof expected !== 'string') return false;
  const candidateBytes = Buffer.from(candidate, 'utf8');
  const expectedBytes = Buffer.from(expected, 'utf8');
  return candidateBytes.length === expectedBytes.length
    && timingSafeEqual(candidateBytes, expectedBytes);
}

export function isSameOriginRequest(request) {
  const origin = request.headers.origin;
  if (typeof origin !== 'string' || origin.length === 0) return true;

  try {
    const originUrl = new URL(origin);
    const expectedProtocol = request.socket.encrypted ? 'https:' : 'http:';
    const requestHost = request.headers.host;
    return Boolean(requestHost)
      && originUrl.protocol === expectedProtocol
      && originUrl.host.toLowerCase() === requestHost.toLowerCase();
  } catch {
    return false;
  }
}

export function createPairingGuard({ windowMs = 60_000, maxFailures = 6 } = {}) {
  const failures = new Map();

  function getActive(address, now) {
    const current = failures.get(address);
    return current && now - current.startedAt < windowMs ? current : null;
  }

  return {
    isBlocked(address, now = Date.now()) {
      return (getActive(address, now)?.count || 0) >= maxFailures;
    },
    registerFailure(address, now = Date.now()) {
      const current = getActive(address, now) || { startedAt: now, count: 0 };
      current.count += 1;
      failures.set(address, current);
    },
    clear(address) {
      failures.delete(address);
    },
  };
}
