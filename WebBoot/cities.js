// These are the same logical keys consumed by LinghuBattleArenaView.
const members = {
  desert:{desert:'maps/desert/pieces/1004-cloud-stone-block.png'},
  pig:{pig:'maps/pig/pieces/9012-wooden-crate-v3.png'},
  exploration:{slime:'maps/exploration/creatures/30000-master-v1.png',
    boss:'maps/exploration/creatures/boss-extension/30006-master-v1.png'}
};

async function check(bytes, entry) {
  if (bytes.byteLength !== entry.bytes) throw Error('City length');
  const digest = await crypto.subtle.digest('SHA-256',bytes);
  if (Array.from(new Uint8Array(digest),b=>b.toString(16).padStart(2,'0')).join('') !== entry.sha256)
    throw Error('City hash');
}

// The build exports fixed ZIP32 entries, DEFLATE, no encryption or data descriptors.
// Read only approved keys after checking the entire archive. Never extract paths to disk.
async function decode(bytes, city) {
  const view = new DataView(bytes);
  const u16 = offset => view.getUint16(offset,true);
  const u32 = offset => view.getUint32(offset,true);
  const files = members[city.city_id], images = {};
  let p = 0;
  try {
    for(let i=0;i<city.file_count;i++) {
      if(u32(p)!==0x04034b50 || u16(p+6)!==0 || u16(p+8)!==8) throw Error('City format');
      const begin = p+30+u16(p+26)+u16(p+28), end = begin+u32(p+18), size = u32(p+22);
      const name = new TextDecoder().decode(bytes.slice(p+30,p+30+u16(p+26)));
      if(end>bytes.byteLength || size>8388608) throw Error('City member');
      const key=Object.keys(files).find(k=>files[k]===name);
      if(key) {
        const decoded = new Blob([bytes.slice(begin,end)]).stream().pipeThrough(new DecompressionStream('deflate-raw'));
        const png=await new Response(decoded).blob();
        if(png.size!==size || images[key]) throw Error('City PNG');
        images[key]=await createImageBitmap(png);
      }
      p=end;
    }
    if(Object.keys(files).length!==Object.keys(images).length) throw Error('Missing city tile');
    return images;
  } catch(e) { Object.values(images).forEach(image=>image.close()); throw e; }
}

export function cityGate(catalog, art, dialog, close, cityBase='/cdn/themes') {
  let active;
  const cache = Promise.resolve().then(()=>window.caches.open('linghu-town-v1')).catch(()=>null);
  function cancel() { active?.abort(); active=null; close(); }

  async function travel(id, enter, download=false) {
    cancel();
    if(id==='main' || (members[id] && Object.keys(members[id]).every(k=>art[k]))) return enter();
    const op = active = new AbortController();
    const city = catalog.find(c=>c.city_id===id);
    const size = city.bytes<1048576 ? (city.bytes/1024).toFixed(1)+' KiB' : (city.bytes/1048576).toFixed(2)+' MiB';
    const prompt = (body,action,label) => dialog(city.city_name,'城镇资源包 · '+size,body,
      action,label,cancel,action?'暂不进入':'取消下载');
    const url=cityBase+'/'+city.url, key='/cdn/themes/'+city.url+'?version='+encodeURIComponent(city.version);
    let images, timeout;
    try {
      if(!/^[0-9a-f]{64}$/.test(city.sha256) || city.url!==city.sha256+'/'+city.pack+'.zip' ||
         city.bytes<=0 || city.bytes>16777216) throw Error('City manifest');
      if(download) prompt('正在连接下载服务…',null,'准备中');
      const storage=await cache;
      let bytes;
      if(!download && storage) {
        try {
          const cached=await storage.match(key);
          if(cached) {
            const data=await cached.arrayBuffer();
            await check(data,city);
            bytes=data;
          }
        } catch { await storage.delete(key).catch(()=>{}); }
      }
      if(active!==op) return;
      if(!download && !bytes) {
        prompt('首次进入需下载 '+size+' 场景资源。\n校验完成后自动进入，可随时取消。',
          ()=>travel(id,enter,true),'立即下载并进入');
        return;
      }
      if(download) {
        const start=performance.now();
        timeout=setTimeout(()=>op.abort(),45000);
        const response=await fetch(url,{signal:op.signal,redirect:'error',cache:'no-store'});
        if(response.status!==200) throw Error('HTTP '+response.status);
        const reader=response.body.getReader(), buffer=new Uint8Array(city.bytes);
        let received=0;
        for(;;) {
          const {done,value}=await reader.read();
          if(done) break;
          if(active!==op) return;
          if(received+value.length>buffer.length) { await reader.cancel(); throw Error('City too large'); }
          buffer.set(value,received); received+=value.length;
          const rate=Math.round(received*1000/1024/Math.max(1,performance.now()-start));
          prompt('正在下载  '+Math.floor(100*received/city.bytes)+'%\n'+rate+' KiB/s',null,'准备中');
        }
        if(active!==op) return;
        clearTimeout(timeout);
        if(received!==city.bytes) throw Error('City incomplete');
        prompt('下载完成，正在校验资源…',null,'校验中');
        bytes=buffer.buffer;
        await check(bytes,city);
      }
      if(active!==op) return;
      images=await decode(bytes,city);
      if(active===op && download && storage)
        await storage.put(key,new Response(bytes)).catch(()=>console.warn('City cache unavailable'));
      if(active!==op) { Object.values(images).forEach(image=>image.close()); return; }
      Object.assign(art,images);
      console.info('CITY_READY',city.pack,download?'cdn':'cache',city.bytes);
    } catch(e) {
      if(active!==op) return;
      console.warn('City download failed',e.message);
      prompt('下载或校验失败。\n检查网络后可重试。',()=>travel(id,enter,true),'重新下载');
      return;
    } finally { clearTimeout(timeout); }
    active=null; close(); enter();
  }
  return {travel,cancel};
}
