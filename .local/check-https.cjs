const https = require('node:https');
function check(host, port, path) {
  return new Promise((resolve) => {
    https.get({ host, port, path, rejectUnauthorized: false }, (res) => {
      let data = ''; res.on('data', (c) => (data += c)); res.on('end', () => resolve(`https://${host}:${port}${path} -> ${res.statusCode} len=${data.length}`));
    }).on('error', (e) => resolve(`https://${host}:${port}${path} -> ERR ${e.message}`));
  });
}
(async () => {
  console.log(await check('127.0.0.1', 5443, '/health/ready'));
  console.log(await check('127.0.0.1', 5173, '/'));
  console.log(await check('127.0.0.1', 8081, '/'));
})();