const https = require('node:https');
https.get({ host: '127.0.0.1', port: 5443, path: '/health/ready', rejectUnauthorized: false }, (res) => {
  let data=''; res.on('data',c=>data+=c); res.on('end',()=>console.log('status',res.statusCode,'body',data.slice(0,80)));
}).on('error', e=>console.log('ERR', e.message));