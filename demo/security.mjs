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

/**
 * Accept only private IPv4 ranges that can normally be reached by another
 * device on the same LAN. Virtual adapters, link-local addresses and public
 * or VPN addresses must not be advertised as the phone URL.
 */
export function isPrivateLanIPv4(address) {
  if (typeof address !== 'string') return false;
  const octets = address.split('.').map(Number);
  if (octets.length !== 4 || octets.some((octet) => !Number.isInteger(octet) || octet < 0 || octet > 255)) {
    return false;
  }

  const [first, second] = octets;
  return first === 10
    || (first === 172 && second >= 16 && second <= 31)
    || (first === 192 && second === 168);
}

export function sortLanAddresses(addresses) {
  return [...new Set(addresses.filter(isPrivateLanIPv4))].sort((left, right) => {
    const leftOctets = left.split('.').map(Number);
    const rightOctets = right.split('.').map(Number);
    // Home/office Wi-Fi commonly uses 192.168.x.x. Prefer it when several
    // private adapters are present so the generated link is useful by default.
    const familyRank = (octets) => octets[0] === 192 ? 0 : octets[0] === 10 ? 1 : 2;
    const familyDifference = familyRank(leftOctets) - familyRank(rightOctets);
    if (familyDifference !== 0) return familyDifference;
    return left.localeCompare(right, undefined, { numeric: true });
  });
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
