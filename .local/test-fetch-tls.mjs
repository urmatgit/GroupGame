process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
fetch('https://127.0.0.1:5443/health/ready')
  .then((r) => console.log('status', r.status))
  .catch((e) => console.log('ERR', e.message));