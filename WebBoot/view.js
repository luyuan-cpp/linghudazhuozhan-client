const labels=['关羽','林冲','孙悟空','赵云'], directions=['','N','S','W','E'];
const moves={ArrowUp:1,KeyW:1,ArrowDown:2,KeyS:2,ArrowLeft:3,KeyA:3,ArrowRight:4,KeyD:4};
const actions={Space:8,KeyJ:16,KeyK:32,KeyL:64,KeyE:128};
const commands={8:'place_bubble',16:'kick_bubble',32:'push_box',64:'use_needle',128:'trigger_switch'};
const ink='#38250d', cream='#fff8d8', W=1920,H=1080;

// WebGL and native mini games share one scene layout, HUD, input model and battle snapshot renderer.
export function view({manifest, c, ctx, art, playSound, network, cityGate, events, navigator, local, openFull, mini, storage, share, inviteCode}) {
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
  function close() { codeInput=null;dialogState=null;focus=-1;draw(); }
  function dialog(heading,subtitle,body,action,label,cancel=close,back='返回大厅',dismiss=cancel,extra=null,options=null) {
    codeInput=null;
    dialogState={heading,subtitle,body,action,label,cancel,back,dismiss,extra,options}; focus=-1;draw();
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
    if(d.extra) button('btn_cancel',rect('captionText'),d.extra.label,d.extra.run);
    else text(labels[hero],rect('captionText'),30);
    const [x,y,w]=rect('bodyText');
    d.options?.forEach((o,i)=>button('btn_cancel',[x+50,y+80*i,w-100,76],o.label,o.run));
    d.body.split('\n').forEach((line,i)=>text(line,[x,y+i*54,w,50],29,ink,true));
    if(codeInput!==null) {
      for(let i=0;i<10;i++) {
        const n=String((i+1)%10);
        button('btn_cancel',[x+(i%5)*134,y+40+Math.floor(i/5)*123,130,110],n,()=>digit(n),ink,42);
      }
    }
    button('btn_cancel',rect('btnCancel'),d.back,d.cancel);
    button('btn_confirm',rect('btnConfirm'),d.label,d.action,cream);
    button('btn_close_x',rect('btnCloseX'),'',d.dismiss);
  }
  let party=null, codeInput=null, pollTimer, notice='';
  const codeOK=code=>typeof code==='string' && /^[1-9][0-9]{5}$/.test(code);
  const mapId=id=>id==='main'?'spring_town_01':id;
  const names=['青竹 月下 金葫 春风','奇阵 追影 破局 试剑','迂回诱敌 抢中压制 开箱发育','常规 陪练 宗师',
    '60秒 90秒 120秒','火力加一 标准 全员加速 双针开局','本地战术 免费军师','开 关'].map(s=>s.split(' '));
  const personas=['trickster','rusher','farmer'],levels=['normal','casual','master'],rules=['chain_fire','standard','speed_festival','treasure_drop'];
  const fields=['阵名上','阵名下','对手','难度','时长','规则','军师','彩蛋'];
  let challenge=null;
  // Author boards share the normal battle assets and input surface, never a local win flag.
  let draft, undo, brush, cursor;
  const brushes=['木箱','石墙','擦除'];
  const summary=p=>'木箱 '+p.crates.length+' 个    石墙 '+(p.walls?.length||0)+' 块    限用 '+p.bubble_limit+' 泡';
  function newBoard() {
    openBoard({title:'道友残局',puzzle_id:'',spec_revision:0,bubble_limit:3,crates:[],walls:[]});
  }
  function myList(list,i=0) {
    if(!list.length) return dialog('我的残局','先试玩，通关自动发布',
      '点格摆放木箱或石墙，同格再点即可移除。\n左上角是起点，限泡数可调为 1 到 20。\n可只存草稿，通关后再分享挑战码。',
      newBoard,'新建残局',workshop,'返回工坊');
    const p=list[i], code=p.challenge_code;
    dialog('我的残局','第 '+(i+1)+' / '+list.length+' 题    ·    第 '+p.spec_revision+' 版',
      summary(p)+'\n'+(code?'已发布  ·  挑战码 '+code:'草稿  ·  仅自己可见')+'\n'+(code?'分享给好友，或重新编辑。':'继续编辑，试玩通关即可发布。'),
      ()=>code?published(p):openBoard(p),code?'查看分享':'继续编辑',
      ()=>myList(list,(i+1)%list.length),'下一题',workshop,
      list.length<10?{label:'新建残局',run:newBoard}:null);
  }
  async function mine(proof) {
    const g=connecting();
    try {
      await net.login();
      for(let step=0;step<6 && g===generation;step++) {
        const {puzzles}=await net.api('workshop/mine',{});
        if(g!==generation) return;
        if(!proof) return myList(puzzles);
        const p=puzzles.find(x=>x.puzzle_id===proof.puzzle_id && x.spec_revision===proof.spec_revision);
        if(!p) break;
        if(p.status==='published' && codeOK(p.challenge_code)) return published(p);
        await new Promise(resolve=>setTimeout(resolve,650));
      }
    } catch {}
    if(g===generation) dialog('我的残局','暂未确认发布状态','请稍后重新查询我的残局，核对版本和挑战码。',()=>mine(),'重新查询',workshop,'返回工坊');
  }
  function published(p,note='') {
    dialog('已发布','挑战码  '+p.challenge_code+'    ·    第 '+p.spec_revision+' 版',
      summary(p)+'\n好友可在「好友开黑」里输入六位码。\n保存修改后旧码将失效。\n'+note,async()=>{
        const d=dialogState;
        try {await share(p.challenge_code,true);if(d===dialogState) published(p,mini?'挑战码 '+p.challenge_code:'已复制挑战链接');}
        catch {if(d===dialogState) published(p,'请分享挑战码 '+p.challenge_code);}
      },'分享挑战',()=>mine(),'我的残局',lobby,{label:'重新编辑',run:()=>openBoard(p)});
  }
  function openBoard(p) {
    gate.travel('main',()=>{
      draft={...p,walls:p.walls||[]}; undo=[];brush=0;cursor=[2,1];
      page='editor';city='main';frame=null;message='点格摆放，同格移除。点击木箱按钮切换工具。';close();
    });
  }
  function change(patch) {
    if(undo.length>=100) undo.shift();
    undo.push(draft);
    draft={...draft,...patch};message='';draw();
  }
  function paint(x,y) {
    if(x===1 && y===1) return status('左上角是起点，请留空');
    cursor=[x,y];
    const keep=c=>c.x!==x || c.y!==y;
    const crates=draft.crates.filter(keep),walls=draft.walls.filter(keep);
    if(brush===0 && crates.length===draft.crates.length) crates.push({x,y});
    if(brush===1 && walls.length===draft.walls.length) walls.push({x,y});
    if(crates.length>40 || walls.length>40) return status('木箱与石墙各最多 40 个');
    if(brush===2 && crates.length===draft.crates.length && walls.length===draft.walls.length) return draw();
    change({crates,walls});
  }
  function editInput(bit) {
    message='';
    if(bit>0 && bit<5) {
      cursor=[Math.min(13,Math.max(1,cursor[0]+(bit===4)-(bit===3))),
              Math.min(11,Math.max(1,cursor[1]+(bit===2)-(bit===1)))];
    } else if(bit===8) return paint(...cursor);
    else if(bit===16) brush=(brush+1)%3;
    else if(bit===32) {if(undo.length) draft=undo.pop();else message='没有可撤销的操作';}
    else if(bit===64) return change({bubble_limit:draft.bubble_limit%20+1});
    else if(bit===128) return finishEdit();
    draw();
  }
  function exitEditor() {
    if(!undo.length) return lobby();
    dialog('退出编辑','本次未保存的修改将丢失','已保存的版本不受影响。',close,'继续编辑',lobby,'放弃修改',close);
  }
  function finishEdit() {
    if(!draft.crates.length) return status('请先摆放一个木箱');
    if(!undo.length && draft.challenge_code) {lobby();return published(draft);}
    dialog('试玩发布',summary(draft),
      '试玩将先保存草稿。通关后自动发布。\n未通关可以继续修改，再次尝试。'+
      (draft.status==='published'?'\n保存后，之前分享的挑战码将失效。':''),
      ()=>submitBoard(true),'试玩发布',()=>submitBoard(false),'只存草稿',close,{label:'继续编辑',run:close});
  }
  async function submitBoard(playNow) {
    const g=connecting();
    try {
      await net.login();
      if(g!==generation) return;
      if(undo.length || !draft.puzzle_id) {
        const {puzzle_id,spec_revision,title,hint,tile_theme,bubble_limit,crates,walls}=draft;
        const {puzzle}=await net.api('workshop/save',{puzzle_id,spec_revision,title,hint,tile_theme,bubble_limit,crates,walls});
        if(g!==generation) return;
        draft={...puzzle,walls:puzzle.walls||[]};undo=[];
      }
      if(!playNow) return dialog('草稿已保存','仅自己可见  ·  第 '+draft.spec_revision+' 版',summary(draft)+
        '\n现在试玩，清空木箱后自动发布。',()=>submitBoard(true),'试玩发布',close,'继续编辑',lobby);
      const {puzzle_id,spec_revision}=draft;
      const ticket=await net.api('workshop/play',{puzzle_id,spec_revision,is_author_verify:true});
      if(g!==generation) return;
      if(!ticket.is_author_verify || ticket.puzzle_id!==puzzle_id) throw Error();
      net.connect(ticket.room_id,ticket);
      challenge={...draft,trial:true};online=true;user=net.user;page='battle';frame=null;guide=false;
      message='正在进入试玩…';keyMove=padMove=0;pointer=null;close();
    } catch {
      if(g===generation) dialog('未能完成','请检查网络或版本变化','最多可存 10 道题。可以继续编辑或重新读取。',close,'继续编辑',()=>{lobby();mine();},'重新读取',close);
    }
  }
  function editorHud(tile,left,top,unit,bar,dpad,buttons,child,group) {
    const p=draft;
    for(let y=1;y<=11;y++) for(let x=1;x<=13;x++) {
      const r=[left+x*tile,top+y*tile,tile,tile];
      ctx.fillStyle=(x+y)%2?'rgba(56,37,13,.09)':'rgba(255,248,216,.16)';
      ctx.fillRect(...r);
      if(x===cursor[0] && y===cursor[1]) {
        ctx.lineWidth=4;ctx.strokeStyle='#ad5019';ctx.beginPath();ctx.rect(...r);ctx.stroke();
      }
      hit(r,()=>paint(x,y));
    }
    unit('guan-yus',1.5,1.5,1.25);
    for(const c of p.crates) unit('crate',c.x+.5,c.y+.5);
    for(const c of p.walls) unit('wall',c.x+.5,c.y+.5);
    text('逐格编辑    ·    '+summary(p),child(bar,'hudTextInTopBar'),32,cream);
    button('btn_back',child(bar,'btnBackInTopBar'),'退出编辑',exitEditor,cream);
    ['Up','Down','Left','Right'].forEach((dir,i)=>hit(child(dpad,'dpad'+dir+'InDpad'),()=>editInput(i+1)));
    button('btn_place_bubble',child(buttons,'btnPlaceBubbleInActions'),'完成',finishEdit,cream,42);
    button('btn_kick_bubble',child(buttons,'btnKickBubbleInActions'),brushes[brush]+'   ›',()=>editInput(16),cream);
    button('btn_push_box',child(buttons,'btnPushBoxInActions'),'撤销',()=>editInput(32));
    button('btn_use_needle',child(buttons,'btnUseNeedleInActions'),'限泡 '+p.bubble_limit+'   ›',()=>editInput(64),cream);
    const banner=group('calloutBanner');
    pic('callout_banner',banner);
    text(message||'点格摆放 · 同格移除 · 右下角切换工具与限泡数',child(banner,'calloutTextInBanner'),26);
  }
  function workshop() {
    dialog('战术工坊','灵葫镇  ·  六位挑战码  ·  不计收益',
      '\n\n自定对手和规则，独自试招或双人迎战。\n收到挑战码？在「好友开黑」里输入即可。',
      ()=>catalog('menu'),'模板与残局',()=>edit(Array(8).fill(0),0),'创建模板',close,
      {label:mini?'推箱对战':'推箱演武',run:()=>fight(selected,'box_push')},
      [{label:'我的残局   ·   逐格编辑与发布',run:()=>mine()}]);
  }
  function edit(v,start) {
    const label=i=>names[i][v[i]], title=label(0)+label(1);
    const template={title,persona:personas[v[2]],difficulty:levels[v[3]],seconds:60+30*v[4],
      affix:rules[v[5]],advisor:v[6]===1,banter:v[7]===0};
    dialog('创建模板',title+'  ·  '+(start?'2 / 2':'1 / 2')+'  ·  点击各项切换','',
      ()=>start?catalog('save',template):edit(v,4),start?'保存并取码':'下一步',
      ()=>start?edit(v,0):workshop(),start?'上一步':'返回工坊',close,null,
      fields.slice(start,start+4).map((f,n)=>({label:f+'     '+label(start+n)+'   ›',run:()=>{
        const i=start+n;v[i]=(v[i]+1)%names[i].length;edit(v,start);
      }})));
  }
  async function catalog(action,template,code) {
    const g=connecting();
    try {
      await net.login();
      if(g!==generation) return;
      const r=await net.api('workshop/challenges',{action,template,code});
      if(g!==generation) return;
      if(r.challenge) detail(r.challenge);
      else if(action==='remove') catalog('menu');
      else browse(r.challenges,0);
    } catch {if(g===generation) dialog('工坊暂不可用','每人可存 12 个模板','请检查网络或清理旧模板后再试。',workshop,'返回工坊');}
  }
  function describe(t) {
    if(t.puzzle_id) return '用 '+t.bubble_limit+' 个泡泡，在 120 秒内清空所有木箱。\n在交叉点放泡，躲开十字水波。\n好友将挑战同一版残局。';
    return [names[2][personas.indexOf(t.persona)],names[3][levels.indexOf(t.difficulty)],t.seconds+' 秒'].join('  ·  ')+
      '\n'+names[5][rules.indexOf(t.affix)]+'  ·  彩蛋'+(t.banter?'开':'关')+'\n'+
      (t.advisor?'免费军师开，不可用时本地接管':'本地战术，无外部军师');
  }
  function browse(items,i) {
    if(!items?.length) return workshop();
    const t=items[i];
    dialog(t.title,(i+1)+' / '+items.length+'  ·  挑战码 '+t.code,describe(t),()=>detail(t),'选择挑战',
      ()=>browse(items,(i+1)%items.length),'下一项',workshop,t.puzzle_id?null:{label:'删除模板',run:()=>
        dialog('删除模板',t.title+'  ·  '+t.code,'删除后，这个挑战码将失效。',()=>catalog('remove',undefined,t.code),'确认删除',()=>browse(items,i),'取消')});
  }
  function detail(t,note='') {
    const puzzle=!!t.puzzle_id;
    dialog(t.title,'挑战码 '+t.code+'  ·  同码同图  ·  不计收益',describe(t)+'\n'+note,
      ()=>launch(t,false),puzzle?'开始破阵':'单人挑战',puzzle?workshop:()=>launch(t,true),puzzle?'返回工坊':'邀请搭档',close,
      {label:'分享挑战',run:async()=>{
        const d=dialogState;
        try {await share(t.code,true);if(d===dialogState) detail(t,mini?'挑战码 '+t.code:'已复制挑战链接');}
        catch {if(d===dialogState) detail(t,'请分享挑战码 '+t.code);}
      }});
  }
  function launch(t,duo) {
    gate.travel('main',async()=>{
      const g=connecting();
      try {
        await net.login();
        if(g!==generation) return;
        const challenge_code=t.code;
        city='main';
        let ticket;
        if(t.puzzle_id) ticket=await net.api('workshop/play',{challenge_code});
        else {
          const {room:r}=await net.api('rooms/create',{challenge_code,friend_room:duo});
          if(g!==generation) {net.api('rooms/leave',{room_id:r.room_id}).catch(()=>{});return;}
          if(duo) {party=r;notice='';waitRoom();watch();return;}
          ticket=await net.api('rooms/start',{room_id:r.room_id});
          if(ticket.room_id!==r.room_id) throw Error();
        }
        if(g!==generation) return;
        net.connect(ticket.room_id,ticket);
        challenge=t;online=true;user=net.user;page='battle';frame=null;guide=null;
        message='正在进入挑战…';keyMove=padMove=0;pointer=null;close();
      } catch {if(g===generation) dialog('挑战未开启','请检查网络或重新选关','模板可能已删除，或残局已更新。',workshop,'返回工坊');}
    });
  }
  function partyMenu() {
    if(busy) return;
    dialog('好友开黑','2 至 4 人  ·  六位房间码','建房后邀请好友，全员准备后开战。\n房间码和挑战码都可以在下方输入。',
      ()=>pickMap(selected),'创建房间',()=>entry(''),'输入房间码',close,
      {label:'2v2 组队',run:()=>pickMap(selected==='exploration'?'main':selected,true)});
  }
  function pickMap(id,duo=false) {
    const ids=['main','desert','pig'],coop=id==='exploration';
    if(!duo) ids.push('exploration');
    dialog(duo?'2v2 组队':'创建房间',title(id)+'  ·  '+(coop?'合作探险':'经典竞技'),
      duo?'满四人后房主可换搭档，全员准备后开战。\n靠近队友或消耗金针远程救援。\n两人接力开阵，破箱并抵御水波。':
      '房间码有效期 15 分钟。\n只加载所选地图，好友确认后加入。\n切换地图可选择合作探险。',
      ()=>gate.travel(id,()=>enterParty(id,null,duo)), '确认建房',
      ()=>pickMap(ids[(ids.indexOf(id)+1)%ids.length],duo),'切换地图',partyMenu);
  }
  function entry(code) {
    dialog('房间码或挑战码',code.padEnd(6,'_').split('').join('   '),'',
      codeOK(code)?()=>lookup(code):null,'加入房间',()=>entry(code.slice(0,-1)),'删除一位',close);
    codeInput=code;
    draw();
  }
  function digit(n) {
    if(codeInput.length<6 && (codeInput||n!=='0')) entry(codeInput+n);
  }
  function invite(code) {
    if(page!=='home'||dialogState||busy||!codeOK(code)) return;
    dialog('好友邀请','房间码  '+code,'确认后检查房间或挑战规则。\n加入好友房后点「准备」，等待房主开战。',
      ()=>lookup(code),'加入房间',close,'暂不加入');
  }
  function connecting() {
    dialog('好友开黑','正在检查房间','请稍候…',null,'连接中',lobby,'取消');
    return ++generation;
  }
  function partyError() {
    const again=party?.round>1;
    lobby();status(again?'有人离开、再战已过期或网络中断，可重新建房':'房间已满、已关闭或连接失败，请检查房间码');
  }
  async function lookup(code) {
    const g=connecting();
    try {
      await net.login();
      if(g!==generation) return;
      const {room:r,challenge:t}=await net.api('rooms/lookup',{room_code:code});
      if(g!==generation) return;
      if(t) return detail(t);
      const id=r.map_id==='spring_town_01'?'main':r.map_id;
      if(!['main','desert','pig','exploration'].includes(id)) throw Error();
      gate.travel(id,()=>enterParty(id,r));
    } catch {if(g===generation) partyError();}
  }
  async function enterParty(id,invite,duo=false) {
    const g=connecting();
    try {
      await net.login();
      if(g!==generation) return;
      syncGuide();
      const coop=id==='exploration';
      const {room:r}=invite?await net.api('rooms/join',{room_code:invite.room_code,room_id:invite.room_id}):
        await net.api('rooms/create',{friend_room:true,two_vs_two:duo,map_id:mapId(id),mode:coop?'coop_expedition':'classic_pvp',
          affix:coop?'treasure_drop':'chain_fire'});
      if(g!==generation) {net.api('rooms/leave',{room_id:r.room_id}).catch(()=>{});return;}
      city=id;party=r;notice='';
      waitRoom();watch();
    } catch {if(g===generation) partyError();}
  }
  function decline(id) {
    net.api('rooms/rematch',{room_id:id,decline:true}).catch(()=>{});
    lobby();
  }
  async function rematch(id) {
    lobby();
    const g=++generation;
    dialog('原班再战','正在核对上局比分','请稍候…',null,'连接中',()=>decline(id),'取消');
    try {
      for(let attempt=0;attempt<8;attempt++) {
        if(g!==generation) return;
        const result=await net.api('rooms/rematch',{room_id:id});
        if(result.pending) {await new Promise(done=>setTimeout(done,400));continue;}
        const r=result.room;
        if(g!==generation) {
          net.api('rooms/leave',{room_id:r.room_id}).catch(()=>{});
          return;
        }
        if(!r || r.round<2 || r.room_id===id || r.map_id!==mapId(city)) throw Error();
        party=r;notice='';waitRoom();watch();return;
      }
    } catch { /* Retry without silently changing the roster. */ }
    if(g===generation) dialog('再战未确认','原班再战','请等待上局结算后重试。\n若有人离开或已超过三分钟，请重新建房。',
      ()=>rematch(id),'重试',()=>{decline(id);partyMenu();},'重新建房',()=>decline(id));
  }
  function leaveRoom() {
    if(!party) return;
    clearTimeout(pollTimer);
    const id=party.room_id;
    party=null;
    net.api('rooms/leave',{room_id:id}).catch(()=>{});
  }
  function waitRoom() {
    const r=party,host=net.user===r.host_user_id, ready=r.members.find(m=>m.user_id===net.user)?.ready;
    const duo=r.two_vs_two,full=r.members.length===4;
    const canStart=r.members.length>1&&(!duo||full)&&r.members.every(m=>m.ready);
    const guests=r.members.filter(m=>m.user_id!==r.host_user_id);
    const next=guests[(guests.findIndex(m=>m.team_id===1)+1)%3];
    const list=r.members.map((m,i)=>(duo||r.round>1?(i+1)+'  '+teamName(m)+'   ':'')+(m.user_id===r.host_user_id?(m.ready?'房主':'等房主'):m.ready?'已准备':'待准备')+'   '+
      (m.user_id===net.user?'我':m.nickname.replace(/[\r\n]/g,' ').slice(0,12))).join('\n');
    const locked=busy||r.status!=='waiting';
    const label=locked?'连接中':duo&&!full?'等满四人':host?(canStart?'开战':'等好友准备'):ready?'取消准备':'准备';
    if(r.practice) {
      dialog('房间码  '+r.room_code,'两人迎战双 AI  ·  '+r.members.length+'/2  ·  挑战码 '+r.practice.code,
        list+'\n'+(notice||r.practice.title+'\n'+describe(r.practice)),
        locked||(host&&!canStart)?null:()=>roomAction(host?'start':'ready',!ready),label,
        async()=>{try{await share(r.room_code);notice=mini?'房间码 '+r.room_code:'已复制邀请链接';}
          catch{notice='请分享上方六位房间码';}if(party)waitRoom();},mini?'邀请好友':'复制邀请',busy?()=>{}:lobby);
      return;
    }
    if(r.round>1) {
      const count=r.members.filter(m=>m.ready).length;
      dialog('原班再战  ·  第 '+r.round+' 局',title(city)+'  ·  '+seriesScore(r)+'  ·  已确认 '+count+'/'+r.members.length,
        list+'\n'+(notice||'全员确认后由房主开战，离开会解散再战。'),
        locked||(host&&!canStart)?null:()=>roomAction(host?'start':'ready',!ready),label,
        busy?()=>{}:lobby,'退出再战');
      return;
    }
    dialog('房间码  '+r.room_code,(duo?'2v2  ·  ':'')+title(city)+'   ·   '+r.members.length+'/4   ·   关闭即退出',
      list+'\n'+(notice||(duo&&full?'换搭档后，所有队员需重新准备':'')), locked||(duo&&!full)||(host&&!canStart)?null:()=>roomAction(host?'start':'ready',!ready), label,
      async()=>{
        try {await share(r.room_code);notice=mini?'房间码 '+r.room_code:'已复制邀请链接';}
        catch {notice='请分享上方六位码';}
        if(party) waitRoom();
      },mini?'邀请好友':'复制邀请',busy?()=>{}:lobby,
      duo&&full&&host&&!locked?{label:'换搭档',run:()=>roomAction('partner',false,next.user_id)}:null);
  }
  function watch(failures=0) {
    clearTimeout(pollTimer);
    const g=generation;
    pollTimer=setTimeout(async()=>{
      if(!party||g!==generation||busy) return;
      try {
        const {room:r}=await net.api('rooms/status',{room_id:party.room_id});
        if(g!==generation) return;
        party=r;
        if(r.status==='in_battle') return roomAction('reconnect');
        if(r.status==='finished') return partyError();
        const old=focus;
        waitRoom();focus=old;draw();watch();
      } catch {
        if(g===generation) {if(failures<2) watch(failures+1);else partyError();}
      }
    },800);
  }
  async function roomAction(route,ready,partner_id) {
    if(busy||!party) return;
    const g=++generation,id=party.room_id;
    busy=true;waitRoom();
    try {
      const result=await net.api('rooms/'+route,{room_id:id,ready,team_revision:party.team_revision,partner_id});
      if(g!==generation) return;
      if(route==='ready'||route==='partner') {party=result.room;notice='';}
      else {
        if(result.room_id!==id) throw Error();
        net.connect(id,result);
        challenge=party.practice;partyMatch=party;party=null;online=true;user=net.user;page='battle';frame=null;guide=null;
        message='正在连接灵葫堂…';keyMove=padMove=0;pointer=null;close();return;
      }
    } catch {
      if(g!==generation) return;
      if(route==='reconnect') return partyError();
      notice='操作未确认，正在检查房间';
    }
    busy=false;waitRoom();watch();
  }
  let guide=null, replay=false, partyMatch=false;
  const guideKey=()=> 'lh-guide-v1-'+(net.user||'offline');
  function saved(k=guideKey()) {try{return storage?.getItem(k)==='1';}catch{return false;}}
  function saveGuide() {try{storage?.setItem(guideKey(),'1');}catch{}}
  function syncGuide() {
    if(net.tutorialDone) saveGuide();
    else if(saved()||saved('lh-guide-v1-offline')) completeGuide();
  }
  function completeGuide() {
    guide=false;saveGuide();
    if(net.loggedIn && !net.tutorialDone) net.api('tutorial/complete',{}).catch(()=>{});
  }
  function guideStep(s) {
    const me=s.players.find(p=>p.user_id===user);
    if(!me||guide===false) return;
    if(!guide) {
      if(!replay&&(saved()||net.tutorialDone)) {guide=false;return;}
      guide={start:Date.now(),x:me.x,y:me.y};
      replay=false;
    }
    const sec=(Date.now()-guide.start)/1000;
    if(sec>=45) {completeGuide();return;}
    guide.moved=guide.moved||Math.hypot(me.x-guide.x,me.y-guide.y)>.45;
    guide.placed=guide.placed||s.bubbles?.some(b=>b.owner_id===user);
    let hint,target;
    if(me.state==='trapped') {
      hint=me.needles?'被困了！点金针自救':'等待队友靠近救援';target='UseNeedle';
    } else if(sec<9&&!guide.moved&&!guide.placed) {
      hint='1/4  方向键移动，走出起点';target='move';
    } else if(sec<21) {
      hint=guide.placed?'2/4  放泡成功！绕到墙角，避开十字爆炸':'2/4  靠近木箱放泡，马上拐弯躲开';
      target=guide.placed?'move':'PlaceBubble';
    } else if(sec<33) {
      hint='3/4  面朝糖泡踢开它，被困时点金针自救';target='KickBubble';
    } else {
      hint=s.mode==='coop_expedition'?'4/4  靠近被困队友救援，一起围攻首领':'4/4  沿直线接上第二颗泡，触发连锁';
      target='PlaceBubble';
    }
    guide.hint=hint;guide.target=target;
  }
  function full() {
    dialog('完整大厅','独立大厅 · 对战资源按需加载','完整大厅提供装扮、手记、赛季与残局工坊。\n初次加载大厅后，对战等内容单独下载。\n可留在主城直接演武。',
      openFull,'进入完整大厅');
  }
  function help() {
    const practice=()=>fight('main','classic_pvp',false,true);
    if(mini) return dialog('对战指南','随时返回 · 无体力限制','左侧方向键移动，右侧点击放泡。\n绕到石墙后，避开十字爆炸。\n可踢泡、推箱，被困时点金针自救。',practice,'重温引导');
    dialog('演武指南','随时返回 · 无体力限制',
      '方向键或摇杆移动，空格放泡。\n放泡后绕到石墙后，避开十字爆炸。\nJ 踢泡，K 推箱，L 金针自救，E 触发机关。\n选下方城镇可立即演武，登录后可联机。',practice,'重温引导');
  }
  function lobby() {
    leaveRoom();guide=null;replay=false;partyMatch=false;challenge=null;
    generation++;net.stop();page='home';online=false;busy=false;frame=null;message='';user='local_player';
    pending=256;keyMove=padMove=0;pointer=null;focus=-1;gate.cancel();
  }
  function fight(id,mode='classic_pvp',remote=false,practice=false) {
    if(busy) return;
    if(mini) remote=true;
    if(remote && !local && !mini) {full();return;}
    gate.travel(id,async()=>{
      const token=++generation; city=id;guide=null;replay=practice;partyMatch=false;
      if(mode==='classic_pvp') selected=id;
      online=remote;frame=null;message='';focus=-1;page='battle';keyMove=padMove=0;pointer=null;
      if(remote) {
        busy=true;status('正在连接灵葫堂…');
        try {await net.play(mode,id,heroes[hero].replace(/-/g,'_'));if(generation===token) syncGuide();}
        catch(e) { if(token===generation) {lobby();status(mini?'连接失败，请重试登录或检查服务':'建房失败，请检查登录和服务连接');} }
      } else {
        pending=512 | (id==='desert'?65536:id==='pig'?131072:0) | (hero<<11) | (skin<<13) | (mode==='coop_expedition'?1024:mode==='box_push'?32768:0);
        draw();
      }
    });
  }
  async function signIn() {
    if(busy) return;busy=true;status('正在登录…');
    try { await net.login();syncGuide();status('已登录灵葫堂 · 选择竞技或合作探险'); }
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
    btn('quick','好友开黑',partyMenu,cream,34);
    btn('coop','合作探险',()=>fight('exploration','coop_expedition',net.loggedIn),cream,34);
    btn('login',net.loggedIn?'快速竞技':'登录灵葫堂',net.loggedIn?()=>fight(selected,'classic_pvp',true):signIn,ink,31);
    ['main','desert','pig'].forEach((id,i)=>btn(['shop','ad','pass'][i],title(id),()=>fight(id),
      selected===id?'#9e3218':ink,34));
    btn('season','战术工坊',workshop);
    btn('cup','操作说明',help);btn('workshop',mini?'联机说明':'完整大厅',mini?()=>dialog('联机说明','随时开局 · 零数值付费','选择城镇即可发起对战。首次游戏需登录。\n角色和糖泡可在大厅预览，联机使用账号装扮。\n网络中断会尝试重新连接。',close,'知道了'):full);
    text(message||labels[hero]+' · '+title(selected)+(mini?'  ｜  选择城镇，登录对战':'  ｜  选择城镇，直接演武'),r.statusText,27);
  }
  function act(bit) {
    if(!frame || dialogState) return;
    if(online) net.send(commands[bit]);
    else pending|=bit;
  }
  const teamName=p=>p.team_id===1?'青队':'朱队';
  const squadRect=[1492,256,290,96];
  function squad(s) {
    if(!online||s?.mode!=='classic_pvp'||s.players.length!==4) return;
    const me=s.players.find(p=>p.user_id===user);
    const mate=me&&s.players.find(p=>p.user_id!==user&&p.team_id===me.team_id);
    if(!mate) return;
    const state={me,mate};
    const key=k=>mini?'':' '+k;
    const seconds=t=>(t/20).toFixed(1)+'s';
    if(me.state!=='alive') state.label=me.state==='trapped'?'等待救援':'观战中';
    else if(mate.state==='dead') state.label='队友出局';
    else if(!mate.connected) state.label='队友掉线';
    else if(mate.state==='trapped') {
      if(me.needles) state.cmd='rescue';
      state.label=(me.needles?'飞针救援'+key('R'):'靠近救援')+' '+mate.trapped_sec.toFixed(1)+'s';
      state.hint=me.needles?'用一根金针救队友，或靠近免费救援':'走到队友身边即可救援';
    } else if(me.combo_used) {
      state.label=me.shield_ticks?'合体护盾 '+seconds(me.shield_ticks):'已合体';
      if(me.shield_ticks && mate.shield_ticks) state.hint='双葫开阵！双人破箱，护盾抵御水波';
    }
    else if(me.combo_ticks) {state.label='等待接招 '+seconds(me.combo_ticks);state.hint='队友在三秒内接招即可开阵';}
    else if(me.combo_ready) {
      state.cmd='combo';
      state.label=(mate.combo_ticks?'接招 '+seconds(mate.combo_ticks):'发起合体')+key('T');
      if(mate.combo_ticks) state.hint='队友邀请合体！接招破箱，获得护盾';
    } else state.label='合体 '+Math.max(0,8-Math.floor(s.tick/20))+'s';
    return state;
  }
  function squadAction(cmd) {
    if(cmd && cmd===squad(frame)?.cmd && !dialogState && page==='battle') net.send(cmd);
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
    const snap=frame,duo=squad(snap);
    if(snap) {
      const wall=city==='desert'?'desert':'wall';
      if(snap.mode==='workshop_puzzle'||snap.walls?.length) {
        for(const {x,y} of snap.walls||[]) if(x>0 && y>0 && x<14 && y<12) unit(wall,x+.5,y+.5);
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
      if(duo && !clear) {
        for(const ev of snap.events||[]) {
          const age=snap.tick-ev.tick;
          if(age<0 || age>=12 || (ev.kind!=='combo_cast' && ev.kind!=='rescued')) continue;
          const a=snap.players.find(p=>p.user_id===ev.actor_id),b=snap.players.find(p=>p.user_id===ev.detail);
          if(!a||!b) continue;
          const t=age/12, gold=ev.kind==='combo_cast';
          ctx.strokeStyle=gold?'#ffd355':'#87ffed';ctx.globalAlpha=1-t;ctx.lineWidth=gold?7:3;
          ctx.beginPath();ctx.moveTo(left+a.x*tile,top+a.y*tile);
          ctx.lineTo(left+b.x*tile,top+b.y*tile);ctx.stroke();ctx.globalAlpha=1;
          if(gold) {
            unit('burst',a.x,a.y,1.2+t,false);
            unit('burst',b.x,b.y,1.2+t,false);
          } else unit('needle',a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t,.7,false);
        }
      }
      for(const p of [...snap.players].sort((a,b)=>a.y-b.y)) {
        if(p.state==='dead' || p.state==='eliminated') continue;
        const slug=p.hero_id.replace(/_/g,'-'), name=slug+(p.facing||'s').toLowerCase();
        const me=p.user_id===user;
        if(duo) {
          const cx=left+p.x*tile,cy=top+p.y*tile;
          const color=p.team_id===1?'#70ffdf':'#ff937b';
          ctx.lineWidth=5;ctx.strokeStyle=color;
          if(ctx.ellipse) {ctx.beginPath();ctx.ellipse(cx,cy+23,31,11,0,0,Math.PI*2);ctx.stroke();}
          ctx.fillStyle='#30241f';ctx.fillRect(cx-25,cy+30,50,26);
          text(teamName(p),[cx-25,cy+30,50,26],20,color);
          if(p.shield_ticks>0) {
            const r=42+(clear?0:3*Math.sin(snap.tick*.53));
            ctx.beginPath();ctx.arc(cx,cy,r,0,Math.PI*2);
            ctx.fillStyle='rgba(255,235,130,.3)';ctx.fill();ctx.strokeStyle='#ffed89';ctx.stroke();
          }
        }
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
    if(page==='editor') return editorHud(tile,left,top,unit,bar,dpad,buttons,child,group);
    const me=snap?.players.find(p=>p.user_id===user);
    let info=title(city)+'  ·  '+(online?'联机':'演武');
    if(duo) info+='  2v2 · '+teamName(me);
    if(snap) info+='  ｜  '+Math.ceil(snap.remaining_sec)+' 秒   泡泡 '+(me?.max_bubbles||1)+
      '   金针 '+(me?.needles||0)+(snap.boss?.active?'   首领 '+snap.boss.hp+'/'+snap.boss.max_hp:'');
    if(challenge?.puzzle_id && snap) info='残局  ·  剩余 '+snap.bubbles_remaining+' 泡  ·  '+(snap.crates?.length||0)+' 箱  ·  '+Math.ceil(snap.remaining_sec)+' 秒';
    else if(challenge) info=challenge.title+'  ·  '+info;
    text(info,child(bar,'hudTextInTopBar'),32,cream);
    button('btn_back',child(bar,'btnBackInTopBar'),'返回大厅',lobby,cream);
    for(const [dir,bit] of [['Up',1],['Down',2],['Left',3],['Right',4]])
      hit(child(dpad,'dpad'+dir+'InDpad'),()=>{},bit);
    for(const [name,key,label,bit] of [['PlaceBubble','place_bubble','放泡',8],['KickBubble','kick_bubble','踢泡',16],
      ['PushBox','push_box','推箱',32],['UseNeedle','use_needle','金针自救',64]])
      button('btn_'+key,child(buttons,'btn'+name+'InActions'),label,()=>act(bit),bit===32?ink:cream,bit===8?42:30);
    if(duo) button(duo.cmd?'btn_confirm':'btn_back',squadRect,duo.label,duo.cmd?()=>squadAction(duo.cmd):null,cream);
    const shout=challenge?.banter && !clear && snap?.events?.find(ev=>ev.kind==='ai_callout'&&snap.tick-ev.tick<45);
    const hint=message || (me?.state!=='trapped'&&shout?.detail) || duo?.hint || guide?.hint || (me?.state==='trapped'?(mini?'被困！点金针自救':'被困！按 L 或点金针自救'):'');
    if(guide) {
      button('btn_back',[1500,124,238,82],'跳过引导',()=>{completeGuide();draw();},cream);
      const [x,y,w]=duo?.hint?squadRect:guide.target==='move'?child(dpad,'dpadUpInDpad'):child(buttons,'btn'+guide.target+'InActions');
      const cx=x+w/2,cy=y-(clear?10:14+6*Math.sin(snap.tick*.25));
      ctx.fillStyle='#ffdd56';ctx.strokeStyle='#6c430d';ctx.lineWidth=3;
      ctx.beginPath();ctx.moveTo(cx,cy);ctx.lineTo(cx-19,cy-24);ctx.lineTo(cx+19,cy-24);ctx.closePath();ctx.fill();ctx.stroke();
    }
    if(hint) {
      const banner=group('calloutBanner');
      pic('callout_banner',banner);text(hint,child(banner,'calloutTextInBanner'),26);
    }
  }
  function seriesScore(room,winner) {
    const jade=(room.jade_wins||0)+(winner===1?1:0), red=(room.red_wins||0)+(winner===2?1:0);
    const draws=(room.draws||0)+(winner===0?1:0);
    return '青队 '+jade+' 比 '+red+' 朱队'+(draws?'  ·  平 '+draws:'');
  }
  function update(s) {
    if(page!=='battle' || dialogState) return;
    if(online) for(const ev of s.events||[]) {
      if(s.tick-ev.tick>4 || (ev.kind!=='combo_cast' && ev.kind!=='rescued')) continue;
      if(!frame?.events?.some(prev=>prev.tick===ev.tick&&prev.kind===ev.kind&&prev.actor_id===ev.actor_id))
        play(ev.kind==='combo_cast'?'bubble-burst':'bubble-place');
    }
    frame=s;guideStep(s);draw();
    if(s.phase==='finished'||s.type==='match_over') {
      const duo=squad(s);
      const stats=duo?teamName(duo.me)+' · 救援 '+(duo.me.rescues+duo.mate.rescues)+' 次'+(duo.me.combo_used?' · 双葫开阵':'')+'\n':'';
      const won=s.players.find(p=>p.user_id===user)?.team_id===s.winner_team;
      const result=!s.winner_team?'平局':won?'胜利':'再接再厉';
      if(challenge?.trial) {
        const p=challenge;
        lobby();
        if(won) mine(p);
        else dialog('试玩未通过','草稿已保留，尚未发布','剩余 '+(s.crates?.length||0)+' 个木箱。修改布局或增加限泡数后再试。',
          ()=>openBoard(p),'返回编辑',()=>{openBoard(p);submitBoard(true);},'再试一次',lobby);
        return;
      }
      if(challenge) {
        const t=challenge;
        dialog(t.puzzle_id?(won?'破阵成功':'破阵未成'):result,t.title+'  ·  挑战码 '+t.code,
          stats+(t.puzzle_id?'还剩 '+s.bubbles_remaining+' 泡，未破木箱 '+(s.crates?.length||0)+' 个。\n':'')+
          '分享六位挑战码，好友可挑战同一张图。\n本局不计收益。',
          ()=>{lobby();detail(t);},'再战与分享',lobby);
        return;
      }
      if(partyMatch?.round>0 && partyMatch.room_id===s.room_id) {
        const id=s.room_id;
        dialog(result,title(city)+'  ·  第 '+partyMatch.round+' 局  ·  '+seriesScore(partyMatch,s.winner_team),
          stats+'三分钟内可原班再战，保留分队和比分。\n全员确认后开战，技能和金针重置。',
          ()=>rematch(id),'原班再战',()=>decline(id));
        return;
      }
      dialog(result,title(city)+' · 本局结束',
        partyMatch?stats+'对局已结束。\n可重新建房，邀请好友再战。':'对局已结束。\n可以原地再来一局，或返回大厅切换城镇。',
        partyMatch?()=>{lobby();partyMenu();}:()=>fight(city,s.mode,online),partyMatch?'好友开黑':'再来一局',lobby);
    }
  }
  function draw() {
    targets.length=0;
    if(page==='home') home();
    else if(page==='battle'||page==='editor') battle();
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
  function back(){ if(dialogState) dialogState.dismiss();else if(page==='editor') exitEditor();else if(page==='battle') lobby(); }
  events.addEventListener('keydown',e=>{
    if(e.ctrlKey||e.metaKey||e.altKey) return;
    const k=e.code;
    if(codeInput!==null) {
      if(/^(Digit|Numpad)[0-9]$/.test(k)) {e.preventDefault();if(!e.repeat) digit(k.slice(-1));return;}
      if(k==='Backspace') {e.preventDefault();entry(codeInput.slice(0,-1));return;}
      if(k==='Enter'&&focus<0) {e.preventDefault();if(codeOK(codeInput)) lookup(codeInput);return;}
    }
    if(page==='editor'&&!dialogState&&k!=='Escape') {
      const bit=moves[k]||actions[k]||(k==='Enter'?128:0);
      if(bit) {e.preventDefault();if(bit<5||!e.repeat) editInput(bit);}
      return;
    }
    if(page==='battle'&&!dialogState&&(k==='KeyR'||k==='KeyT')) {
      if(!e.repeat) squadAction(k==='KeyR'?'rescue':'combo');
      return;
    }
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
    if(page==='editor'&&!dialogState) {
      if(down&512) finishEdit();
      else for(const [btn,bit] of [[4096,1],[8192,2],[16384,3],[32768,4],[1,8],[2,64],[4,16],[8,32]])
        if(down&btn) editInput(bit);
      return;
    }
    if(down&512) back();
    if(page==='battle'&&!dialogState) {
      const [x,y]=device.axes;
      padMove=mask&4096?1:mask&8192?2:mask&16384?3:mask&32768?4:
        Math.max(Math.abs(x),Math.abs(y))<.45?0:Math.abs(x)>Math.abs(y)?(x<0?3:4):(y<0?1:2);
      if(down&16) squadAction(squad(frame)?.cmd);
      if(down&1) act(8);if(down&2) act(64);if(down&4) act(16);if(down&8) act(32);
    } else {
      padMove=0;
      if(down&0xf000) select(down&0x5000?-1:1);
      if(down&1) press(targets[focus<0?0:focus]);if(down&2) back();
    }
  }
  events.linghuTown={invite,
    input() {
      pad();
      const bits=pending;pending=0;
      const dir=pointer?.dir||keyMove||padMove;
      if(online) {net.move(directions[dir]);return 0;}
      return bits|dir;
    },
    render(s,sound) { if(!online && page==='battle') {play(sound);update(s);} }
  };
  return ()=>{lobby();c.focus();invite(inviteCode);};
}
