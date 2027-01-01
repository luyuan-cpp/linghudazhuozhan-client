// Web adapter for the same platform, ticket and battle protocol as the full Unity client.
const local = ['localhost','127.0.0.1','[::1]'].includes(location.hostname);
const base = local ? 'http://127.0.0.1:19480' : location.origin;
export function network(status, snapshot) {
  let token, user, done, room, socket, serial=0, seq=0, lastMove, reconnects;
  async function post(route, data) {
    const headers={'Content-Type':'application/json'};
    if(token) headers.Authorization='Bearer '+token;
    const response=await fetch(base+'/api/v1/'+route,{method:'POST',headers,body:JSON.stringify(data),
      signal:AbortSignal.timeout(10000),redirect:'error'});
    if(response.status===401) token=null;
    if(!response.ok) throw Error('HTTP '+response.status);
    const result=await response.json();
    if(!result.ok) throw Error('Service error');
    return result;
  }
  async function login() {
    if(token) return;
    // Channel authentication remains in the full client. Never send a dev identity to a public origin.
    if(!local) throw Error('需要在完整大厅进行渠道登录');
    const id=localStorage.getItem('lh-web-guest') || 'town_'+crypto.randomUUID().replaceAll('-','').slice(0,16);
    const r=await post('auth/login',{user_id:id,nickname:'灵葫道友',platform:'webgl'});
    localStorage.setItem('lh-web-guest',id);
    token=r.token; user=r.profile.user_id; done=r.profile.tutorial_done;
  }
  function stop() {
    serial++; room=null; lastMove=null;
    if(socket) {socket.onclose=null;socket.close();socket=null;}
  }
  function attach(ticket, generation) {
    const url=new URL(ticket.battle_ws_url);
    if(!(url.protocol==='wss:' && url.host===location.host) &&
       !(local && url.protocol==='ws:' && ['127.0.0.1','localhost'].includes(url.hostname) && url.port==='19500'))
      throw Error('不支持的战斗服地址');
    url.searchParams.set('room_id',room);
    url.searchParams.set('ticket',ticket.ticket);
    socket=new WebSocket(url);
    socket.onmessage=event=>{
      if(generation!==serial) return;
      const snap=JSON.parse(event.data);
      if(snap.room_id!==room || !snap.players) return;
      reconnects=0;
      snapshot(snap,user);
      if(snap.phase==='finished' || snap.type==='match_over') stop();
    };
    socket.onclose=async()=>{
      if(!room || generation!==serial) return;
      lastMove=null;
      while(generation===serial && ++reconnects<=3) {
        status('正在重连…');
        await new Promise(resolve=>setTimeout(resolve,reconnects*800));
        if(generation!==serial) return;
        try {
          const next=await post('rooms/reconnect',{room_id:room});
          if(generation===serial) attach(next,generation);
          return;
        } catch { /* retry with a fresh ticket */ }
      }
      if(generation===serial) { stop(); status('连接中断，请返回大厅重试'); }
    };
  }
  async function play(mode, city) {
    stop();
    const generation=serial;
    await login();
    if(serial!==generation) return;
    const created=await post('rooms/create',{mode,map_id:city==='main'?'spring_town_01':city,
      bot_difficulty:'normal',affix:mode==='coop_expedition'?'treasure_drop':'chain_fire'});
    if(serial!==generation) return;
    room=created.room.room_id;
    const started=await post('rooms/start',{room_id:room});
    if(serial!==generation) return;
    seq=0; reconnects=0; attach(started,generation);
  }
  function send(cmd,dir='') {
    if(socket?.readyState===WebSocket.OPEN) socket.send(JSON.stringify({cmd,dir,seq:++seq}));
  }
  return {login,stop,play,api:post,get user(){return user;},get tutorialDone(){return done;},
    connect(id,ticket) {stop(); room=id;seq=reconnects=0;attach(ticket,serial);},
    get loggedIn(){return !!token;},move(dir) {
    if(dir!==lastMove && socket?.readyState===WebSocket.OPEN) {
      lastMove=dir;send(dir?'move':'stop',dir);
    }
  },send};
}
