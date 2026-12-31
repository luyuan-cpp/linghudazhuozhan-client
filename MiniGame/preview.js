// Desktop SDK simulators only. Never packaged in a release project.
exports.exchange=async function(sdk,config,call,request) {
  if(config.origin!=='http://127.0.0.1:19480'||config.appid) throw Error('invalid preview');
  const platform=config.platform;
  const data=await request('auth/login',{platform,user_id:'dev_'+platform,nickname:'本机联调'});
  if(data.verified_channel!==false || !data.token || !data.expires_at || data.profile.user_id!=='dev_'+platform)
    throw Error('sandbox unavailable');
  return data;
};
exports.ws=()=> 'ws://127.0.0.1:19500';
