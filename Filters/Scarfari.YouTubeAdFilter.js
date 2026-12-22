// Scarfari's first-party YouTube filter. No networking, storage, or telemetry.
(() => {
    'use strict';
    if (location.protocol !== 'https:' || !['www.youtube.com', 'youtube.com', 'm.youtube.com'].includes(location.hostname)) return;

    function cleanPlayer(data) {
        if (!data || typeof data !== 'object' || !data.videoDetails || !data.playabilityStatus) return data;
        for (const key of ['adPlacements', 'playerAds', 'adSlots']) {
            if (Array.isArray(data[key]) && data[key].length) data[key] = [];
        }
        return data;
    }

    function playerUrl(value) {
        try {
            const url = new URL(value);
            return url.origin === location.origin &&
                ['/youtubei/v1/player', '/youtubei/v1/next'].includes(url.pathname);
        } catch { return false; }
    }
    function cleanPayload(data) {
        cleanPlayer(data);
        if (data && typeof data === 'object') cleanPlayer(data.playerResponse);
        return data;
    }

    // Intercept only same-origin player payloads, leaving fetch and JSON.parse intact.
    try {
        const descriptor = Object.getOwnPropertyDescriptor(Response.prototype, 'json');
        const original = descriptor.value;
        if (typeof original === 'function') {
            Object.defineProperty(Response.prototype, 'json', {
                ...descriptor, value: function json() {
                    const pending = Reflect.apply(original, this, arguments);
                    if (!playerUrl(this.url)) return pending;
                    return pending.then(data => { try { cleanPayload(data); } catch {} return data; });
                }
            });
        }
    } catch {}

    // Older player clients can use XHR. Check the final URL and touch only
    // complete responses, preserving incomplete reads and native exceptions.
    try {
        const proto = XMLHttpRequest.prototype;
        const parsed = new WeakMap();
        for (const name of ['response', 'responseText']) {
            const descriptor = Object.getOwnPropertyDescriptor(proto, name);
            if (!descriptor?.configurable || !descriptor.get) continue;
            Object.defineProperty(proto, name, {
                ...descriptor, get() {
                    const original = Reflect.apply(descriptor.get, this, []);
                    if (this.readyState !== 4 || !playerUrl(this.responseURL)) return original;
                    try {
                        if (this.responseType === 'json') return cleanPayload(original);
                        if (typeof original !== 'string' || original.length > 2_000_000 ||
                            !/"(?:adPlacements|playerAds|adSlots)"\s*:/.test(original)) return original;
                        const cached = parsed.get(this);
                        if (cached?.from === original) return cached.to;
                        const to = JSON.stringify(cleanPayload(JSON.parse(original)));
                        parsed.set(this, {from:original,to});
                        return to;
                    } catch { return original; }
                }
            });
        }
    } catch {}

    // The first watch page can also receive a bootstrapped player response.
    try {
        const name = 'ytInitialPlayerResponse';
        const descriptor = Object.getOwnPropertyDescriptor(window, name);
        if (!descriptor || (descriptor.configurable && descriptor.writable && 'value' in descriptor)) {
            let value = cleanPlayer(descriptor?.value);
            Object.defineProperty(window, name, {
                configurable: true, enumerable: descriptor?.enumerable ?? true,
                get: () => value,
                set: data => { try { cleanPlayer(data); } catch {} value = data; }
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
    const clicked = new WeakSet();
    function skipVisible() {
        if (!player || !(player.classList.contains('ad-showing') || player.classList.contains('ad-interrupting'))) return;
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
            player = next;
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
    document.addEventListener('yt-navigate-finish', () => { waiting = 0; attachPlayer(); });
})();
