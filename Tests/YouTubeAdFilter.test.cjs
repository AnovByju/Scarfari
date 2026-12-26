// Run from the checkout: node Tests/YouTubeAdFilter.test.cjs
'use strict';
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const script = fs.readFileSync('Filters/Scarfari.YouTubeAdFilter.js', 'utf8');
const data = () => ({videoDetails:{videoId:'video'},playabilityStatus:{status:'OK'},streamingData:{formats:[1]},adPlacements:[1],playerAds:[2],adSlots:[3]});
function page(origin, run = true) {
    const fakeResponse = class { constructor(url, body) { this.url=url; this.body=body; } json() { return Promise.resolve(this.body); } text() { return Promise.resolve(this.body); } };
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
    for (const key of ['adPlacements','playerAds','adSlots']) assert.equal(Object.hasOwn(clean,key),false);
    assert.equal(clean.streamingData.formats[0],1);
    assert.equal(clean.videoDetails.videoId,'video');
    for (const url of ['https://www.youtube.com/youtubei/v1/browse','https://other.example/youtubei/v1/player','https://www.youtube.com/youtubei/v1/player-other','']) {
        assert.equal((await new p.fakeResponse(url,data()).json()).adPlacements.length,1);
    }
    const malformed = {adPlacements:[1]};
    assert.equal((await new p.fakeResponse('https://www.youtube.com/youtubei/v1/player',malformed).json()).adPlacements.length,1);
    const payload = JSON.stringify({playerResponse:data()});
    const xhr = new p.Xhr('https://www.youtube.com/youtubei/v1/next',payload);
    assert.equal(Object.hasOwn(JSON.parse(xhr.responseText).playerResponse,"adSlots"),false);
    assert.equal(Object.hasOwn(JSON.parse(xhr.response).playerResponse,"playerAds"),false);
    xhr.readyState = 3;
    assert.equal(xhr.responseText,payload);
    const otherXhr = new p.Xhr('https://www.youtube.com/youtubei/v1/browse',payload);
    assert.equal(otherXhr.responseText,payload);
    const direct = new p.Xhr('https://www.youtube.com/youtubei/v1/player',data(),'json');
    assert.equal(Object.hasOwn(direct.response,"playerAds"),false);
    p.ctx.ytInitialPlayerResponse = data();
    assert.equal(Object.hasOwn(p.ctx.ytInitialPlayerResponse,"playerAds"),false);
    const playerEndpoint = 'https://www.youtube.com/youtubei/v1/player';
    const textPayload = JSON.stringify([{}, {playerResponse:data()}, {playerResponse:JSON.stringify(data())}]);
    const prefix = ")]}'\n";
    const result = await new p.fakeResponse(playerEndpoint,prefix+textPayload).text();
    assert.ok(result.startsWith(prefix));
    const parsedBatch = JSON.parse(result.slice(prefix.length));
    assert.equal(Object.hasOwn(parsedBatch[1].playerResponse,'adSlots'),false);
    assert.equal(Object.hasOwn(JSON.parse(parsedBatch[2].playerResponse),'playerAds'),false);
    assert.equal(JSON.parse(parsedBatch[2].playerResponse).streamingData.formats[0],1);
    const untouchedText = JSON.stringify({unrelated:{adSlots:[1]}});
    assert.equal(await new p.fakeResponse(playerEndpoint,untouchedText).text(),untouchedText);
    assert.equal(await new p.fakeResponse('https://www.youtube.com/youtubei/v1/browse',textPayload).text(),textPayload);
    assert.equal(await new p.fakeResponse(playerEndpoint,'not json adSlots').text(),'not json adSlots');
    const video = await new p.fakeResponse('https://youtubei.googleapis.com/youtubei/v1/player', data()).json();
    assert.equal(Object.hasOwn(video,'adPlacements'),false);
    const drm = await new p.fakeResponse('https://www.youtube.com/player?get_drm_license=true',data()).json();
    assert.equal(drm.adSlots.length,1);
    p.ctx.raw = textPayload;
    const ownParser = vm.runInContext('JSON.parse(raw)',p.ctx);
    assert.equal(Object.hasOwn(ownParser[1].playerResponse,'adSlots'),false);
    assert.equal(Object.hasOwn(JSON.parse(ownParser[2].playerResponse),'adSlots'),false);
    p.ctx.raw = JSON.stringify({adSlots:[1]});
    assert.equal(vm.runInContext('JSON.parse(raw).adSlots.length',p.ctx),1);
    p.ctx.raw = JSON.stringify({x:1});
    assert.equal(vm.runInContext('JSON.parse(raw,(k,v)=>k==="x"?v+1:v).x',p.ctx),2);
    assert.throws(()=>vm.runInContext('JSON.parse("{")',p.ctx),{name:'SyntaxError'});
    const live = data(); live.videoDetails.isLiveContent = true;
    const liveRaw = JSON.stringify(live);
    assert.equal(await new p.fakeResponse(playerEndpoint,liveRaw).text(),liveRaw);
    const jsonBatch = new p.Xhr('https://www.youtube.com/get_watch?v=foo',textPayload);
    assert.equal(Object.hasOwn(JSON.parse(jsonBatch.responseText)[1].playerResponse,'playerAds'),false);
    assert.match(p.style[0],/ytd-ad-slot-renderer/);
    p.switchAd(false,false,true); p.switchAd(true,true,true); p.switchAd(true,false,false);
    assert.equal(p.clicks,0);
    p.switchAd(true,false,true); p.switchAd(true,false,true);
    assert.equal(p.clicks,1);
    p.switchAd(false,false,true); p.switchAd(true,false,true); assert.equal(p.clicks,2);
    for (const [url,run] of [['https://accounts.google.com/',true],['http://www.youtube.com/',true],['https://www.youtube.com.evil.example/',true],['https://www.youtube.com/',false]]) {
        const other = page(url,run);
        assert.equal(other.fakeResponse.prototype.json,other.original);
        assert.equal(other.style.length,0);
    }
    console.log('PASS: parsed, text, batched, nested, XSSI, XHR and initial player responses, repeated skip, exact scope, OFF control, unchanged live, DRM and media metadata.');
})().catch(err => { console.error(err); process.exitCode=1; });
