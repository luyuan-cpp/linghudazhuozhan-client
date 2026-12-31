// Re-encode only the town's active visual keys. Never scan or copy entire art folders.
const fs = require('node:fs');
const path = require('node:path');
const [src, out, tools, catalog] = process.argv.slice(2);
const sharp = require(path.join(tools, 'node_modules/sharp'));
const cities = JSON.parse(fs.readFileSync(path.join(catalog, 'city_pack_catalog.json')));
const theme = JSON.parse(fs.readFileSync(path.join(catalog, 'theme_catalog.json')));
if (theme.default_theme !== 'dao_q' || theme.orientation !== 'landscape')
  throw Error('Missing approved town layout for requested build');
// Full Unity consumes the same build flag. Keep the cache key independent of CDN origin.
let cityBase;
if (process.env.LH_CITY_CDN_BASE?.trim()) {
  const url = new URL(process.env.LH_CITY_CDN_BASE.trim());
  const loopback = ['localhost', '127.0.0.1', '[::1]'].includes(url.hostname);
  if ((url.protocol !== 'https:' && !(loopback && url.protocol === 'http:')) ||
      url.username || url.password || url.search || url.hash)
    throw Error('City CDN requires an HTTPS path without credentials, query or fragment');
  cityBase = url.href.replace(/\/+$/, '');
}
const mini = process.argv.includes('--mini');
const layout = {}, art = {};
const jobs = [];
function add(id, rel, width, quality = 82) {
  if (art[id]) throw Error('Duplicate town asset: ' + id);
  if (rel.startsWith('maps/') && !rel.startsWith('maps/town/')) throw Error('Remote city in town');
  const photo = id==='court'||id==='home';
  art[id] = 'town/' + id + (mini ? (photo ? '.jpg' : '.png') : '.webp');
  jobs.push(async () => {
    const image=sharp(path.join(src, rel + '.png')).resize({width, withoutEnlargement:true});
    if (!mini) image.webp({quality, effort:5});
    else if (photo) image.jpeg({quality:86,mozjpeg:true});
    else image.png({compressionLevel:9});
    await image.toFile(path.join(out, art[id]));
  });
}
fs.mkdirSync(path.join(out,'town'),{recursive:true});
for (const [key, name, width] of [['home','lobby',1536],['modal','feature_modal',1200],['hud','battle_hud',0]]) {
  const dir = 'ui/commercial-1to1/' + name + '/';
  const info = JSON.parse(fs.readFileSync(path.join(src,dir,'layout.json')));
  layout[key] = info.rects;
  if (info.groups) layout.groups = info.groups;
  if (width) add(key, dir + 'shell_empty', width, 84);
  for (const f of fs.readdirSync(path.join(src,dir))) {
    if (f === 'shell_empty.png' || !f.endsWith('.png')) continue;
    const id = f.slice(0,-4);
    add(id,dir + id,id === 'top_bar' ? 1280 : id === 'callout_banner' ? 680 : 250);
  }
}
const heroes = ['guan-yu','lin-chong','sun-wukong','zhao-yun'];
for (const hero of heroes) {
  add(hero,'ui/spring-wardrobe-portraits-v1/' + hero + '/sunset',224);
  for (const dir of ['n','s','w','e'])
    add(hero + dir, 'characters/classics-independent-battle-v1/' + hero + '/' + dir,100);
}
add('arena','ui/spring-festival-v1/arena/master-v1',860,82);
add('court','ui/spring-festival-v1/courtyard/master-v1',960,74);
add('wall','ui/spring-festival-v4/court-props/ward-stone',86);
add('crate','ui/spring-festival-v4/court-props/gift-crate',86);
add('bubble','effects/bubbles/bomb-1/00',100);
for (const n of ['1189','1445']) add(n,'effects/bubbles/skins/' + n + '/00',160);
add('burst','effects/flames/flame10/00',98);
add('capacity','items/battlefield/masters/1-small-capacity',75);
add('power','items/battlefield/masters/2-small-power',75);
add('speed','items/battlefield/masters/3-speed-boot',75);
add('needle','runtime/battle-props-20261112/needle',75);
add('trapped','ui/spring-festival-battle-status-v1/trapped',76);
for (const n of [17021,5021,5034,19032])
  add(n,'native-final-d48dead2/' + (n===17021?'map-trigger-17021':'map-trigger-variants/'+n) + '/trigger-00',85);
const sounds = {};
for (const id of ['bubble-place','bubble-burst','ui-click']) {
  sounds[id] = 'town/' + id + '.wav';
  fs.copyFileSync(path.join(src,'audio/original-v1',id+'.wav'),path.join(out,sounds[id]));
}
(async () => {
  for (const run of jobs) await run();
  const selected = cities.cities.filter(c => c.theme === theme.default_theme);
  if (cities.schema !== 1 || selected.length !== 4 || selected.filter(c=>c.startup).length!==1 ||
      ['main','desert','pig','exploration'].some(id => !selected.some(c => c.city_id===id &&
        c.startup===(id==='main') && c.pack==='pack_'+c.theme+'_city_'+id &&
        /^[a-zA-Z0-9_-]{1,64}$/.test(c.version) && /^[0-9a-f]{64}$/.test(c.sha256) &&
        c.url===c.sha256+'/'+c.pack+'.zip' && c.bytes>0 && c.bytes<=16777216 && c.file_count>0)))
    throw Error('Missing city catalog');
  fs.writeFileSync(path.join(out,'town.json'),JSON.stringify({heroes,layout,art,sounds,cities:selected,cityBase}));
})().catch(e => { console.error(e); process.exitCode=1; });
