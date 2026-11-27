const https = require('node:https');
https.get({ host: '127.0.0.1', port: 8082, path: '/', rejectUnauthorized: false }, (res) => {
  let data=''; res.on('data',c=>data+=c); res.on('end',()=>console.log('8082 ->', res.statusCode, 'len', data.length));
}).on('error', e=>console.log('8082 ERR', e.message));