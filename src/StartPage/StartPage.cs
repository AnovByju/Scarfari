using System.Net;

internal static class StartPage
{
    internal static readonly (string Url,string Label,string Mark,string Tone)[] Favorites = [
        ("https://www.apple.com/","Apple","","apple"),
        ("https://www.icloud.com/","iCloud","\u2601","cloud"),
        ("https://www.wikipedia.org/","Wikipedia","W","wiki"),
        ("https://www.google.com/","Google","G","google"),
        ("https://www.youtube.com/","YouTube","\u25B6","youtube"),
        ("https://duckduckgo.com/","DuckDuckGo","D","duckduckgo"),
        ("https://fitgirl-repacks.site/","FitGirl","FG","fitgirl"),
        ("https://www.reddit.com/","Reddit","R","reddit"),
        ("https://www.youtube.com/watch?v=dQw4w9WgXcQ&autoplay=1","Surprise","\u2605","surprise"),
    ];
    // The WebKit smoke and performance fixtures still exercise HTML loading.
    // User tabs use StartSurface with the same list of favorites.
    private static readonly Lazy<string> Cached = new(Build);
    internal static string Html => Cached.Value;

    private static string Build() => Template
        .Replace("PASTEL_IMAGE",StartWallpaper.DataUrl,StringComparison.Ordinal)
        .Replace("PINK_IMAGE",StartWallpaper.PinkDataUrl,StringComparison.Ordinal)
        .Replace("FAVORITE_TILES",string.Join('\n',Favorites.Select(f =>
            $"<a href=\"{WebUtility.HtmlEncode(f.Url)}\"><span class=\"tile {f.Tone}\" aria-hidden=\"true\">{(FavoriteLogo.Html(f.Tone) ?? (f.Tone == "apple" ? AppleMark : WebUtility.HtmlEncode(f.Mark)))}</span><span>{WebUtility.HtmlEncode(f.Label)}</span></a>")),StringComparison.Ordinal);

