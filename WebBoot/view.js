const labels=['关羽','林冲','孙悟空','赵云'], directions=['','N','S','W','E'];
const moves={ArrowUp:1,KeyW:1,ArrowDown:2,KeyS:2,ArrowLeft:3,KeyA:3,ArrowRight:4,KeyD:4};
const actions={Space:8,KeyJ:16,KeyK:32,KeyL:64,KeyE:128};
const commands={8:'place_bubble',16:'kick_bubble',32:'push_box',64:'use_needle',128:'trigger_switch'};
const ink='#38250d', cream='#fff8d8', W=1920,H=1080;

// WebGL and native mini games share one scene layout, HUD, input model and battle snapshot renderer.
export function view({manifest, c, ctx, art, playSound, network, cityGate, events, navigator, local, openFull, mini}) {
  const {layout:L, heroes, cities, cityBase} = manifest;
  let page='boot', hero=0, skin=0, muted=false, clear=false, dialogState=null, selected='main',
    city='main', message='', frame=null, user='local_player', pending=0, online=false, focus=-1,
    pointer=null, keyMove=0, padMove=0, pressed=0, busy=false, generation=0;
  const targets=[];
  const title=id=>cities.find(item=>item.city_id===id).city_name;
  function play(key) { if(!muted) playSound(key); }
  function pic(id,r,fit=false,alpha=1) {
    const image=art[id];if(!image) return;
    let [x,y,w,h]=r;
    if(fit) { const k=Math.min(w/image.width,h/image.height);
      x+=(w-image.width*k)/2;y+=(h-image.height*k)/2;w=image.width*k;h=image.height*k; }
    ctx.globalAlpha=alpha;ctx.drawImage(image,x,y,w,h);ctx.globalAlpha=1;
  }
  function text(value,[x,y,w,h],size=30,color=ink,left=false) {
    ctx.font='600 '+size+'px Town, KaiTi, "Microsoft YaHei", sans-serif';
    ctx.fillStyle=color;ctx.textAlign=left?'left':'center';ctx.textBaseline='middle';
    ctx.fillText(value,x+(left?0:w/2),y+h/2+1,w-8);
  }
  function hit(rect,fn,hold=0) { if(fn) targets.push({rect,fn,hold}); }
  function button(key,r,label,fn,color=ink,size=30) {
    pic(key,r);text(label,r,size,color);hit(r,fn);
  }
  function status(s) { message=s;draw(); }
  const net=network(status,(s,me)=>{if(online){busy=false;message='';user=me;update(s);}});
  function close() { dialogState=null;focus=-1;draw(); }
  function dialog(heading,subtitle,body,action,label,cancel=close,back='返回大厅') {
    dialogState={heading,subtitle,body,action,label,cancel,back}; focus=-1;draw();
  }
  const gate=cityGate(cities,art,dialog,close,cityBase);
  function modal() {
    const d=dialogState;
    ctx.fillStyle='rgba(0,0,0,.8)';ctx.fillRect(0,0,W,H);targets.length=0;
    pic('modal',[120,68,1680,944]);
    const rect=k=>{const [x,y,w,h]=L.modal[k];return [x+120,y+68,w,h];};
    text(d.heading,rect('titleText'),47,cream);
    text(d.subtitle,rect('subtitleText'),28);
    pic(heroes[hero],rect('iconSlot'),true);
    text(labels[hero],rect('captionText'),30);
    const [x,y,w]=rect('bodyText');
    d.body.split('\n').forEach((line,i)=>text(line,[x,y+i*54,w,50],29,ink,true));
    button('btn_cancel',rect('btnCancel'),d.back,d.cancel);
    button('btn_confirm',rect('btnConfirm'),d.label,d.action,cream);
    button('btn_close_x',rect('btnCloseX'),'',d.cancel);
  }
  function full() {
    dialog('完整大厅','独立大厅 · 对战资源按需加载','完整大厅提供装扮、手记、赛季与残局工坊。\n初次加载大厅后，对战等内容单独下载。\n可留在主城直接演武。',
      openFull,'进入完整大厅');
  }
  function help() {
    if(mini) return dialog('对战指南','随时返回 · 无体力限制','左侧方向键移动，右侧点击放泡。\n绕到石墙后，避开十字爆炸。\n可踢泡、推箱，被困时点金针自救。',close,'开始准备');
    dialog('演武指南','随时返回 · 无体力限制',
      '方向键或摇杆移动，空格放泡。\n放泡后绕到石墙后，避开十字爆炸。\nJ 踢泡，K 推箱，L 金针自救，E 触发机关。\n选下方城镇可立即演武，登录后可联机。',close,'开始准备');
  }
  function lobby() {
    generation++;net.stop();page='home';online=false;busy=false;frame=null;message='';user='local_player';
    pending=256;keyMove=padMove=0;pointer=null;focus=-1;gate.cancel();
  }
  function fight(id,mode='classic_pvp',remote=false) {
    if(busy) return;
    if(mini) remote=true;
    if(remote && !local && !mini) {full();return;}
    gate.travel(id,async()=>{
      const token=++generation; city=id;
      if(mode==='classic_pvp') selected=id;
      online=remote;frame=null;message='';focus=-1;page='battle';keyMove=padMove=0;pointer=null;
      if(remote) {
        busy=true;status('正在连接灵葫堂…');
        try {await net.play(mode,id,heroes[hero].replace(/-/g,'_'));}
        catch(e) { if(token===generation) {lobby();status(mini?'连接失败，请重试登录或检查服务':'建房失败，请检查登录和服务连接');} }
      } else {
        pending=512 | (id==='desert'?65536:id==='pig'?131072:0) | (hero<<11) | (skin<<13) | (mode==='coop_expedition'?1024:mode==='box_push'?32768:0);
        draw();
      }
    });
  }
  async function signIn() {
    if(busy) return;busy=true;status('正在登录…');
    try { await net.login();status('已登录灵葫堂 · 选择竞技或合作探险'); }
    catch(e) { status(mini?'登录未完成，请检查渠道配置或重试':'登录失败，请检查服务或进入完整大厅'); }
    finally {busy=false;}
  }
  function home() {
    const r=L.home;
    pic('home',[0,0,W,H]);
    text(mini?'灵葫镇  ·  联机对战  ·  免费畅玩  ·  随时开局':'灵葫镇  ·  好友开黑  ·  免费演武  ·  随时开局',r.redlineText,32,cream);
    heroes.forEach((id,i)=>{
      const [x,y,w,h]=r['heroSlot'+(i+1)];
      ctx.save();ctx.beginPath();ctx.rect(x,y,w,h);ctx.clip();
      pic(id,[x-w*.16,y-h*.16,w*1.32,h*1.32],true,i===hero?1:.84);
      ctx.restore();
      text((hero===i?'已选 · ':'')+labels[i],[x,y+h+25,w,40],26,i===hero?'#982d17':ink);
      hit([x,y,w,h+65],()=>{hero=i;message='';draw();});
    });
    [1189,1445].forEach((id,i)=>{
      const slot=r['bubbleSlot'+(i+1)];
      pic(id,slot,true,skin===i+1?1:.76);
      hit(slot,()=>{skin=i+1;message=mini?'大厅预览 · 联机使用账号装扮':'演武试用 · 不授予永久外观';draw();});
    });
    const btn=(key,label,fn,color,size)=>button('btn_'+key,r['btn_'+key],label,fn,color,size);
    btn('clarity',clear?'纯净 · 开':'纯净 · 关',()=>{clear=!clear;draw();},ink,26);
    btn('mute',muted?'静音':'声音',()=>{muted=!muted;draw();},ink,28);
    btn('switch_hero','切换主角',()=>{hero=(hero+1)%4;message='';draw();});
    btn('switch_skin',skin?(mini?'糖泡 · 预览':'糖泡 · 试用'):'切换糖泡',()=>{skin=(skin+1)%3;message='';draw();},ink,26);
    btn('offline',mini?'快速开局':'离线演武',()=>fight(selected),cream,34);
    btn('quick','1–4 人竞技',()=>fight(selected,'classic_pvp',true),cream,32);
    btn('coop','合作探险',()=>fight('exploration','coop_expedition',net.loggedIn),cream,34);
    btn('login',net.loggedIn?'已登录':'登录灵葫堂',signIn,ink,31);
    ['main','desert','pig'].forEach((id,i)=>btn(['shop','ad','pass'][i],title(id),()=>fight(id),
      selected===id?'#9e3218':ink,34));
    btn('season',mini?'推箱对战':'推箱演武',()=>fight(selected,'box_push'));
    btn('cup','操作说明',help);btn('workshop',mini?'联机说明':'完整大厅',mini?()=>dialog('联机说明','随时开局 · 零数值付费','选择城镇即可发起对战。首次游戏需登录。\n角色和糖泡可在大厅预览，联机使用账号装扮。\n网络中断会尝试重新连接。',close,'知道了'):full);
    text(message||labels[hero]+' · '+title(selected)+(mini?'  ｜  选择城镇，登录对战':'  ｜  选择城镇，直接演武'),r.statusText,27);
  }
  function act(bit) {
    if(!frame || dialogState) return;
    if(online) net.send(commands[bit]);
    else pending|=bit;
  }
  function battle() {
    const tile=61.4, left=(W-tile*15)/2, top=H/2-6.5*tile+22;
    pic('court',[0,0,W,H]);
    ctx.fillStyle='rgba(22,38,36,.29)';ctx.fillRect(0,0,W,H);
    pic('arena',[left-.525*tile,top-.36*tile,16.05*tile,13.72*tile]);
    function unit(id,x,y,size=1,shadow=true) {
      const cx=left+x*tile,cy=top+y*tile,w=tile*size;
      if(shadow && !clear) {
        ctx.fillStyle='rgba(38,18,8,.28)';ctx.beginPath();
        if(ctx.ellipse) ctx.ellipse(cx,cy+w*.37,w*.41,w*.105,0,0,Math.PI*2);ctx.fill();
      }
      pic(id,[cx-w/2,cy-w/2,w,w],true);
    }
    const snap=frame;
    if(snap) {
      const wall=city==='desert'?'desert':'wall';
      if(snap.walls?.length) {
        for(const {x,y} of snap.walls) if(x>0 && y>0 && x<14 && y<12) unit(wall,x+.5,y+.5);
      } else for(let y=2;y<12;y+=2) for(let x=2;x<14;x+=2) unit(wall,x+.5,y+.5);
      for(const t of snap.triggers||[]) unit(t.element_id,t.grid_x+.5,t.grid_y+.5,t.active?1.16:.95);
      for(const o of snap.crates||[]) unit(city==='pig'?'pig':'crate',o.grid_x+.5,o.grid_y+.5);
      for(const o of snap.pickups||[]) unit(o.kind,o.grid_x+.5,o.grid_y+.5,.81);
      for(const b of snap.bubbles||[]) {
        const pulse=clear?1:1+.08*Math.sin(snap.tick*(b.fuse_sec<.65?1.3:.5));
        unit(['1189','1445'].includes(b.skin_id)?b.skin_id:'bubble',b.x||b.grid_x+.5,b.y||b.grid_y+.5,pulse);
      }
      for(const f of snap.flames||[]) unit('burst',f.grid_x+.5,f.grid_y+.5,1.2,false);
      for(const m of snap.minions||[]) if(m.hp>0) unit('slime',m.x,m.y,1.1);
      if(snap.boss?.active) {
        const b=snap.boss;
        if(b.telegraph_sec>0) unit('burst',b.skill_target_x+.5,b.skill_target_y+.5,1.3,false);
        unit('boss',b.x,b.y,2.2);
      }
      for(const p of [...snap.players].sort((a,b)=>a.y-b.y)) {
        if(p.state==='dead' || p.state==='eliminated') continue;
        const slug=p.hero_id.replace(/_/g,'-'), name=slug+(p.facing||'s').toLowerCase();
        const me=p.user_id===user;
        unit(art[name]?name:(art[slug]?slug+'s':'guan-yus'),p.x,p.y,1.25);
        if(me) {
          ctx.fillStyle='#ffdd56';ctx.strokeStyle='#6c430d';ctx.lineWidth=2;
          const x=left+p.x*tile,y=top+p.y*tile-44;
          ctx.beginPath();ctx.moveTo(x,y);ctx.lineTo(x-10,y-13);ctx.lineTo(x+10,y-13);ctx.closePath();ctx.fill();ctx.stroke();
        }
        if(p.state==='trapped') unit('trapped',p.x,p.y,1.2,false);
      }
    }
    const group=id=>{
      const {anchor,offset:[x,y],size:[w,h]}=L.groups[id];
      return [anchor==='top-center'?(W-w)/2+x:anchor==='bottom-left'?x:W-w-x,
        anchor.startsWith('top')?y:H-y-h,w,h];
    };
    const child=([x,y],key)=>{const [dx,dy,w,h]=L.hud[key];return [x+dx,y+dy,w,h];};
    const bar=group('topBar'),dpad=group('dpad'),buttons=group('actionCluster');
    pic('top_bar',bar);pic('dpad_compass',dpad);
    const me=snap?.players.find(p=>p.user_id===user);
    let info=title(city)+'  ·  '+(online?'联机':'演武');
    if(snap) info+='  ｜  '+Math.ceil(snap.remaining_sec)+' 秒   泡泡 '+(me?.max_bubbles||1)+
      '   金针 '+(me?.needles||0)+(snap.boss?.active?'   首领 '+snap.boss.hp+'/'+snap.boss.max_hp:'');
    text(info,child(bar,'hudTextInTopBar'),32,cream);
    button('btn_back',child(bar,'btnBackInTopBar'),'返回大厅',lobby,cream);
    for(const [dir,bit] of [['Up',1],['Down',2],['Left',3],['Right',4]])
      hit(child(dpad,'dpad'+dir+'InDpad'),()=>{},bit);
    for(const [name,key,label,bit] of [['PlaceBubble','place_bubble','放泡',8],['KickBubble','kick_bubble','踢泡',16],
      ['PushBox','push_box','推箱',32],['UseNeedle','use_needle','金针自救',64]])
      button('btn_'+key,child(buttons,'btn'+name+'InActions'),label,()=>act(bit),bit===32?ink:cream,bit===8?42:30);
    const hint=message || (me?.state==='trapped'?(mini?'被困！点金针自救':'被困！按 L 或点金针自救'):(snap?.remaining_sec>175 && snap?.tick<105?(mini?'方向键移动 · 点按放泡 · 躲开十字爆炸':'方向键移动 · 空格放泡 · 躲开十字爆炸'):''));
    if(hint) {
      const banner=group('calloutBanner');
      pic('callout_banner',banner);text(hint,child(banner,'calloutTextInBanner'),26);
    }
  }
  function update(s) {
    if(page!=='battle' || dialogState) return;
    frame=s;draw();
    if(s.phase==='finished'||s.type==='match_over') {
      const won=s.players.find(p=>p.user_id===user)?.team_id===s.winner_team;
      dialog(!s.winner_team?'平局':won?'胜利':'再接再厉',title(city)+' · 本局结束',
        '对局已结束。\n可以原地再来一局，或返回大厅切换城镇。',
        ()=>fight(city,s.mode,online),'再来一局',lobby);
    }
  }
  function draw() {
    targets.length=0;
    if(page==='home') home();
    else if(page==='battle') battle();
    if(dialogState) modal();
    if(focus>=0 && targets[focus]) {
      ctx.strokeStyle='#ffec8a';ctx.lineWidth=5;ctx.beginPath();ctx.roundRect(...targets[focus].rect,24);ctx.stroke();
    }
  }
  function at(e) {
    const r=c.getBoundingClientRect(),x=(e.clientX-r.left)*W/r.width,y=(e.clientY-r.top)*H/r.height;
    return targets.find(t=>x>=t.rect[0] && y>=t.rect[1] && x<t.rect[0]+t.rect[2] && y<t.rect[1]+t.rect[3]);
  }
  function press(t) { if(t && !t.hold) {focus=-1;play('ui-click');t.fn();} }
  c.onpointerdown=e=>{
    e.preventDefault();c.setPointerCapture(e.pointerId);
    const target=at(e);
    if(target?.hold) pointer={id:e.pointerId,dir:target.hold};
    else press(target);
  };
  c.onpointermove=e=>{
    const t=at(e);c.style.cursor=t?'pointer':'default';
    if(pointer?.id===e.pointerId) pointer.dir=t?.hold||0;
  };
  c.onlostpointercapture=c.onpointercancel=c.onpointerup=e=>{if(pointer?.id===e.pointerId)pointer=null;};
  events.addEventListener('blur',()=>{keyMove=padMove=0;pointer=null;});
  function select(delta) {
    if(!targets.length) return;
    focus=(focus<0?0:(focus+delta+targets.length)%targets.length);draw();
  }
  function back(){ if(dialogState) dialogState.cancel();else if(page==='battle') lobby(); }
  events.addEventListener('keydown',e=>{
    if(e.ctrlKey||e.metaKey||e.altKey) return;
    const k=e.code;
    if(!(moves[k]||actions[k]||['Enter','Tab','Escape'].includes(k))) return;
    e.preventDefault();if(e.repeat) return;
    if(k==='Escape') back();
    else if(page==='battle'&&!dialogState) { if(moves[k]) keyMove=moves[k];else if(actions[k]) act(actions[k]); }
    else if(k==='Enter'||k==='Space') press(targets[focus<0?0:focus]);
    else select(e.shiftKey||k==='ArrowLeft'||k==='ArrowUp'?-1:1);
  },true);
  events.addEventListener('keyup',e=>{if(keyMove===moves[e.code]) keyMove=0;},true);
  function pad() {
    const device=navigator.getGamepads?.()[0];
    if(!device) {padMove=pressed=0;return;}
    const mask=device.buttons.reduce((v,b,i)=>b.pressed?v|(1<<i):v,0);
    const down=mask&~pressed;pressed=mask;
    if(down&512) back();
    if(page==='battle'&&!dialogState) {
      const [x,y]=device.axes;
      padMove=mask&4096?1:mask&8192?2:mask&16384?3:mask&32768?4:
        Math.max(Math.abs(x),Math.abs(y))<.45?0:Math.abs(x)>Math.abs(y)?(x<0?3:4):(y<0?1:2);
      if(down&1) act(8);if(down&2) act(64);if(down&4) act(16);if(down&8) act(32);
    } else {
      padMove=0;
      if(down&0xf000) select(down&0x5000?-1:1);
      if(down&1) press(targets[focus<0?0:focus]);if(down&2) back();
    }
  }
  events.linghuTown={
    input() {
      pad();
      const bits=pending;pending=0;
      const dir=pointer?.dir||keyMove||padMove;
      if(online) {net.move(directions[dir]);return 0;}
      return bits|dir;
    },
    render(s,sound) { if(!online && page==='battle') {play(sound);update(s);} }
  };
  return ()=>{lobby();c.focus();};
}
