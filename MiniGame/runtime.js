const {view}=require('./view.js');
const {channel}=require('./channel.js');

function load(sdk, path) {
  return new Promise((ok,fail)=>{
    const image=sdk.createImage();
    image.onload=()=>ok(image);
    image.onerror=()=>fail(Error('Image unavailable'));
    image.src=path;
  });
}

function packages(sdk, catalog, art, dialog, close) {
  let generation=0, task=null;
  function cancel() {
    generation++;
    if(task?.abort) task.abort();
    task=null;close();
  }
  function travel(id, enter) {
    cancel();
    const city=catalog.find(c=>c.city_id===id);
    const queue=catalog.filter(pack=>(pack.city_id==='battle'||(id!=='main'&&pack.city_id===id))&&
      !Object.keys(pack.files).every(k=>art[k])).sort((a,b)=>a.city_id==='battle'?-1:1);
    if(!queue.length)return enter();
    const token=generation;
    const total=queue.reduce((sum,p)=>sum+p.bytes,0);
    const size=total<1048576?(total/1024).toFixed(1)+' KiB':(total/1048576).toFixed(2)+' MiB';
    const show=(body,action,label)=>dialog(city.city_name,'游戏分包 · '+size,body,action,label,cancel,action?'暂不进入':'取消下载');
    function fail() {
      if(token!==generation)return;
      task=null;
      show('下载或加载失败，请检查网络后重试。',download,'重新下载');
    }
    function download() {
      if(token!==generation)return;
      const pack=queue[0];
      if(!pack){task=null;close();enter();return;}
      show('正在加载'+pack.city_name+'…',null,'准备中');
      const begin=Date.now();
      let completed=false;
      try {
        task=sdk.loadSubpackage({name:pack.city_id,fail:()=>{completed=true;fail();},success:async()=>{
          if(token!==generation)return;
          completed=true;
          try {
            const entries=await Promise.all(Object.entries(pack.files).map(async([key,path])=>[key,await load(sdk,path)]));
            if(token!==generation)return;
            for(const [key,img] of entries) art[key]=img;
            queue.shift();download();
          } catch (_) {fail();}
        }});
        task?.onProgressUpdate?.(p=>{
          if(completed||token!==generation)return;
          const speed=Math.round((p.totalBytesWritten||0)*1000/1024/Math.max(1,Date.now()-begin));
          show(pack.city_name+'  '+p.progress+'%  '+speed+' KiB/s',null,'准备中');
        });
      } catch (_) {fail();}
    }
    show('首次进入需加载 '+size+' 资源。\n完成后自动进入，可随时取消。',download,'下载并进入');
  }
  return {travel,cancel};
}

exports.start = async function start(sdk, config, manifest) {
  const canvas=sdk.createCanvas(), ctx=canvas.getContext('2d');
  const info=sdk.getWindowInfo?.() || sdk.getSystemInfoSync();
  const sw=info.windowWidth, sh=info.windowHeight, scale=Math.min(info.pixelRatio||1,2);
  canvas.width=Math.round(sw*scale);canvas.height=Math.round(sh*scale);
  const safe=info.safeArea||{left:0,top:0,right:sw,bottom:sh};
  let menu;
  try {menu=sdk.getMenuButtonBoundingClientRect?.();} catch (_) {}
  const top=Math.max(safe.top,menu?.bottom||0),bottom=Math.min(sh,safe.bottom);
  const ratio=Math.min((Math.min(sw,safe.right)-safe.left)/1920,(bottom-top)/1080);
  const box={width:1920*ratio,height:1080*ratio,left:(safe.left+Math.min(sw,safe.right)-1920*ratio)/2,top:(top+bottom-1080*ratio)/2};
  ctx.fillStyle='#122c2a';ctx.fillRect(0,0,canvas.width,canvas.height);
  ctx.translate(box.left*scale,box.top*scale);ctx.scale(ratio*scale,ratio*scale);
  const art={},audio={};
  await Promise.all(Object.entries(manifest.art).map(async ([key,path])=>{art[key]=await load(sdk,path);}));
  for(const [key,path] of Object.entries(manifest.sounds)){
    const clip=sdk.createInnerAudioContext();clip.src=path;clip.volume=.36;audio[key]=clip;
  }
  const c={style:{},getBoundingClientRect:()=>box,focus(){},setPointerCapture(){}};
  const events={addEventListener(name,fn){if(name==='blur')this.blur=fn;}};
  const ready=view({manifest,art,c,ctx,events,navigator:{},mini:true,
    storage:{getItem:k=>sdk.getStorageSync(k),setItem:(k,v)=>sdk.setStorageSync(k,v)},
    inviteCode:sdk.getLaunchOptionsSync?.()?.query?.room,
    share:(code,challenge=false)=>{
      if(sdk.shareAppMessage) return sdk.shareAppMessage({title:'灵葫大作战 · '+(challenge?'挑战码 ':'房间码 ')+code,query:'room='+code});
      return new Promise((success,fail)=>sdk.setClipboardData({data:code,success,fail}));
    },
    playSound:key=>{const a=audio[key];if(a){a.stop();a.play();}},
    network:(...args)=>channel(sdk,config,...args),cityGate:(...args)=>packages(sdk,...args)});
  for(const [type,action] of [['Start','down'],['Move','move'],['End','up'],['Cancel','cancel']])
    sdk['onTouch'+type](e=>{
      for(const t of e.changedTouches||e.touches||[])
        c['onpointer'+action]({pointerId:t.identifier,clientX:t.clientX??t.x,clientY:t.clientY??t.y,preventDefault(){}});
      events.linghuTown.input();
    });
  sdk.onHide(()=>{events.blur();events.linghuTown.input();});
  ready();
  sdk.onShow?.(option=>events.linghuTown.invite(option?.query?.room));
};
