const https = require('node:https');
https.get({ host: '127.0.0.1', port: 5173, path: '/', rejectUnauthorized: false }, (res) => {
  let data = '';
  res.on('data', (chunk) => (data += chunk));
  res.on('end', () => console.log('status', res.statusCode, 'len', data.length));
}).on('error', (error) => console.log('ERR', error.message));