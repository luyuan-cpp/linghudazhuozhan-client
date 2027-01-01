import {cityGate} from './cities.js';
import {network} from './online.js';

import {view} from './view.js';

export async function start() {
  const manifest = await (await fetch('town.json')).json();
  const {art:files, sounds} = manifest;
  const c=document.getElementById('game'), ctx=c.getContext('2d',{alpha:false});
  const art={}, audio={};
  await Promise.all(Object.entries(files).map(async ([key,url])=>{
    const image=new Image();image.src=url;await image.decode();art[key]=image;
  }));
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