    private const string AppleMark = """
        <svg width="40" height="42" viewBox="0 0 44 46" aria-hidden="true"><path fill="currentColor" d="M24 14c4-6 12-5 16 0-7 6-6 14 0 17-2 6-5 13-11 13-4 0-5-3-8-3s-5 3-8 3C7 43 3 35 2 28 0 15 7 10 13 11c4 0 6 3 9 3h2Zm-2-3C22 5 27 1 33 1c0 5-4 10-11 10Z"/></svg>
        """;
    private const string Template = """
        <!doctype html><html lang="en" data-wallpaper="pastel">
        <meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
        <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data:; style-src 'unsafe-inline'; script-src 'nonce-scarfari-local-start-v1'; base-uri 'none'; form-action 'none'">
        <title>Start Page</title><style id="wallpaper-style">
        :root{color-scheme:light;--art:url("PASTEL_IMAGE");--base:#d7e6dd;--ink:#1e2630;--muted:#374653;--glass:rgba(252,252,255,.78);--border:rgba(62,64,76,.19);--chip:rgba(255,255,255,.48);--shadow:#14273c24}
        :root[data-wallpaper="pink"]{--art:url("PINK_IMAGE");--base:#f4deea;--ink:#2b2431;--muted:#51445e}
        :root[data-wallpaper="dark"]{color-scheme:dark;--art:none;--base:#292a2d;--ink:#f2f2f5;--muted:#b8bac3;--glass:rgba(34,35,39,.89);--border:rgba(255,255,255,.25);--chip:rgba(255,255,255,.12);--shadow:#0005}
        *{box-sizing:border-box}html,body{min-height:100%}body{margin:0;min-height:100vh;background:var(--base);color:var(--ink);font:15px "Segoe UI",sans-serif}
        body::before{content:'';position:fixed;pointer-events:none;z-index:0;inset:calc(-1 * var(--underlay-top,48px)) 0 0;background:var(--art) center / 100% 100% no-repeat}
        [data-wallpaper="dark"] body::before{background:radial-gradient(ellipse at 45% 38%,#333336,transparent 74%)}
        main{position:relative;width:min(100% - 64px,800px);margin:auto;padding:clamp(55px,20vh,150px) 0 98px}
        section+section{margin-top:39px}h1,h2{margin:0 0 17px;font-size:24px;line-height:1.15;letter-spacing:-.55px;font-weight:650}
        nav{display:grid;grid-template-columns:repeat(auto-fill,minmax(74px,1fr));column-gap:21px;row-gap:25px}
        a{color:inherit;text-decoration:none}nav a{display:flex;min-width:0;flex-direction:column;align-items:center;gap:7px;text-align:center;font-size:12px;font-weight:550;line-height:1.17}
        .tile{display:grid;place-items:center;width:67px;height:67px;border-radius:17px;background:#f8f8fb;color:#22232a;
              border:1px solid #ffffff3a;box-shadow:0 6px 15px var(--shadow);font-size:34px;font-weight:650;line-height:1;transition:transform .16s ease-out}
        nav a:hover .tile{transform:translateY(-2px)}nav a:active .tile{transform:scale(.96)}
        .tile img{width:70%;height:70%;object-fit:contain}.duckduckgo,.reddit{background:#fff}.fitgirl{background:#5b2e9d;color:#fff}.surprise{background:#713ed3;color:#fff}.google{color:#4285f4;font-weight:750}.apple{color:#596168}.cloud{color:#258fee;font-size:42px}
        .yahoo{background:#6527cd;color:#fff;font-size:16px;font-weight:750}.bing{background:#1187df;color:#fff;font-weight:450}
        .wiki{font-family:Georgia,serif;font-weight:450}.facebook{background:#0866ff;color:#fff;font-size:61px}.youtube{background:#f31828;color:white;font-size:29px}
        .x{background:#222328;color:#fff}.linkedin{background:#0875a9;color:#fff;font-size:31px}.weather{background:#063da2;color:white;font-size:12px;line-height:1.1;padding:9px;text-align:left}.webkit{background:#dae8ff;color:#38598a}
        button,input{font:inherit}button{cursor:pointer;color:inherit}button:focus-visible,a:focus-visible,input:focus-visible{outline:2px solid #1974df;outline-offset:4px;border-radius:7px}
        .caption,.empty,.detail{color:var(--muted)}.empty{margin:0;font-size:13px}
        .privacy-card{display:flex;align-items:center;gap:15px;border-radius:17px;background:var(--chip);border:1px solid var(--border);padding:14px 17px;font-size:13px}
        .privacy-icon{color:#216fc3;background:#bfdaf1;width:37px;height:37px;border-radius:11px;display:grid;place-items:center;font-size:19px;flex:none}.privacy-card strong{display:block;margin-bottom:3px}
        #editor{position:fixed;z-index:3;bottom:16px;right:16px;display:grid;justify-items:end;gap:9px}
        #edit{display:flex;align-items:center;gap:7px;background:var(--glass);border:1px solid var(--border);border-radius:999px;padding:7px 13px;box-shadow:0 3px 13px var(--shadow);font-size:13px}
        #edit svg{width:15px;height:15px}#edit:hover{box-shadow:0 3px 15px var(--shadow),inset 0 0 0 1px var(--border)}
        #options{width:min(262px,calc(100vw - 32px));max-height:calc(100vh - 68px);overflow:auto;border-radius:17px;border:1px solid var(--border);
                 background:var(--glass);backdrop-filter:blur(24px);box-shadow:0 13px 34px var(--shadow);padding:12px}
        [hidden]{display:none!important}
        #options h2{font-size:14px;letter-spacing:0;margin:0 3px 9px}
        .option{display:flex;align-items:center;gap:9px;padding:7px 3px;min-height:34px;cursor:pointer;border-radius:7px;font-size:13px}
        .option:hover{background:var(--chip)}.option input{width:15px;height:15px;flex:none;margin:0;accent-color:#1679ee}.option i{font-style:normal;width:17px;text-align:center;font-size:16px}
        .paper-row{margin-top:5px;padding:6px 1px 1px;display:grid;grid-template-columns:repeat(3,1fr);gap:7px}
        .paper-row button{height:44px;border:1px solid var(--border);border-radius:8px;min-width:0;padding:0}
        .paper-row button[aria-pressed="true"]{outline:2px solid #1679ee;outline-offset:1px}
        #pastel{background:linear-gradient(120deg,#b1bbdf,#cbe3da 50%,#f1ecc2)}
        #pink{background:linear-gradient(140deg,#fcebec,#f4b8d2 57%,#c5b5df)}
        #dark{background:#303136;color:#eadef1;font-size:13px}
        .localnote{font-size:11px;margin:9px 3px 0;color:var(--muted)}
        @media(max-width:650px){main{width:calc(100% - 34px);padding-top:42px}nav{column-gap:12px;row-gap:20px;grid-template-columns:repeat(auto-fill,minmax(66px,1fr))}.tile{width:57px;height:57px;border-radius:15px}}
        @media(prefers-reduced-motion:reduce){.tile{transition:none}}
        @media(forced-colors:active){body::before{display:none}button,.tile,#options,.privacy-card{border:1px solid CanvasText}}
        </style>
        <main>
          <section id="favorites" aria-labelledby="favorites-title"><h1 id="favorites-title">Favorites</h1><nav aria-label="Favorites">FAVORITE_TILES</nav></section>
          <section id="privacy" aria-labelledby="privacy-title" hidden>
            <h2 id="privacy-title">Privacy</h2><div class="privacy-card"><div class="privacy-icon" aria-hidden="true">◈</div><div>
              <strong>Browsing data is temporary</strong><span class="detail">Scarfari doesn’t save browsing site data between sessions.</span>
            </div></div>
          </section>
        </main>
        <div id="editor">
          <section id="options" aria-labelledby="options-title" hidden>
            <h2 id="options-title">Customize Start Page</h2>
            <label class="option"><input type="checkbox" data-section="favorites" checked><i aria-hidden="true">☆</i>Favorites</label>
            <label class="option"><input type="checkbox" data-section="privacy"><i aria-hidden="true">◈</i>Privacy</label>
            <label class="option"><input type="checkbox" id="wallpaper-on" checked><i aria-hidden="true">▧</i>Background Image</label>
            <div class="paper-row" aria-label="Wallpaper presets">
              <button id="pastel" data-wallpaper="pastel" type="button" title="Pastel curves" aria-label="Pastel curves" aria-pressed="true"></button>
              <button id="pink" data-wallpaper="pink" type="button" title="Pink dunes" aria-label="Pink dunes" aria-pressed="false"></button>
              <button id="dark" data-wallpaper="dark" type="button" title="No image" aria-label="No image" aria-pressed="false">None</button>
            </div>
            <p class="localnote">Changes apply to this session.</p>
          </section>
          <button id="edit" type="button" aria-expanded="false" aria-controls="options"><svg viewBox="0 0 20 20" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"><path d="M2 5h4m4 0h8M2 10h10m4 0h2M2 15h6m4 0h6"/><circle cx="8" cy="5" r="2"/><circle cx="14" cy="10" r="2"/><circle cx="10" cy="15" r="2"/></svg>Edit</button>
        </div>
        <script nonce="scarfari-local-start-v1">
        (() => {
            const by = id => document.getElementById(id);
            const edit = by('edit'), options = by('options'), editor = by('editor');
            const close = (restoreFocus = false) => {
                options.hidden = true;
                edit.setAttribute('aria-expanded','false');
                if (restoreFocus) edit.focus();
            };
            edit.addEventListener('click', () => {
                if (!options.hidden) { close(); return; }
                options.hidden = false;
                edit.setAttribute('aria-expanded','true');
                options.querySelector('input').focus();
            });
            document.addEventListener('keydown', e => { if (!options.hidden && e.key === 'Escape') { e.preventDefault(); close(true); } });
            document.addEventListener('pointerdown', e => { if (!editor.contains(e.target)) close(); });
            const send = path => {
                const link = document.createElement('a');
                link.href = 'https://scarfari-start.invalid/' + path;
                link.click();
            };
            options.querySelectorAll('[data-section]').forEach(box =>
                box.addEventListener('change', () => {
                    by(box.dataset.section).hidden = !box.checked;
                    send('section/' + box.dataset.section + '/' + (box.checked ? 'show' : 'hide'));
                }));
            let savedWallpaper = document.documentElement.dataset.lastWallpaper || 'pastel';
            const pick = (mode, notify = true) => {
                if (mode !== 'dark') savedWallpaper = mode;
                document.documentElement.dataset.wallpaper = mode;
                by('wallpaper-on').checked = mode !== 'dark';
                options.querySelectorAll('[data-wallpaper]').forEach(button =>
                    button.setAttribute('aria-pressed', String(button.dataset.wallpaper === mode)));
                if (notify) send('wallpaper/' + mode);
            };
            pick(document.documentElement.dataset.wallpaper,false);
            by('wallpaper-on').addEventListener('change', e => pick(e.target.checked ? savedWallpaper : 'dark'));
            options.querySelectorAll('[data-wallpaper]').forEach(button =>
                button.addEventListener('click', () => pick(button.dataset.wallpaper)));
        })();
        </script>
        """;
}
