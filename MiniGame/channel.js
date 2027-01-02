// The SDK returns one-use codes. Only the platform server knows the AppSecret.
const identity = require('./identity.js');
function call(sdk, method, options, timeout) {
  return new Promise((resolve, reject) => {
    const fail = () => { clearTimeout(timer); reject(Error('channel unavailable')); };
    const timer = setTimeout(fail, timeout);
    try {
      sdk[method]({...options, success: value => { clearTimeout(timer); resolve(value); }, fail});
    } catch (_) { fail(); }
  });
}

exports.channel = function channel(sdk, config, status, snapshot) {
  const {origin} = config;
  let session, signingIn, room, socket, sequence=0, serial=0, retries=0, lastMove, open=false;
  async function request(route, data, token) {
    const header = {'content-type':'application/json'};
    if (token) header.Authorization = 'Bearer ' + token;
    const reply = await call(sdk,'request',{url:origin+'/api/v1/'+route,method:'POST',
      data,header,timeout:10000,dataType:'json'},11000);
    if (reply.statusCode === 401 && token && session?.token === token) session = null;
    const pending = route==='rooms/rematch' && reply.statusCode===202 && reply.data?.pending===true;
    if ((reply.statusCode!==200 && !pending) || reply.data?.ok!==true) throw Error('platform rejected request');
    return reply.data;
  }
  async function exchange() {
    const data=await identity.exchange(sdk, config, call, request);
    session={token:data.token,user:data.profile.user_id,done:data.profile.tutorial_done,expires:data.expires_at};
  }
  function valid() { return !!session && session.expires>Date.now()/1000+30; }
  async function login() {
    if (valid()) return;
    if (!signingIn) signingIn=exchange().finally(()=>{signingIn=null;});
    return signingIn;
  }
  function stop() {
    serial++;open=false;lastMove=null;room=null;
    const old=socket;socket=null;
    if (old) {try {old.close({code:1000,reason:'leave'});} catch (_) {}}
  }
  function attach(ticket, generation) {
    const url=ticket.battle_ws_url;
    const expected=identity.ws(config);
    if (typeof url!=='string' || !url.startsWith(expected+'/') || /[?#\\]/.test(url) ||
        !ticket.ticket || !room) throw Error('unexpected battle service');
    const task=sdk.connectSocket({url:url+'?room_id='+encodeURIComponent(room)+'&ticket='+encodeURIComponent(ticket.ticket),
      success(){},fail(){}});
    if (!task || !task.onMessage) throw Error('socket unavailable');
    socket=task;
    const active=()=>generation===serial && socket===task;
    const onLost=async()=>{
      if (!active()) return;
      open=false;socket=null;lastMove=null;
      try {task.close({});} catch (_) {}
      while (generation===serial && ++retries<=3) {
        status('正在重连…');
        await new Promise(done=>setTimeout(done,800*retries));
        if (generation!==serial) return;
        try {
          const next=await request('rooms/reconnect',{room_id:room},session.token);
          if(generation===serial) attach(next,generation);
          return;
        } catch (_) {}
      }
      if (generation===serial) {stop();status('连接中断，请返回大厅重试');}
    };
    task.onOpen(()=>{if(active()) open=true;});
    task.onMessage(event=>{
      if (!active() || typeof event.data!=='string') return;
      let snap;
      try {snap=JSON.parse(event.data);} catch (_) {return;}
      if (snap.room_id!==room || !Array.isArray(snap.players)) return;
      retries=0;snapshot(snap,session.user);
      if (snap.phase==='finished' || snap.type==='match_over') stop();
    });
    task.onError(onLost);
    task.onClose(onLost);
    setTimeout(()=>{if(active()&&!open)onLost();},10000);
  }
  async function play(mode, city, hero) {
    stop();
    const generation=serial;
    await login();
    if(generation!==serial) return;
    const token=session.token;
    const {profile}=await request('profile',{},token);
    if (generation!==serial) return;
    if (hero && hero!==profile.selected_hero_id) {
      const saved={expected_version:profile.save_version,selected_hero_id:hero};
      for (const key of ['bubble','outfit','resonance','frame','companion','mount_skin','dye'])
        saved['equipped_'+key]=profile['equipped_'+key]||'';
      await request('profile/save',saved,token);
      if(generation!==serial) return;
    }
    const result=await request('rooms/create',{mode,map_id:city==='main'?'spring_town_01':city,
      bot_difficulty:'normal',affix:mode==='coop_expedition'?'treasure_drop':'chain_fire'},token);
    if(generation!==serial) return;
    room=result.room.room_id;
    const started=await request('rooms/start',{room_id:room},token);
    if(generation!==serial) return;
    retries=sequence=0;
    attach(started,generation);
  }
  function send(cmd,dir='') {
    if(open && socket) socket.send({data:JSON.stringify({cmd,dir,seq:++sequence})});
  }
  return {login,play,stop,send,get user(){return session?.user;},get tutorialDone(){return session?.done;},
    async api(route,data){await login();return request(route,data,session.token);},
    connect(id,ticket){stop();room=id;retries=sequence=0;attach(ticket,serial);},
    get loggedIn(){return valid();},
    move(dir){if(open && lastMove!==dir) {lastMove=dir;send(dir?'move':'stop',dir);}}};
};
