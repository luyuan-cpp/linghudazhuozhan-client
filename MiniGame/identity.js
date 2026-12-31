// Release only. Do not include any local guest path in this module.
exports.exchange=async function(sdk, config, call, request) {
    const {appid,origin,platform}=config;
    if (!appid || !/^https:\/\/[a-z0-9.-]+(?::\d+)?$/.test(origin)) throw Error('missing channel configuration');
    const actual = sdk.getAccountInfoSync?.()?.miniProgram?.appId;
    if (actual && actual!==appid) throw Error('unexpected application');
    const isTT = platform==='minigame_douyin';
    const ticket=await call(sdk,'login',isTT ? {force:true, forceLogin:true} : {timeout:10000},15000);
    if (!ticket || ticket.isLogin===false || typeof ticket.code!=='string' || !ticket.code.trim())
      throw Error('login declined');
    const data=await request('auth/login',{platform,channel_app_id:appid,channel_ticket:ticket.code,nickname:'灵葫道友'});
    if (!data.verified_channel || !data.token || data.profile?.platform!==platform ||
        !/^ch_[A-Za-z0-9_-]+$/.test(data.profile?.user_id || '') || !(data.expires_at>Date.now()/1000))
      throw Error('unverified channel');
    return data;
};
exports.ws=config=>'wss://'+config.origin.slice(8);
