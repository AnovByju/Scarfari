// Run from the checkout: node Tests/YouTubeAdFilter.test.cjs
'use strict';
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const script = fs.readFileSync('Filters/Scarfari.YouTubeAdFilter.js', 'utf8');
const data = () => ({videoDetails:{videoId:'video'},playabilityStatus:{status:'OK'},streamingData:{formats:[1]},adPlacements:[1],playerAds:[2],adSlots:[3]});
function page(origin, run = true) {
    const fakeResponse = class { constructor(url, body) { this.url=url; this.body=body; } json() { return Promise.resolve(this.body); } };
    class Xhr { constructor(url, body, type='') {this.responseURL=url;this.body=body;this.responseType=type;this.readyState=4;} get response(){return this.body;} get responseText(){return this.body;} }
    const style = [];
    const listeners = {};
    let showing = false, disabled = false, visible = true, clicks = 0, onMutation;
    const button = { get disabled(){return disabled;}, getAttribute:()=>null,
        getClientRects:()=>visible?[{}]:[], click:()=>++clicks };
    const player = {querySelectorAll:()=>[button],classList:{contains:()=>showing}};
    const ctx = vm.createContext({ URL, location:new URL(origin), Response:fakeResponse, XMLHttpRequest:Xhr,
        document: {readyState:'complete',head:{appendChild:el=>style.push(el.textContent)},
            createElement:()=>({}), getElementById:()=>player, addEventListener:(name,fn)=>listeners[name]=fn},
        MutationObserver:class { constructor(fn){onMutation=fn;} observe(){} disconnect(){} },
        getComputedStyle:()=>({visibility:'visible',opacity:'1'}),setTimeout(){}});
    ctx.window = ctx;
    const original = fakeResponse.prototype.json;
    if(run) vm.runInContext(script, ctx);
    return {ctx, fakeResponse, Xhr, style, original, get clicks(){return clicks;}, switchAd: (on,d,v)=>{
        showing=on;disabled=d;visible=v;onMutation?.();
    }};
}
(async () => {
    const p = page('https://www.youtube.com/watch?v=video');
    const clean = await new p.fakeResponse('https://www.youtube.com/youtubei/v1/player?prettyPrint=false',data()).json();
    for (const key of ['adPlacements','playerAds','adSlots']) assert.equal(clean[key].length,0);
    assert.equal(clean.streamingData.formats[0],1);
    assert.equal(clean.videoDetails.videoId,'video');
    for (const url of ['https://www.youtube.com/youtubei/v1/browse','https://other.example/youtubei/v1/player','https://www.youtube.com/youtubei/v1/player-other','']) {
        assert.equal((await new p.fakeResponse(url,data()).json()).adPlacements.length,1);
    }
    const malformed = {adPlacements:[1]};
    assert.equal((await new p.fakeResponse('https://www.youtube.com/youtubei/v1/player',malformed).json()).adPlacements.length,1);
    const payload = JSON.stringify({playerResponse:data()});
    const xhr = new p.Xhr('https://www.youtube.com/youtubei/v1/next',payload);
    assert.equal(JSON.parse(xhr.responseText).playerResponse.adSlots.length,0);
    assert.equal(JSON.parse(xhr.response).playerResponse.playerAds.length,0);
    xhr.readyState = 3;
    assert.equal(xhr.responseText,payload);
    const otherXhr = new p.Xhr('https://www.youtube.com/youtubei/v1/browse',payload);
    assert.equal(otherXhr.responseText,payload);
    const direct = new p.Xhr('https://www.youtube.com/youtubei/v1/player',data(),'json');
    assert.equal(direct.response.playerAds.length,0);
    p.ctx.ytInitialPlayerResponse = data();
    assert.equal(p.ctx.ytInitialPlayerResponse.playerAds.length,0);
    assert.match(p.style[0],/ytd-ad-slot-renderer/);
    p.switchAd(false,false,true); p.switchAd(true,true,true); p.switchAd(true,false,false);
    assert.equal(p.clicks,0);
    p.switchAd(true,false,true); p.switchAd(true,false,true);
    assert.equal(p.clicks,1);
    for (const [url,run] of [['https://accounts.google.com/',true],['http://www.youtube.com/',true],['https://www.youtube.com.evil.example/',true],['https://www.youtube.com/',false]]) {
        const other = page(url,run);
        assert.equal(other.fakeResponse.prototype.json,other.original);
        assert.equal(other.style.length,0);
    }
    console.log('PASS: player ads, initial response, sponsored slots, visible skip, exact scope, OFF control, and unchanged media metadata.');
})().catch(err => { console.error(err); process.exitCode=1; });
