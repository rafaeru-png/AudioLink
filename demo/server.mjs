import { randomInt } from 'node:crypto';
import { createServer as createHttpServer } from 'node:http';
import { createServer as createHttpsServer } from 'node:https';
import { networkInterfaces } from 'node:os';
import { readFileSync } from 'node:fs';
import { readFile } from 'node:fs/promises';
import { extname, join, normalize, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { attachSignaling } from './signaling.mjs';
import { attachNativeAudio } from './native-audio.mjs';

const root = resolve(join(fileURLToPath(new URL('.', import.meta.url))));
const portArgumentIndex = process.argv.indexOf('--port');
const hostArgumentIndex = process.argv.indexOf('--host');
const pfxArgumentIndex = process.argv.indexOf('--pfx');
const pfxPasswordArgumentIndex = process.argv.indexOf('--pfx-password');
const certArgumentIndex = process.argv.indexOf('--cert');
const keyArgumentIndex = process.argv.indexOf('--key');
const portFromArgument = portArgumentIndex >= 0 ? Number(process.argv[portArgumentIndex + 1]) : NaN;
const port = Number.isFinite(portFromArgument) ? portFromArgument : Number(process.env.PORT || 4173);
const host = hostArgumentIndex >= 0
  ? process.argv[hostArgumentIndex + 1]
  : (process.env.HOST || '127.0.0.1');
const pfxPath = pfxArgumentIndex >= 0 ? process.argv[pfxArgumentIndex + 1] : process.env.AUDIOLINK_PFX;
const pfxPassword = pfxPasswordArgumentIndex >= 0
  ? process.argv[pfxPasswordArgumentIndex + 1]
  : process.env.AUDIOLINK_PFX_PASSWORD;
const certPath = certArgumentIndex >= 0 ? process.argv[certArgumentIndex + 1] : process.env.AUDIOLINK_CERT;
const keyPath = keyArgumentIndex >= 0 ? process.argv[keyArgumentIndex + 1] : process.env.AUDIOLINK_KEY;
const pairingCode = process.env.AUDIOLINK_PAIRING_CODE || String(randomInt(100000, 1000000));
const protocol = pfxPath || (certPath && keyPath) ? 'https' : 'http';

const contentTypes = new Map([
  ['.html', 'text/html; charset=utf-8'],
  ['.css', 'text/css; charset=utf-8'],
  ['.js', 'text/javascript; charset=utf-8'],
  ['.mjs', 'text/javascript; charset=utf-8'],
  ['.json', 'application/json; charset=utf-8'],
  ['.svg', 'image/svg+xml'],
]);

const requestHandler = async (request, response) => {
  if (request.method !== 'GET') {
    response.writeHead(405, { 'Content-Type': 'text/plain; charset=utf-8' });
    response.end('Método não permitido');
    return;
  }

  try {
    const requestPath = decodeURIComponent(new URL(request.url, protocol + '://' + request.headers.host).pathname);
    if (requestPath === '/api/session') {
      const urls = canAdvertiseLan(host)
        ? getLanAddresses().map((address) => protocol + '://' + address + ':' + port + '/phone?code=' + pairingCode)
        : [];
      response.writeHead(200, {
        'Content-Type': 'application/json; charset=utf-8',
        'Cache-Control': 'no-store',
      });
      response.end(JSON.stringify({
        transport: 'pcm-local-lan',
        directPhoneAudio: true,
        pairingCode,
        phonePath: '/phone?code=' + pairingCode,
        phoneUrls: urls,
        lanAvailable: urls.length > 0,
        secureContextRequiredForCamera: protocol !== 'https',
        transportProtocol: protocol,
      }));
      return;
    }

    const relativePath = requestPath === '/'
      ? 'index.html'
      : requestPath === '/phone'
        ? 'phone.html'
        : requestPath.replace(/^\/+/, '');
    const filePath = normalize(resolve(join(root, relativePath)));
    const rootPrefix = root + (process.platform === 'win32' ? '\\' : '/');

    if (filePath !== root && !filePath.startsWith(rootPrefix)) {
      response.writeHead(403, { 'Content-Type': 'text/plain; charset=utf-8' });
      response.end('Acesso negado');
      return;
    }

    const body = await readFile(filePath);
    response.writeHead(200, {
      'Content-Type': contentTypes.get(extname(filePath).toLowerCase()) || 'application/octet-stream',
      'Cache-Control': 'no-store',
    });
    response.end(body);
  } catch (error) {
    const status = error?.code === 'ENOENT' ? 404 : 500;
    response.writeHead(status, { 'Content-Type': 'text/plain; charset=utf-8' });
    response.end(status === 404 ? 'Arquivo não encontrado' : 'Erro ao servir o AudioLink');
  }
};

const server = protocol === 'https'
  ? createHttpsServer(pfxPath
    ? { pfx: readFileSync(resolve(pfxPath)), passphrase: pfxPassword }
    : { cert: readFileSync(resolve(certPath)), key: readFileSync(resolve(keyPath)) }, requestHandler)
  : createHttpServer(requestHandler);

const signaling = attachSignaling(server, { pairingCode });
const nativeAudio = attachNativeAudio(server, { pairingCode });

server.listen(port, host, () => {
  const addresses = host === '0.0.0.0'
    ? getLanAddresses().map((address) => protocol + '://' + address + ':' + port)
    : [protocol + '://' + host + ':' + port];
  console.log('AudioLink transporte local disponível');
  console.log(JSON.stringify({
    pc: protocol + '://' + host + ':' + port + '/',
    phoneUrls: addresses.map((address) => address + '/phone?code=' + pairingCode),
    pairingCode,
    roles: signaling.connectedRoles(),
    nativeAudio: nativeAudio.connected(),
  }, null, 2));
});

function getLanAddresses() {
  const addresses = [];
  for (const entries of Object.values(networkInterfaces())) {
    for (const entry of entries || []) {
      if (entry.family === 'IPv4' && !entry.internal) {
        addresses.push(entry.address);
      }
    }
  }
  return [...new Set(addresses)];
}

function canAdvertiseLan(bindHost) {
  return bindHost === '0.0.0.0'
    || bindHost === '::'
    || !['127.0.0.1', '::1', 'localhost'].includes(String(bindHost).toLowerCase());
}
