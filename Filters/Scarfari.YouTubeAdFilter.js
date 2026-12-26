// Scarfari's first-party YouTube filter. No networking, storage, or telemetry.
(() => {
    'use strict';
    if (location.protocol !== 'https:' || !['www.youtube.com', 'youtube.com', 'm.youtube.com'].includes(location.hostname)) return;

    // Player data can arrive as parsed JSON, text (including XSSI-prefixed
    // replies), batched watch responses, or a serialized nested response.
    // Only recognized player records are edited; ordinary JSON, account
    // payloads, stream URLs, captions, live waiting rooms and playback
    // settings are left intact.
    const parse = JSON.parse;
    const stringify = JSON.stringify;
    const adKeys = ['adPlacements', 'playerAds', 'adSlots'];
    const hasAdKeys = /(?:adPlacements|playerAds|adSlots)/;
    function playerRecord(data) {
        return data && typeof data === 'object' && !Array.isArray(data) &&
            data.playabilityStatus && (data.videoDetails || data.streamingData ||
                data.playerConfig || data.responseContext);
    }
    function cleanPlayer(data) {
        if (!playerRecord(data) || data.videoDetails?.isLiveContent === true ||
            data.playabilityStatus?.liveStreamability || data.microformat?.playerMicroformatRenderer?.liveBroadcastDetails) return false;
        let changed = false;
        for (const key of adKeys) {
            if (!Object.prototype.hasOwnProperty.call(data, key)) continue;
            try { if (Reflect.deleteProperty(data, key)) changed = true; } catch {}
        }
        return changed;
    }
    function playerUrl(value) {
        try {
            if (typeof value !== "string" || !value) return false;
            const url = new URL(value, location.href);
            if (url.protocol !== 'https:') return false;
            if (url.origin === location.origin)
                return ['/youtubei/v1/player', '/youtubei/v1/next', '/watch', '/get_watch', '/playlist', '/player'].includes(url.pathname)
                    && !url.searchParams.has('get_drm_license');
            return url.hostname === 'youtubei.googleapis.com' &&
                ['/youtubei/v1/player', '/youtubei/v1/next'].includes(url.pathname);
        } catch { return false; }
    }
    function cleanPayload(data, depth = 0) {
        if (!data || typeof data !== 'object' || depth > 4) return false;
        let changed = false;
        if (Array.isArray(data)) {
            // Legacy watch API batches: each response is examined separately.
            for (const item of data.slice(0, 64)) changed = cleanPayload(item, depth + 1) || changed;
            return changed;
        }
        changed = cleanPlayer(data);
        for (const key of ['playerResponse', 'player_response', 'response']) {
            if (!Object.prototype.hasOwnProperty.call(data, key)) continue;
            const value = data[key];
            if (typeof value === 'string' && key !== 'response') {
                const cleaned = cleanText(value, depth + 1);
                if (cleaned !== value) { try { data[key] = cleaned; changed = data[key] === cleaned || changed; } catch {} }
            } else if (value && typeof value === 'object') changed = cleanPayload(value, depth + 1) || changed;
        }
        if (data.args && typeof data.args === 'object')
            changed = cleanPayload(data.args, depth + 1) || changed;
        return changed;
    }
    function cleanText(text, depth = 0) {
        if (typeof text !== 'string' || text.length > 4_000_000 || depth > 4 || !hasAdKeys.test(text)) return text;
        const prefix = text.startsWith(")]}'\n") ? ")]}'\n" : '';
        try {
            const value = Reflect.apply(parse, JSON, [text.slice(prefix.length)]);
            return cleanPayload(value, depth) ? prefix + Reflect.apply(stringify, JSON, [value]) : text;
        } catch { return text; }
    }
    // Some player code parses initial/serialized replies itself rather than
    // invoking Response.json. Keep native exceptions and reviver semantics.
    try {
        const descriptor = Object.getOwnPropertyDescriptor(JSON, 'parse');
        if (descriptor?.configurable && typeof parse === 'function') {
            Object.defineProperty(JSON, 'parse', {
                ...descriptor, value: function () {
                    const value = Reflect.apply(parse, this, arguments);
                    try {
                        if (typeof arguments[0] === 'string' && hasAdKeys.test(arguments[0]))
                            cleanPayload(value);
                    } catch {}
                    return value;
                }
            });
        }
    } catch {}
    // Cover native fetch consumers of either json() or text(), without
    // replacing fetch, Response objects, streams or network metadata.
    try {
        for (const name of ['json', 'text']) {
            const descriptor = Object.getOwnPropertyDescriptor(Response.prototype, name);
            const original = descriptor?.value;
            if (typeof original !== 'function' || !descriptor.configurable) continue;
            Object.defineProperty(Response.prototype, name, {
                ...descriptor, value: function () {
                    const pending = Reflect.apply(original, this, arguments);
                    let matched = false;
                    try { matched = playerUrl(this.url); } catch {}
                    if (!matched) return pending;
                    return pending.then(value => {
                        try {
                            if (name === 'text') return cleanText(value);
                            cleanPayload(value);
                        } catch {}
                        return value;
                    });
                }
            });
        }
    } catch {}
    try {
        const proto = XMLHttpRequest.prototype;
        const cached = new WeakMap();
        for (const name of ['response', 'responseText']) {
            const descriptor = Object.getOwnPropertyDescriptor(proto, name);
            if (!descriptor?.configurable || !descriptor.get) continue;
            Object.defineProperty(proto, name, {
                ...descriptor, get() {
                    const original = Reflect.apply(descriptor.get, this, []);
                    if (this.readyState !== 4 || !playerUrl(this.responseURL)) return original;
                    try {
                        if (this.responseType === 'json') { cleanPayload(original); return original; }
                        if (typeof original !== 'string' || !hasAdKeys.test(original)) return original;
                        const saved = cached.get(this);
                        if (saved?.from === original) return saved.to;
                        const to = cleanText(original);
                        cached.set(this, {from:original,to});
                        return to;
                    } catch { return original; }
                }
            });
        }
    } catch {}
    // Early bootstrapped response; preserve data-property semantics through
    // a narrow accessor rather than patching YouTube's player or Promise API.
    try {
        const name = 'ytInitialPlayerResponse';
        const descriptor = Object.getOwnPropertyDescriptor(window, name);
        if (!descriptor || (descriptor.configurable && descriptor.writable && 'value' in descriptor)) {
            let value = descriptor?.value;
            cleanPayload(value);
            Object.defineProperty(window, name, {
                configurable: true, enumerable: descriptor?.enumerable ?? true,
                get: () => value,
                set: data => { try { cleanPayload(data); } catch {} value = data; }
            });
        }
    } catch {}

    const selectors = [
        'ytd-ad-slot-renderer', 'ytm-ad-slot-renderer', 'ytd-in-feed-ad-layout-renderer',
        'ytd-promoted-sparkles-web-renderer', 'ytd-promoted-sparkles-text-search-renderer',
        'ytd-display-ad-renderer', 'ytd-action-companion-ad-renderer',
        'ytd-rich-item-renderer:has(ytd-ad-slot-renderer)', '#player-ads', '.ytp-ad-overlay-container'
    ];
    function installStyles() {
        if (!document.head) return;
        const style = document.createElement('style');
        style.textContent = selectors.join(',\n') + '{display:none!important}';
        document.head.appendChild(style);
    }

    // Only use the player's visible Skip button; don't seek or alter volume/rate.
    let player, watcher, waiting = 0;
    let clicked = new WeakSet(), wasAd = false;
    function skipVisible() {
        const ad = !!player && (player.classList.contains('ad-showing') || player.classList.contains('ad-interrupting'));
        if (!ad) { if (wasAd) clicked = new WeakSet(); wasAd = false; return; }
        wasAd = true;
        const candidates = player.querySelectorAll('.ytp-ad-skip-button-modern, .ytp-ad-skip-button, .ytp-skip-ad-button, .ytp-ad-skip-button-container button');
        for (const button of candidates) {
            if (clicked.has(button) || button.disabled || button.getAttribute('aria-disabled') === 'true' ||
                !button.getClientRects().length || getComputedStyle(button).visibility === 'hidden' ||
                getComputedStyle(button).opacity === '0') continue;
            clicked.add(button);
            button.click();
            break;
        }
    }
    function attachPlayer() {
        const next = document.getElementById('movie_player');
        if (next !== player) {
            watcher?.disconnect();
            player = next; clicked = new WeakSet(); wasAd = false;
            if (player) {
                watcher = new MutationObserver(skipVisible);
                watcher.observe(player, {childList:true, subtree:true, attributes:true,
                    attributeFilter:['class','disabled','aria-disabled','style','hidden']});
            }
        }
        if (player) skipVisible();
        else if (waiting++ < 20) setTimeout(attachPlayer, 250);
    }
    function start() { installStyles(); attachPlayer(); }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start, {once:true});
    else start();
    document.addEventListener('yt-navigate-finish', () => { waiting = 0; clicked = new WeakSet(); wasAd = false; attachPlayer(); });
})();
