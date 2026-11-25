/* HTTPS-прокси перед Expo/Metro dev-сервером.

   Expo CLI больше не умеет --https для web (опция устарела), а платформа должна работать
   только по HTTPS. Поэтому Metro остаётся на http://127.0.0.1:8081 (локально, наружу не смотрит),
   а этот прокси терминирует TLS нашим dev-сертификатом и проксирует HTTP + WebSocket (HMR).

   Запуск:  node scripts/https-proxy.mjs
   Переменные: LISTEN_PORT (по умолчанию 8082), TARGET_PORT (8081), TARGET_HOST (127.0.0.1)
*/
import { createServer } from 'node:https';
import { request as httpRequest } from 'node:http';
import { connect } from 'node:net';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const root = process.env.GROUPGAME_ROOT ?? join(here, '..');
const certDir = join(root, '.local', 'certs');
const pfx = readFileSync(process.env.GROUPGAME_DEV_CERT ?? join(certDir, 'groupgame-dev.pfx'));
const passphrase = readFileSync(join(certDir, 'password.txt'), 'utf8').trim();

const listenHost = process.env.LISTEN_HOST ?? '127.0.0.1';
const listenPort = Number(process.env.LISTEN_PORT ?? 8082);
const targetHost = process.env.TARGET_HOST ?? '127.0.0.1';
const targetPort = Number(process.env.TARGET_PORT ?? 8081);

const server = createServer({ pfx, passphrase }, (request, response) => {
  const proxy = httpRequest(
    {
      host: targetHost,
      port: targetPort,
      path: request.url,
      method: request.method,
      headers: { ...request.headers, host: `${targetHost}:${targetPort}` },
    },
    (proxied) => {
      response.writeHead(proxied.statusCode ?? 502, proxied.headers);
      proxied.pipe(response);
    },
  );

  proxy.on('error', (error) => {
    response.writeHead(502, { 'Content-Type': 'text/plain; charset=utf-8' });
    response.end(`Bad gateway: ${error.message}`);
  });

  request.pipe(proxy);
});

// WebSocket (Expo HMR / React Fast Refresh) — проксируем HTTP Upgrade на Metro.
server.on('upgrade', (request, socket, head) => {
  const proxy = httpRequest({
    host: targetHost,
    port: targetPort,
    path: request.url,
    method: 'GET',
    agent: false,
    headers: { ...request.headers, host: `${targetHost}:${targetPort}` },
  });

  proxy.on('upgrade', (response, proxySocket, proxyHead) => {
    const lines = [`HTTP/1.1 ${response.statusCode} ${response.statusMessage ?? 'Switching Protocols'}`];
    for (let i = 0; i < response.rawHeaders.length; i += 2) {
      lines.push(`${response.rawHeaders[i]}: ${response.rawHeaders[i + 1]}`);
    }
    socket.write(`${lines.join('\r\n')}\r\n\r\n`);
    if (proxyHead?.length) socket.write(proxyHead);
    proxySocket.pipe(socket);
    socket.pipe(proxySocket);
  });

  proxy.on('response', (response) => {
    socket.write(`HTTP/1.1 ${response.statusCode} ${response.statusMessage ?? 'Error'}\r\n\r\n`);
    socket.destroy();
  });

  proxy.on('error', () => socket.destroy());
  socket.on('error', () => proxy.destroy());
  proxy.end();
});

server.listen(listenPort, listenHost, () => {
  console.log(`HTTPS proxy: https://${listenHost}:${listenPort} -> http://${targetHost}:${targetPort}`);
});

process.on('SIGINT', () => server.close(() => process.exit(0)));
process.on('SIGTERM', () => server.close(() => process.exit(0)));
