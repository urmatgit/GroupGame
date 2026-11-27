process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
const API='https://127.0.0.1:5443';
(async()=>{
 const login=await fetch(API+'/api/auth/login',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({email:'player1@groupgame.local',password:'Player123!'})});
 const t=(await login.json()).accessToken;
 for (const q of ['Москва, Красная площадь, Москва','Красная площадь, Москва','Москва, Красная площадь']) {
   const r=await fetch(API+'/api/map/geocode?query='+encodeURIComponent(q),{headers:{Authorization:'Bearer '+t}});
   const j=await r.json();
   console.log(q,'->',r.status, j.items.length, j.items[0]?.displayName ?? '');
 }
})();