// Desktop SDK simulators only. Never packaged in a release project.
exports.exchange=async function(sdk,config,call,request) {
  if(config.origin!=='http://127.0.0.1:19480'||config.appid) throw Error('invalid preview');
  const platform=config.platform;
  // A label per simulator installation, never used as a channel credential.
  const key='lh-preview-id-'+platform;
  let suffix=sdk.getStorageSync(key);
  if(typeof suffix!=='string'||!/^[a-z0-9]{10,24}$/.test(suffix)) {
    suffix=Date.now().toString(36)+Math.random().toString(36).slice(2,10).padEnd(8,'0');
    sdk.setStorageSync(key,suffix);
  }
  const user_id='dev_'+(platform==='minigame_wechat'?'wx_':'tt_')+suffix;
  const data=await request('auth/login',{platform,user_id,nickname:'本机联调 '+suffix.slice(-4)});
  if(data.verified_channel!==false || !data.token || !data.expires_at || data.profile.user_id!==user_id)
    throw Error('sandbox unavailable');
  return data;
};
exports.ws=()=> 'ws://127.0.0.1:19500';
