process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
const API = 'https://127.0.0.1:5443';
(async () => {
  const login = await fetch(API + '/api/auth/login', { method:'POST', headers:{'Content-Type':'application/json'}, body: JSON.stringify({email:'player1@groupgame.local', password:'Player123!'}) });
  const token = (await login.json()).accessToken;
  for (const q of ['Москва, Красная площадь', 'ул. Тверская, 1']) {
    const res = await fetch(API + '/api/map/geocode?query=' + encodeURIComponent(q), { headers: { Authorization: 'Bearer ' + token } });
    const data = await res.json();
    console.log(q, '->', res.status, JSON.stringify(data.items.slice(0,2)));
  }
})();