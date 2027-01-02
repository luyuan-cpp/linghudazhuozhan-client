import {cityGate} from './cities.js';
import {network} from './online.js';

import {view} from './view.js';

export async function start() {
  const manifest = await (await fetch('town.json')).json();
  const {art:files, sounds} = manifest;
  const c=document.getElementById('game'), ctx=c.getContext('2d',{alpha:false});
  const art={}, audio={};
  // Keep the first frame within the connection budget of small serving hosts.
  // Only retry the failed image, never redownload the engine or the entire pack.
  const images=Object.entries(files);
  async function loadImages() {
    while(images.length) {
      const [key,url]=images.pop();
      for(let attempt=0;;attempt++) {
        const image=new Image();
        image.src=url;
        try {await image.decode();art[key]=image;break;}
        catch(e) {
          if(attempt>=2) throw e;
          await new Promise(done=>setTimeout(done,180*(attempt+1)));
        }
      }
    }
  }
  await Promise.all(Array.from({length:4},loadImages));
  await document.fonts.load('28px Town');
  for(const [id,url] of Object.entries(sounds)) audio[id]=new Audio(url);
  function playSound(key) {
    if(!audio[key]) return;
    const clip=audio[key];clip.currentTime=0;clip.volume=0.36;clip.play().catch(()=>{});
  }
  return view({manifest,c,ctx,art,playSound,network,cityGate,events:window,navigator,
    storage:localStorage,inviteCode:new URLSearchParams(location.search).get('room'),
    share:code=>navigator.clipboard.writeText(location.origin+location.pathname+'?room='+code),
    local:['localhost','127.0.0.1','[::1]'].includes(location.hostname),openFull:()=>location.assign('/full/')});
}
